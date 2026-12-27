using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Attachments;

namespace Qtkd.Api.CustomerPortal;

public class SubmitReceivableReconciliationFormRequest
{
    public Guid? ReceivableId { get; set; }
    public Guid? PaymentSheetId { get; set; }
    public string? PaymentRecordReference { get; set; }
    public string? Content { get; set; }
    public List<IFormFile>? Files { get; set; }
}

public class AddReconciliationMessageFormRequest
{
    public string? Message { get; set; }
    public List<IFormFile>? Files { get; set; }
}

/// <summary>
/// API Cổng khách hàng cho Xem công nợ &amp; lịch sử thanh toán (UC-62, PB-63)
/// và Gửi / theo dõi đề nghị đối chiếu công nợ hoặc bổ sung chứng từ (UC-63, PB-64; TASK-97).
/// </summary>
[ApiController]
[Route("api/v1/customer-portal/receivables")]
[Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
public class CustomerPortalReceivablesController(
    CustomerPortalReceivablesService service,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    private const long MaxUploadRequestBytes =
        (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    /// <summary>Danh sách Công nợ và tổng hợp số dư của Khách hàng đang đăng nhập (UC-62).</summary>
    [HttpGet]
    public async Task<IActionResult> ListReceivables(
        [FromQuery] string? fromDate = null,
        [FromQuery] string? toDate = null,
        [FromQuery] Guid? paymentSheetId = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.ListAsync(customerId, fromDate, toDate, paymentSheetId, status, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Chi tiết một khoản Công nợ và lịch sử các giao dịch thanh toán (UC-62).</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetReceivableDetail(
        Guid id,
        [FromQuery] string? paidFrom = null,
        [FromQuery] string? paidTo = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetDetailAsync(customerId, id, paidFrom, paidTo, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Tải chứng từ thanh toán được phép xem của một giao dịch thuộc Công nợ (UC-62).</summary>
    [HttpGet("{id:guid}/payments/{paymentKey}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadPaymentAttachment(
        Guid id,
        string paymentKey,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenPaymentAttachmentAsync(customerId, id, paymentKey, attachmentId, cancellationToken);
        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    /// <summary>Gửi đề nghị đối chiếu công nợ hoặc bổ sung chứng từ thanh toán (UC-63).</summary>
    [HttpPost("reconciliation-requests")]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    public async Task<IActionResult> SubmitReconciliationRequest(
        [FromForm] SubmitReceivableReconciliationFormRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.SubmitReconciliationAsync(
            customerId,
            currentCustomer.AccountId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            idempotencyKey,
            new SubmitReceivableReconciliationInput(
                request.ReceivableId,
                request.PaymentSheetId,
                request.PaymentRecordReference,
                request.Content,
                request.Files),
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Danh sách đề nghị đối chiếu công nợ của Khách hàng (UC-63).</summary>
    [HttpGet("reconciliation-requests")]
    public async Task<IActionResult> ListReconciliationRequests(
        [FromQuery] string? requestCode = null,
        [FromQuery] Guid? receivableId = null,
        [FromQuery] Guid? paymentSheetId = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.ListReconciliationRequestsAsync(
            customerId, requestCode, receivableId, paymentSheetId, status, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Chi tiết tiến độ, nội dung trao đổi và kết quả xử lý của một đề nghị đối chiếu (UC-63).</summary>
    [HttpGet("reconciliation-requests/{requestId:guid}")]
    public async Task<IActionResult> GetReconciliationRequestDetail(
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetReconciliationRequestDetailAsync(customerId, requestId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Khách hàng gửi thêm nội dung trao đổi hoặc chứng từ bổ sung cho đề nghị đang mở (UC-63).</summary>
    [HttpPost("reconciliation-requests/{requestId:guid}/messages")]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    public async Task<IActionResult> AddReconciliationMessage(
        Guid requestId,
        [FromForm] AddReconciliationMessageFormRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.AddCustomerMessageAsync(
            customerId,
            currentCustomer.AccountId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            requestId,
            idempotencyKey,
            new AddCustomerReconciliationMessageInput(request.Message, request.Files),
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Tải chứng từ đính kèm trên đề nghị đối chiếu hoặc trong lịch sử trao đổi (UC-63).</summary>
    [HttpGet("reconciliation-requests/{requestId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadReconciliationAttachment(
        Guid requestId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenReconciliationAttachmentAsync(customerId, requestId, attachmentId, cancellationToken);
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
                ContentType = "application/json",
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
        "Tài khoản chưa liên kết với Hồ sơ Khách hàng.");

    private ObjectResult Error(
        int statusCode,
        string code,
        string message,
        Dictionary<string, string[]>? errors = null) =>
        StatusCode(statusCode, new
        {
            status = statusCode,
            title = message,
            detail = message,
            code,
            message,
            errors,
        });
}
