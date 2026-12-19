using System.Net;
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

public sealed record BuildCustomerSigningLinkResponse(
    Guid SessionId,
    int RoundOrder,
    string SignerEmail,
    string Token,
    string SigningPath,
    DateTimeOffset ExpiresAtUtc);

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
    CustomerSigningLinkTokenService customerLinkTokens,
    TimeProvider clock) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
                outbox.LeaseDurationSeconds,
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
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("sessions/{sessionId:guid}/customer-link")]
    public async Task<IActionResult> BuildCustomerSigningLink(Guid sessionId, CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable())
        {
            return NotFound();
        }

        if (!Guid.TryParse(User.FindFirstValue(AppClaimTypes.UserId), out var userId))
        {
            return NotFound();
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId && item.CreatedBy == userId, cancellationToken);
        if (session is null)
        {
            return NotFound(new
            {
                code = "esign.session.not_found",
                message = "Không tìm thấy Phiên ký điện tử.",
            });
        }

        var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
        var customerRound = rounds
            .OrderBy(r => r.Order)
            .FirstOrDefault(r => string.Equals(r.Party, EsignSignerParties.Customer, StringComparison.OrdinalIgnoreCase));

        if (customerRound is null || string.IsNullOrWhiteSpace(customerRound.SignerEmail))
        {
            return BadRequest(new
            {
                code = "esign.mock_webhook.customer_round_not_found",
                message = "Phiên ký không có Lượt ký phía Khách hàng hợp lệ.",
            });
        }

        var expiresAt = clock.GetUtcNow().Add(CustomerSigningLinkTokenService.DefaultLifetime);
        var token = customerLinkTokens.CreateToken(session.Id, customerRound.Order, customerRound.SignerEmail);
        var signingPath = $"/cong-khach-hang/ky-dien-tu/{session.Id:D}?token={Uri.EscapeDataString(token)}";

        return Ok(new BuildCustomerSigningLinkResponse(
            SessionId: session.Id,
            RoundOrder: customerRound.Order,
            SignerEmail: customerRound.SignerEmail,
            Token: token,
            SigningPath: signingPath,
            ExpiresAtUtc: expiresAt));
    }

    [AllowAnonymous]
    [HttpPost("receive")]
    public async Task<IActionResult> ReceiveMockCallback(CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable() || !provider.Enabled)
        {
            return NotFound();
        }

        try
        {
            var callback = await EsignWebhookRequest.ReadAsync(Request, provider, cancellationToken);
            if (webhookOptions.Value.SimulatedDelayMs > 0)
            {
                await Task.Delay(webhookOptions.Value.SimulatedDelayMs, cancellationToken);
            }

            var result = await signing.ApplyCallbackAsync(callback, cancellationToken);
            return Ok(new MockWebhookReceiveResponse(
                callback.EventId, callback.SessionId, result.Status, result.Duplicate, Verified: true, result.ReceivedAtUtc));
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [AllowAnonymous]
    [HttpGet("sessions/{sessionId:guid}/rounds/{roundOrder:int}/portal")]
    public async Task<IActionResult> GetMockSigningPortal(
        Guid sessionId,
        int roundOrder,
        [FromQuery] string? token,
        CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable() || !provider.Enabled)
        {
            return NotFound();
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return NotFound();
        }

        if (!MockEsignProvider.VerifyPortalToken(session.Id, roundOrder, session.PdfHash, token, webhookOptions.Value.SigningKey))
        {
            return Unauthorized("Liên kết xác thực Dịch vụ ký điện tử không hợp lệ.");
        }

        var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
        var round = rounds.FirstOrDefault(item => item.Order == roundOrder);
        if (round is null)
        {
            return NotFound();
        }

        var html = BuildMockPortalHtml(session, round, token!, statusBanner: null);
        return Content(html, "text/html; charset=utf-8");
    }

    [AllowAnonymous]
    [HttpPost("sessions/{sessionId:guid}/rounds/{roundOrder:int}/portal-complete")]
    public async Task<IActionResult> CompleteMockSigningPortal(
        Guid sessionId,
        int roundOrder,
        [FromForm] string? token,
        [FromForm] string? outcome,
        [FromForm] string? failureReason,
        CancellationToken cancellationToken)
    {
        if (!IsMockWebhookAvailable() || !provider.Enabled)
        {
            return NotFound();
        }

        var session = await db.Set<EsignSession>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is null)
        {
            return NotFound();
        }

        if (!MockEsignProvider.VerifyPortalToken(session.Id, roundOrder, session.PdfHash, token, webhookOptions.Value.SigningKey))
        {
            return Unauthorized("Liên kết xác thực Dịch vụ ký điện tử không hợp lệ.");
        }

        var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(session.SignRounds, JsonOptions) ?? [];
        var round = rounds.FirstOrDefault(item => item.Order == roundOrder);
        if (round is null || string.IsNullOrWhiteSpace(session.ExternalTransactionId))
        {
            return NotFound();
        }

        var resolvedOutcome = EsignCallback.Supports(outcome) ? outcome! : EsignSignRoundStatuses.Signed;
        var callback = new EsignCallback(
            EventId: $"mock-portal-evt-{Guid.NewGuid():N}",
            ExternalTransactionId: session.ExternalTransactionId,
            SessionId: session.Id,
            PdfHash: session.PdfHash,
            RoundOrder: round.Order,
            SignerEmail: round.SignerEmail,
            Outcome: resolvedOutcome,
            FailureReason: string.IsNullOrWhiteSpace(failureReason) ? null : failureReason.Trim(),
            OccurredAtUtc: clock.GetUtcNow());

        string banner;
        try
        {
            var result = await signing.ApplyCallbackAsync(callback, cancellationToken);
            banner = $"Đã gửi callback kết quả '{resolvedOutcome}' về hệ thống (Trạng thái Phiên ký: {result.Status}). Bạn có thể quay lại ứng dụng và bấm Kiểm tra lại trạng thái.";
        }
        catch (EsignException error)
        {
            banner = $"Không thể ghi nhận callback: {error.Message}";
        }

        var updated = await db.Set<EsignSession>().AsNoTracking()
            .SingleAsync(item => item.Id == sessionId, cancellationToken);
        var updatedRounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(updated.SignRounds, JsonOptions) ?? [];
        var updatedRound = updatedRounds.FirstOrDefault(item => item.Order == roundOrder) ?? round;

        return Content(BuildMockPortalHtml(updated, updatedRound, token!, banner), "text/html; charset=utf-8");
    }

    private static string BuildMockPortalHtml(
        EsignSession session,
        EsignSignRoundItem round,
        string token,
        string? statusBanner)
    {
        var encodedTx = WebUtility.HtmlEncode(session.ExternalTransactionId ?? "—");
        var encodedHash = WebUtility.HtmlEncode(session.PdfHash);
        var encodedSigner = WebUtility.HtmlEncode($"{round.SignerName} ({round.SignerEmail})");
        var encodedStatus = WebUtility.HtmlEncode($"{session.Status} / Lượt {round.Order}: {round.Status}");
        var encodedToken = WebUtility.HtmlEncode(token);
        var encodedBanner = statusBanner is null
            ? string.Empty
            : $"<div style=\"padding:12px 14px;border-radius:6px;background:#F0FDF4;border:1px solid #BBF7D0;color:#15803D;margin-bottom:16px;font-size:14px;\">{WebUtility.HtmlEncode(statusBanner)}</div>";
        var canAct = session.Status == EsignSessionStatuses.Signing && round.Status == EsignSignRoundStatuses.InProgress;
        var actionUrl = $"/api/v1/dev/esign/mock-webhook/sessions/{session.Id:D}/rounds/{round.Order}/portal-complete";

        return $$"""
            <!doctype html>
            <html lang="vi">
            <head>
              <meta charset="utf-8" />
              <title>Dịch vụ Ký điện tử Mô phỏng (Development)</title>
            </head>
            <body style="font-family:Inter,system-ui,sans-serif;background:#F8FAFC;color:#0F172A;margin:0;padding:32px;">
              <div style="max-width:560px;margin:0 auto;background:#FFFFFF;border:1px solid #E2E8F0;border-radius:8px;padding:24px;">
                <p style="font-size:12px;font-weight:700;color:#0F766E;text-transform:uppercase;margin:0 0 6px;">Dịch vụ Ký điện tử Mô phỏng (Development)</p>
                <h1 style="font-size:18px;margin:0 0 16px;">Xác thực chữ ký số Lượt {{round.Order}}</h1>
                {{encodedBanner}}
                <dl style="font-size:13px;line-height:1.6;margin:0 0 20px;">
                  <dt style="color:#475569;font-weight:600;">Mã giao dịch</dt>
                  <dd style="margin:0 0 8px;font-family:monospace;">{{encodedTx}}</dd>
                  <dt style="color:#475569;font-weight:600;">Người ký được chỉ định</dt>
                  <dd style="margin:0 0 8px;">{{encodedSigner}}</dd>
                  <dt style="color:#475569;font-weight:600;">Mã băm SHA-256</dt>
                  <dd style="margin:0 0 8px;font-family:monospace;word-break:break-all;">{{encodedHash}}</dd>
                  <dt style="color:#475569;font-weight:600;">Trạng thái hiện tại</dt>
                  <dd style="margin:0;">{{encodedStatus}}</dd>
                </dl>
                {{(canAct
                    ? $"""
                      <form method="post" action="{actionUrl}" style="display:flex;gap:8px;flex-wrap:wrap;">
                        <input type="hidden" name="token" value="{encodedToken}" />
                        <button type="submit" name="outcome" value="Signed" style="background:#0F766E;color:#FFFFFF;border:0;border-radius:6px;padding:10px 16px;font-weight:600;cursor:pointer;">Xác thực chữ ký số &amp; Gửi Callback</button>
                        <button type="submit" name="outcome" value="Failed" style="background:#FFF1F2;color:#BE123C;border:1px solid #FECDD3;border-radius:6px;padding:10px 14px;font-weight:600;cursor:pointer;">Giả lập ký lỗi</button>
                      </form>
                      """
                    : "<p style=\"font-size:13px;color:#475569;margin:0;\">Lượt ký này không còn ở trạng thái chờ xác thực.</p>")}}
              </div>
            </body>
            </html>
            """;
    }

    private bool IsMockWebhookAvailable() =>
        environment.IsDevelopment() && webhookOptions.Value.Enabled;
}
