using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.CustomerPortal;

public record SubmitContractChangeRequest(string? ChangeType, string? Content, string? Reason);

/// <summary>
/// API Cổng khách hàng cho tra cứu Hợp đồng &amp; Phụ lục (UC-55, PB-56)
/// và gửi đề nghị thay đổi hợp đồng (UC-56, PB-57; TASK-70).
/// </summary>
[ApiController]
[Route("api/v1/customer-portal")]
[Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
public class CustomerPortalContractsController(
    CustomerPortalContractsService service,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    /// <summary>Danh sách Hợp đồng gốc kèm Phụ lục gắn theo thuộc Khách hàng đang đăng nhập (UC-55).</summary>
    [HttpGet("contracts")]
    public async Task<IActionResult> ListContracts(
        [FromQuery] string? q = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var items = await service.ListAsync(customerId, q, status, cancellationToken);
        return Ok(items);
    }

    /// <summary>Chi tiết Hợp đồng hoặc Phụ lục kèm tệp đính kèm phạm vi Khách hàng (UC-55).</summary>
    [HttpGet("contracts/{id:guid}")]
    public async Task<IActionResult> GetContractDetail(Guid id, CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.GetDetailAsync(customerId, id, cancellationToken);
        return ToActionResult(result);
    }

    /// <summary>Xem/tải Tệp đính kèm phạm vi Khách hàng của Hợp đồng hoặc Phụ lục (UC-55).</summary>
    [HttpGet("contracts/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var result = await service.OpenAttachmentAsync(customerId, id, attachmentId, cancellationToken);
        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    /// <summary>Gửi đề nghị thay đổi hợp đồng để Nhân viên Kinh doanh lập Phụ lục (UC-56).</summary>
    [HttpPost("contracts/{id:guid}/change-requests")]
    public async Task<IActionResult> SubmitChangeRequest(
        Guid id,
        [FromBody] SubmitContractChangeRequest request,
        CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.SubmitChangeRequestAsync(
            customerId,
            currentCustomer.AccountId,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            id,
            idempotencyKey,
            new SubmitContractChangeInput(request.ChangeType, request.Content, request.Reason),
            cancellationToken);

        return ToActionResult(result);
    }

    /// <summary>Lịch sử đề nghị thay đổi hợp đồng đã gửi của Khách hàng (UC-56).</summary>
    [HttpGet("change-requests")]
    public async Task<IActionResult> ListChangeRequests(
        [FromQuery] Guid? contractId = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var items = await service.ListChangeRequestsAsync(customerId, contractId, cancellationToken);
        return Ok(items);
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
        StatusCode(statusCode, new { code, message, errors });
}
