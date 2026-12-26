using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// API Cổng khách hàng cho tra cứu và xem chi tiết Bảng thanh toán (UC-59, PB-60, PAY-03, PAY-05, TASK-96).
/// </summary>
[ApiController]
[Route("api/v1/customer-portal")]
[Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
public class CustomerPortalPaymentSheetsController(
    CustomerPortalPaymentSheetsService service,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    /// <summary>Danh sách Bảng thanh toán thuộc Khách hàng đang đăng nhập (UC-59).</summary>
    [HttpGet("payment-sheets")]
    public async Task<IActionResult> ListPaymentSheets(
        [FromQuery] Guid? contractId = null,
        [FromQuery] Guid? periodId = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var response = await service.ListAsync(customerId, contractId, periodId, status, cancellationToken);
        return Ok(response);
    }

    /// <summary>Chi tiết Bảng thanh toán với dòng dịch vụ, snapshot đơn giá/thuế và 3 trục trạng thái (UC-59).</summary>
    [HttpGet("payment-sheets/{id:guid}")]
    public async Task<IActionResult> GetPaymentSheetDetail(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetDetailAsync(
            customerId,
            currentCustomer.AccountId,
            currentCustomer.Email,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            id,
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Xem hoặc tải tài liệu được phép của Bảng thanh toán (UC-59).</summary>
    [HttpGet("payment-sheets/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenAttachmentAsync(
            customerId,
            currentCustomer.AccountId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            id,
            attachmentId,
            cancellationToken);

        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    private IActionResult NotLinked() =>
        Error(StatusCodes.Status403Forbidden, "customer_portal.not_linked",
            "Tài khoản chưa liên kết với Hồ sơ Khách hàng.");

    private IActionResult ToActionResult<T>(PortalOperationResult<T> result) =>
        result.Data is not null
            ? StatusCode(result.StatusCode, result.Data)
            : Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

    private ObjectResult Error(
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null) =>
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
