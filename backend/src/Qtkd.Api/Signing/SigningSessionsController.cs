using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.Signing;

/// <summary>
/// Bộ API nội bộ quản lý Phiên ký điện tử (TASK-67, UC-17, UC-18, PB-19, PB-20):
/// - Tra cứu Phiên ký hiện tại và lịch sử các Phiên ký của một Hồ sơ
/// - Xem chi tiết Phiên ký và tải bản PDF cố định để kiểm tra trước khi ký
/// - Ban Giám đốc được chỉ định xác nhận ký hoặc từ chối ký kèm lý do
/// - Người phụ trách Hồ sơ hủy Phiên ký đang chờ kèm lý do hoặc gửi lại Phiên ký (cho phép đổi người ký)
/// </summary>
[ApiController]
[Route("api/v1/signing-sessions")]
public sealed class SigningSessionsController(InternalSigningService signingSessions) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetByDocument(
        [FromQuery] string? documentType,
        [FromQuery] Guid? documentId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(documentType) || !documentId.HasValue || documentId.Value == Guid.Empty)
        {
            return BadRequest(new
            {
                code = "esign.query.invalid_parameters",
                message = "Cần cung cấp đầy đủ documentType và documentId.",
            });
        }

        try
        {
            var result = await signingSessions.GetByDocumentAsync(documentType, documentId.Value, cancellationToken);
            return Ok(result);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    /// <summary>Các Phiên ký đang tới Lượt ký của Người dùng đang đăng nhập (UC-17 bước 1); không phải người ký thì danh sách rỗng.</summary>
    [HttpGet("pending")]
    public async Task<IActionResult> GetPending(CancellationToken cancellationToken) =>
        Ok(await signingSessions.GetPendingForCurrentUserAsync(cancellationToken));

    [HttpGet("{sessionId:guid}")]
    public async Task<IActionResult> GetById(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var detail = await signingSessions.GetSessionAsync(sessionId, cancellationToken);
            return Ok(detail);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpGet("{sessionId:guid}/pdf")]
    public async Task<IActionResult> GetPdf(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var pdf = await signingSessions.OpenPdfAsync(sessionId, cancellationToken);
            Response.Headers.Append("X-Document-Sha256", pdf.PdfHash);
            return File(pdf.Stream, "application/pdf", enableRangeProcessing: false);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/sign")]
    public async Task<IActionResult> InitiateDirectorSign(
        Guid sessionId,
        [FromBody] InitiateDirectorSignRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            Uri? baseUri = Request.Host.HasValue
                ? new Uri($"{Request.Scheme}://{Request.Host.Value}")
                : null;

            var result = await signingSessions.InitiateDirectorSignAsync(
                sessionId,
                request ?? new InitiateDirectorSignRequest(DocumentHash: null),
                idempotencyKey,
                baseUri,
                cancellationToken);

            return Ok(result);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/decline")]
    public async Task<IActionResult> DeclineDirectorSign(
        Guid sessionId,
        [FromBody] DeclineDirectorSignRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var detail = await signingSessions.DeclineDirectorSignAsync(
                sessionId,
                request ?? new DeclineDirectorSignRequest(Reason: null),
                idempotencyKey,
                cancellationToken);

            return Ok(detail);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/cancel")]
    public async Task<IActionResult> CancelSession(
        Guid sessionId,
        [FromBody] CancelSigningSessionRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var detail = await signingSessions.CancelSessionAsync(
                sessionId,
                request ?? new CancelSigningSessionRequest(Reason: null),
                idempotencyKey,
                cancellationToken);

            return Ok(detail);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/resend")]
    public async Task<IActionResult> ResendSession(
        Guid sessionId,
        [FromBody] ResendSigningSessionRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await signingSessions.ResendSessionAsync(
                sessionId,
                request,
                idempotencyKey,
                cancellationToken);

            return result.Duplicate
                ? Ok(result)
                : CreatedAtAction(nameof(GetById), new { sessionId = result.Session.Id }, result);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }
}
