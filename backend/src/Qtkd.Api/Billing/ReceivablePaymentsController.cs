using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;

namespace Qtkd.Api.Billing;

/// <summary>Ghi nhận thanh toán của khách hàng cho một khoản Công nợ và tải chứng từ đã lưu (UC-45, PB-47).</summary>
[ApiController]
[Route("api/v1/receivables/{receivableId:guid}/payments")]
public sealed class ReceivablePaymentsController(ReceivablePaymentService payments) : ControllerBase
{
    private const long MaxRequestBytes =
        (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    /// <summary>Gửi lại cùng Idempotency-Key và cùng nội dung trả 200 với khoản đã ghi; khác nội dung trả 409.</summary>
    [HttpPost]
    [RequirePermission(Permissions.SettlementCreate)]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Record(
        Guid receivableId,
        [FromForm] RecordReceivablePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        if (!Guid.TryParse(idempotencyKey, out var key))
        {
            return BadRequest(new { title = "Idempotency-Key phải là UUID, giữ nguyên khóa khi thử lưu lại." });
        }

        var result = await payments.RecordAsync(receivableId, request, key, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return result.Data is not null
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new
            {
                title = result.ErrorTitle,
                errors = result.Errors,
                remainingAmount = result.RemainingAmount,
            });
    }

    [HttpGet("attachments/{attachmentId:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> DownloadAttachment(Guid receivableId, Guid attachmentId, CancellationToken ct) =>
        await payments.OpenAttachmentAsync(receivableId, attachmentId, ct) is var (content, file)
            ? File(content, file.ContentType, file.FileName)
            : NotFound(new { title = "Không tìm thấy tệp chứng từ." });
}
