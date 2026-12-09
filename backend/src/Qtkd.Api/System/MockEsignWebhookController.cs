using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Qtkd.Api.Shared;

namespace Qtkd.Api.System;

/// <summary>
/// Lưu vết các <c>EventId</c> webhook mô phỏng đã tiếp nhận trong tiến trình Development
/// để kiểm thử tính chống xử lý trùng (idempotency) của callback ký điện tử (TASK-62, ADR 0015).
/// </summary>
public sealed class MockWebhookReceiptStore
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _processedEvents = new(StringComparer.Ordinal);

    public bool TryMarkProcessed(string eventId, DateTimeOffset receivedAtUtc) =>
        _processedEvents.TryAdd(eventId, receivedAtUtc);

    public bool HasProcessed(string eventId) =>
        _processedEvents.ContainsKey(eventId);
}

public sealed record BuildMockWebhookRequest(
    Guid SessionId,
    int RoundOrder,
    string Outcome,
    string? FailureReason = null,
    string? EventId = null);

public sealed record BuildMockWebhookResponse(
    string CallbackPath,
    string SignatureHeader,
    string Signature,
    string RawPayload,
    MockEsignWebhookPayload Payload);

public sealed record MockWebhookReceiveResponse(
    string EventId,
    Guid SessionId,
    string SessionStatus,
    bool Duplicate,
    bool Verified,
    DateTimeOffset ReceivedAtUtc);

/// <summary>
/// Bộ endpoint Mock Webhook dành riêng cho môi trường Development (TASK-62, ADR 0015),
/// giúp tạo payload có chữ ký HMAC-SHA256 hợp lệ từ dữ liệu <see cref="EsignSession"/> và kiểm thử
/// tích hợp xác thực chữ ký / chống xử lý trùng webhook. Tự động trả 404 ở Testing hoặc Production.
/// </summary>
[ApiController]
[Route("api/v1/dev/esign/mock-webhook")]
public sealed class MockEsignWebhookController(
    AppDbContext db,
    IHostEnvironment environment,
    IOptions<EsignMockWebhookOptions> webhookOptions,
    IOptions<OutboxOptions> outboxOptions,
    MockWebhookReceiptStore receiptStore,
    TimeProvider clock) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string[] AllowedOutcomes =
    [
        EsignSignRoundStatuses.Signed,
        EsignSignRoundStatuses.Declined,
        EsignSignRoundStatuses.Failed,
        "Expired",
    ];

    [HttpGet("config")]
    public IActionResult GetConfig()
    {
        if (!IsMockWebhookAvailable())
        {
            return NotFound();
        }

        var webhook = webhookOptions.Value;
        var outbox = outboxOptions.Value;

        return Ok(new
        {
            mockWebhook = new
            {
                webhook.Enabled,
                webhook.CallbackPath,
                webhook.SignatureHeader,
                hasSigningKey = !string.IsNullOrWhiteSpace(webhook.SigningKey),
                webhook.SimulatedDelayMs,
                webhook.TimeoutSeconds,
            },
            outbox = new
            {
                outbox.MaxRetries,
                outbox.InitialRetryDelaySeconds,
                outbox.BackoffMultiplier,
                outbox.MaxRetryDelaySeconds,
                outbox.PollingIntervalSeconds,
                outbox.BatchSize,
                outbox.WorkerEnabled,
            },
        });
    }

    [HttpPost("build-payload")]
    public async Task<IActionResult> BuildPayload(
        [FromBody] BuildMockWebhookRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable())
        {
            return NotFound();
        }

        if (!AllowedOutcomes.Contains(request.Outcome, StringComparer.Ordinal))
        {
            return BadRequest(new
            {
                code = "esign.mock_webhook.invalid_outcome",
                message = $"Outcome phải thuộc một trong các giá trị: {string.Join(", ", AllowedOutcomes)}.",
            });
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SessionId, cancellationToken);
        if (session is null)
        {
            return NotFound(new
            {
                code = "esign.session.not_found",
                message = "Không tìm thấy Phiên ký điện tử.",
            });
        }

        var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
        var round = rounds.FirstOrDefault(r => r.Order == request.RoundOrder);
        if (round is null)
        {
            return BadRequest(new
            {
                code = "esign.mock_webhook.round_not_found",
                message = $"Không tìm thấy Lượt ký thứ {request.RoundOrder} trong Phiên ký.",
            });
        }

        var now = clock.GetUtcNow();
        var payload = new MockEsignWebhookPayload(
            EventId: string.IsNullOrWhiteSpace(request.EventId) ? $"mock-evt-{Guid.NewGuid():N}" : request.EventId.Trim(),
            ExternalTransactionId: session.ExternalTransactionId ?? $"MOCK-ESIGN-TX-{session.Id:N}",
            SessionId: session.Id,
            PdfHash: session.PdfHash,
            RoundOrder: round.Order,
            SignerEmail: round.SignerEmail,
            Outcome: request.Outcome,
            FailureReason: request.FailureReason,
            OccurredAtUtc: now);

        var rawPayload = JsonSerializer.Serialize(payload, JsonOptions);
        var options = webhookOptions.Value;
        var signature = EsignWebhookSignature.ComputeSignature(rawPayload, options.SigningKey);

        return Ok(new BuildMockWebhookResponse(
            CallbackPath: options.CallbackPath,
            SignatureHeader: options.SignatureHeader,
            Signature: signature,
            RawPayload: rawPayload,
            Payload: payload));
    }

    [AllowAnonymous]
    [HttpPost("receive")]
    public async Task<IActionResult> ReceiveMockCallback(CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable())
        {
            return NotFound();
        }

        var options = webhookOptions.Value;
        if (options.SimulatedDelayMs > 0)
        {
            await Task.Delay(options.SimulatedDelayMs, cancellationToken);
        }

        string rawPayload;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            rawPayload = await reader.ReadToEndAsync(cancellationToken);
        }

        var signatureHeader = Request.Headers[options.SignatureHeader].FirstOrDefault();
        if (!EsignWebhookSignature.VerifySignature(rawPayload, signatureHeader, options.SigningKey))
        {
            return Unauthorized(new
            {
                code = "esign.webhook.invalid_signature",
                message = "Chữ ký webhook không hợp lệ.",
            });
        }

        MockEsignWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<MockEsignWebhookPayload>(rawPayload, JsonOptions);
        }
        catch (JsonException)
        {
            return BadRequest(new
            {
                code = "esign.webhook.invalid_payload",
                message = "Nội dung JSON webhook không hợp lệ.",
            });
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.EventId) || payload.SessionId == Guid.Empty)
        {
            return BadRequest(new
            {
                code = "esign.webhook.missing_fields",
                message = "Payload webhook thiếu EventId hoặc SessionId.",
            });
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == payload.SessionId, cancellationToken);
        if (session is null)
        {
            return NotFound(new
            {
                code = "esign.session.not_found",
                message = "Không tìm thấy Phiên ký tương ứng trong hệ thống.",
            });
        }

        if (!string.Equals(session.PdfHash, payload.PdfHash, StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new
            {
                code = "esign.webhook.hash_mismatch",
                message = "Mã băm PDF trong callback không khớp với Phiên ký đã lưu.",
            });
        }

        var now = clock.GetUtcNow();
        var isFirstTime = receiptStore.TryMarkProcessed(payload.EventId, now);

        return Ok(new MockWebhookReceiveResponse(
            EventId: payload.EventId,
            SessionId: session.Id,
            SessionStatus: session.Status,
            Duplicate: !isFirstTime,
            Verified: true,
            ReceivedAtUtc: now));
    }

    private bool IsMockWebhookAvailable() =>
        environment.IsDevelopment() && webhookOptions.Value.Enabled;
}
