using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Attachments;

namespace Qtkd.Api.CustomerPortal;

public record ConfirmPortalDocumentRequest(int ExpectedVersion, int ContentVersion, string? Note);

public class SubmitPortalFeedbackFormRequest
{
    public string? FeedbackType { get; set; }
    public string? TargetSection { get; set; }
    public string? Content { get; set; }
    public int ExpectedVersion { get; set; }
    public int ContentVersion { get; set; }
    public List<IFormFile>? Files { get; set; }
}

/// <summary>
/// API Cổng khách hàng cho Hồ sơ chờ xử lý, Xác nhận hồ sơ và Phản hồi / đề nghị chỉnh sửa
/// (UC-52, UC-53, UC-54; PB-53, PB-54, PB-55; TASK-69).
/// Tách controller riêng với <see cref="CustomerAccountsController"/> để giảm conflict giữa các task Cổng KH.
/// </summary>
[ApiController]
[Route("api/v1/customer-portal")]
[Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
public class CustomerPortalDocumentsController(
    CustomerPortalDocumentService service,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    private const long MaxFeedbackRequestBytes =
        (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    /// <summary>Danh sách Hồ sơ chờ khách hàng xử lý (UC-52).</summary>
    [HttpGet("pending-documents")]
    public async Task<IActionResult> ListPending(
        [FromQuery] string? documentType = null,
        [FromQuery] string? actionType = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.ListPendingAsync(
            customerId,
            currentCustomer.AccountId,
            currentCustomer.Email,
            documentType,
            actionType,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>Chi tiết một Hồ sơ đang chờ khách hàng xử lý kèm tệp đính kèm phạm vi Khách hàng (UC-52).</summary>
    [HttpGet("pending-documents/{documentType}/{id:guid}")]
    public async Task<IActionResult> GetPendingDetail(
        string documentType,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetPendingDetailAsync(
            customerId,
            currentCustomer.AccountId,
            currentCustomer.Email,
            documentType,
            id,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Xem/tải Tệp đính kèm phạm vi Khách hàng của Hồ sơ đang chờ xử lý (UC-52).</summary>
    [HttpGet("pending-documents/{documentType}/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadPendingAttachment(
        string documentType,
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenPendingAttachmentAsync(
            customerId,
            currentCustomer.AccountId,
            currentCustomer.Email,
            documentType,
            id,
            attachmentId,
            cancellationToken);

        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    /// <summary>Khách hàng xác nhận đúng phiên bản Hồ sơ đang chờ xác nhận (UC-53).</summary>
    [HttpPost("pending-documents/{documentType}/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(
        string documentType,
        Guid id,
        [FromBody] ConfirmPortalDocumentRequest request,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.ConfirmAsync(
            customerId,
            currentCustomer.AccountId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            documentType,
            id,
            idempotencyKey,
            new ConfirmDocumentInput(request.ExpectedVersion, request.ContentVersion, request.Note),
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Khách hàng gửi phản hồi / đề nghị chỉnh sửa Hồ sơ kèm tệp minh chứng (UC-54).</summary>
    [HttpPost("pending-documents/{documentType}/{id:guid}/feedback")]
    [RequestSizeLimit(MaxFeedbackRequestBytes)]
    public async Task<IActionResult> SubmitFeedback(
        string documentType,
        Guid id,
        [FromForm] SubmitPortalFeedbackFormRequest request,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.SubmitFeedbackAsync(
            customerId,
            currentCustomer.AccountId,
            currentCustomer.Email,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            documentType,
            id,
            idempotencyKey,
            new SubmitFeedbackInput(
                request.FeedbackType,
                request.TargetSection,
                request.Content,
                request.ExpectedVersion,
                request.ContentVersion,
                request.Files),
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Lịch sử phản hồi của Khách hàng, độc lập trạng thái chờ xử lý của Hồ sơ gốc (UC-54).</summary>
    [HttpGet("feedbacks")]
    public async Task<IActionResult> ListFeedbacks(
        [FromQuery] string? documentType = null,
        [FromQuery] Guid? documentId = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.ListFeedbacksAsync(
            customerId,
            documentType,
            documentId,
            status,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>Tải Tệp minh chứng đã đính kèm trong một phản hồi của Khách hàng (UC-54).</summary>
    [HttpGet("feedbacks/{requestId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadFeedbackAttachment(
        Guid requestId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenFeedbackAttachmentAsync(
            customerId,
            requestId,
            attachmentId,
            cancellationToken);

        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    private IActionResult ToActionResult<T>(PortalOperationResult<T> result)
    {
        if (result.RawJson is not null)
        {
            return new ContentResult
            {
                StatusCode = result.StatusCode,
                Content = result.RawJson,
                ContentType = "application/json"
            };
        }

        if (result.ErrorCode is not null)
        {
            return Error(result.StatusCode, result.ErrorCode, result.ErrorMessage!, result.Errors);
        }

        return StatusCode(result.StatusCode, result.Data);
    }

    private ObjectResult NotLinked() => Error(
        StatusCodes.Status403Forbidden,
        "customer_portal.not_linked",
        "Tài khoản chưa được liên kết với Hồ sơ Khách hàng. Vui lòng liên hệ Bộ phận Kinh doanh.");

    private ObjectResult Error(
        int status,
        string code,
        string message,
        Dictionary<string, string[]>? errors = null) =>
        StatusCode(status, new
        {
            status,
            title = message,
            detail = message,
            code,
            errors
        });
}
