using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// API Cổng khách hàng cho tra cứu Sản lượng dịch vụ theo kỳ (UC-58, PB-59, TASK-96).
/// </summary>
[ApiController]
[Route("api/v1/customer-portal")]
[Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
public class CustomerPortalProductionController(
    CustomerPortalProductionService service,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    /// <summary>Danh sách Kỳ sản lượng có dữ liệu kèm bộ lọc theo Hợp đồng, Kỳ, Dịch vụ, Trạng thái đối soát (UC-58).</summary>
    [HttpGet("production-periods")]
    public async Task<IActionResult> ListPeriods(
        [FromQuery] Guid? contractId = null,
        [FromQuery] Guid? periodId = null,
        [FromQuery] Guid? serviceId = null,
        [FromQuery] string? reconciliationStatus = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var response = await service.ListAsync(
            customerId,
            contractId,
            periodId,
            serviceId,
            reconciliationStatus,
            cancellationToken);

        return Ok(response);
    }

    /// <summary>Chi tiết Sản lượng của một Kỳ sản lượng (UC-58).</summary>
    [HttpGet("production-periods/{periodId:guid}")]
    public async Task<IActionResult> GetPeriodDetail(
        Guid periodId,
        [FromQuery] Guid? serviceId = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetDetailAsync(customerId, periodId, serviceId, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Xem hoặc tải chứng từ đính kèm phạm vi Khách hàng của dòng Sản lượng (UC-58).</summary>
    [HttpGet("production-periods/{periodId:guid}/volumes/{volumeId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadVolumeAttachment(
        Guid periodId,
        Guid volumeId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenVolumeAttachmentAsync(
            customerId,
            periodId,
            volumeId,
            attachmentId,
            cancellationToken);

        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    /// <summary>Tải Bản kê sản lượng đối soát hiện hành của kỳ (PDF / Excel, UC-58).</summary>
    [HttpGet("production-periods/{periodId:guid}/statement")]
    public async Task<IActionResult> DownloadStatement(
        Guid periodId,
        [FromQuery] Guid? attachmentId = null,
        [FromQuery] string? format = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenStatementAsync(
            customerId,
            periodId,
            attachmentId,
            format,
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
