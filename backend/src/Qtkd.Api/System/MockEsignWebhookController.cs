using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.System;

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
/// luồng ký qua callback. Các thao tác mô phỏng chỉ khả dụng ở Development.
/// </summary>
[ApiController]
[Route("api/v1/dev/esign/mock-webhook")]
public sealed class MockEsignWebhookController(
    AppDbContext db,
    IHostEnvironment environment,
    IOptions<EsignMockWebhookOptions> webhookOptions,
    IOptions<OutboxOptions> outboxOptions,
    IEsignProvider provider,
    EsignService signing,
    TimeProvider clock) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const int MaxCallbackBytes = 16 * 1024;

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

        if (!EsignCallback.Supports(request.Outcome))
        {
            return BadRequest(new
            {
                code = "esign.mock_webhook.invalid_outcome",
                message = "Kết quả phải là Signed, Declined, Failed hoặc Expired.",
            });
        }

        if (!Guid.TryParse(User.FindFirstValue(AppClaimTypes.UserId), out var userId))
        {
            return NotFound();
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SessionId && s.CreatedBy == userId, cancellationToken);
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

    [HttpPost("sessions/{sessionId:guid}/start")]
    public async Task<IActionResult> StartSession(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable())
        {
            return NotFound();
        }

        if (!Guid.TryParse(User.FindFirstValue(AppClaimTypes.UserId), out var userId) ||
            !await db.Set<EsignSession>().AnyAsync(session => session.Id == sessionId && session.CreatedBy == userId,
                cancellationToken))
        {
            return NotFound();
        }

        try
        {
            return Ok(await signing.StartAsync(sessionId, cancellationToken));
        }
        catch (EsignException error)
        {
            return ToResponse(error);
        }
    }

    [AllowAnonymous]
    [HttpPost("receive")]
    [HttpPost("/api/v1/esign/webhook/callback")]
    public async Task<IActionResult> ReceiveMockCallback(CancellationToken cancellationToken)
    {
        if (!provider.Enabled)
        {
            return NotFound();
        }

        var buffer = new byte[MaxCallbackBytes + 1];
        var length = await Request.Body.ReadAtLeastAsync(buffer, buffer.Length,
            false, cancellationToken);
        if (length > MaxCallbackBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        try
        {
            var callback = provider.ReadCallback(buffer[..length], Request.Headers);
            if (IsMockWebhookAvailable() && webhookOptions.Value.SimulatedDelayMs > 0)
            {
                await Task.Delay(webhookOptions.Value.SimulatedDelayMs, cancellationToken);
            }

            var result = await signing.ApplyCallbackAsync(callback, cancellationToken);
            return Ok(new MockWebhookReceiveResponse(
                callback.EventId, callback.SessionId, result.Status, result.Duplicate, Verified: true, result.ReceivedAtUtc));
        }
        catch (EsignException error)
        {
            return ToResponse(error);
        }
    }

    private IActionResult ToResponse(EsignException error)
    {
        var body = new { code = error.Code, message = error.Message };
        return error.Error switch
        {
            EsignError.NotFound => NotFound(body),
            EsignError.Unauthorized => Unauthorized(body),
            EsignError.Conflict => Conflict(body),
            _ => BadRequest(body),
        };
    }

    private bool IsMockWebhookAvailable() =>
        environment.IsDevelopment() && webhookOptions.Value.Enabled;
}
