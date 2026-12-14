using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

public record ActivateCustomerAccountRequest(string? Token);
public record ResendActivationRequest(string? Email);
public record CustomerLoginRequest(string? Email, string? Password);
public record CustomerRefreshRequest(string? RefreshToken);

/// <summary>
/// Cổng khách hàng (UC-07.1, UC-07.2 nhánh khách hàng; TASK-24.1). Mọi endpoint dữ liệu dùng cơ chế xác thực
/// riêng của khách hàng; mã khách hàng lấy từ phiên đăng nhập, không nhận tham số từ giao diện.
/// </summary>
[ApiController]
[Route("api/v1/customer-portal")]
public class CustomerAccountsController(
    AppDbContext db,
    CustomerAccountRegistration registration,
    CustomerPortalAuthService auth,
    CustomerPortalPriceListService priceLists,
    ICurrentCustomer currentCustomer) : ControllerBase
{
    [HttpPost("accounts")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(
        [FromBody] RegisterCustomerAccountInput input,
        CancellationToken cancellationToken)
    {
        var result = await registration.RegisterAsync(input, cancellationToken);

        if (result.Errors is { Count: > 0 })
        {
            return Error(StatusCodes.Status400BadRequest, "customer_account.validation_failed",
                "Thông tin đăng ký không hợp lệ", result.Errors);
        }

        if (result.Error is not null)
        {
            return Error(StatusCodes.Status409Conflict, result.Error.Code, result.Error.Message);
        }

        return StatusCode(StatusCodes.Status201Created, new
        {
            id = result.Id,
            status = result.Status,
            emailSent = result.EmailSent,
            activationUrl = result.ActivationPreviewUrl
        });
    }

    [HttpPost("accounts/activate")]
    [AllowAnonymous]
    public async Task<IActionResult> Activate(
        [FromBody] ActivateCustomerAccountRequest request,
        CancellationToken cancellationToken)
    {
        var result = await registration.ActivateAsync(request.Token, cancellationToken);
        if (!result.Succeeded)
        {
            return Error(StatusCodes.Status400BadRequest, result.Error!.Code, result.Error.Message);
        }

        return Ok(new { account = result.Account });
    }

    [HttpPost("accounts/resend-activation")]
    [AllowAnonymous]
    public async Task<IActionResult> ResendActivation(
        [FromBody] ResendActivationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await registration.ResendActivationAsync(request.Email, cancellationToken);
        if (!result.Succeeded)
        {
            return Error(StatusCodes.Status400BadRequest, result.Error!.Code, result.Error.Message);
        }

        return Ok(new { sent = true, activationUrl = result.ActivationPreviewUrl });
    }

    [HttpPost("auth/login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(
        [FromBody] CustomerLoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await auth.LoginAsync(
            request.Email,
            request.Password,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.Response is null)
        {
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!);
        }

        return Ok(result.Response);
    }

    [HttpPost("auth/refresh-token")]
    [AllowAnonymous]
    public async Task<IActionResult> RefreshToken(
        [FromBody] CustomerRefreshRequest request,
        CancellationToken cancellationToken)
    {
        var (response, errorCode, errorMessage) = await auth.RefreshAsync(
            request.RefreshToken,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (response is null)
        {
            return Error(StatusCodes.Status401Unauthorized, errorCode!, errorMessage!);
        }

        return Ok(response);
    }

    [HttpPost("auth/logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(
        [FromBody] CustomerRefreshRequest? request,
        CancellationToken cancellationToken)
    {
        var authorization = Request.Headers.Authorization.ToString();
        var accessToken = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : null;

        await auth.LogoutAsync(
            request?.RefreshToken,
            accessToken,
            cancellationToken,
            HttpContext.Connection.RemoteIpAddress?.ToString());
        return Ok(new { message = "Đăng xuất thành công." });
    }

    [HttpGet("me")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var account = await db.Set<CustomerAccount>().AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == currentCustomer.AccountId, cancellationToken);

        if (account is null)
            return Unauthorized();

        return Ok(await CustomerAccountView.ToSummaryAsync(db, account, cancellationToken));
    }

    /// <summary>Hợp đồng đã ký điện tử hoàn tất của Khách hàng đã liên kết; tài khoản chưa liên kết nhận 403.</summary>
    [HttpGet("contracts")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> Contracts(CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var signedContractIds = db.Set<EsignSession>().AsNoTracking()
            .Where(s => (s.DocumentType == PortalDocumentTypes.Contract || s.DocumentType == PortalDocumentTypes.Addendum)
                && s.Status == "Signed")
            .Select(s => s.DocumentId);

        var contracts = await db.Set<Contract>().AsNoTracking()
            .Where(contract => contract.CustomerId == customerId
                && (contract.Status == ContractStatus.Active
                    || contract.Status == ContractStatus.Approved
                    || contract.Status == ContractStatus.Expired)
                && signedContractIds.Contains(contract.Id))
            .OrderByDescending(contract => contract.CreatedAt)
            .Select(contract => new
            {
                id = contract.Id,
                code = contract.Code,
                name = contract.Name,
                status = contract.Status.ToString(),
                effectiveDate = contract.EffectiveDate,
                expiryDate = contract.ExpiryDate
            })
            .ToListAsync(cancellationToken);

        return Ok(contracts);
    }

    /// <summary>
    /// Bảng giá của Khách hàng đã liên kết (UC-57, PB-58, TASK-36).
    /// Mặc định chỉ trả phiên bản Đang áp dụng; truyền <c>includeHistory=true</c> để lấy kèm lịch sử phiên bản cũ.
    /// </summary>
    [HttpGet("price-lists")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> PriceLists(
        [FromQuery] bool includeHistory = false,
        [FromQuery] Guid? contractId = null,
        [FromQuery] Guid? serviceGroupId = null,
        CancellationToken cancellationToken = default)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var items = await priceLists.ListAsync(
            customerId,
            includeHistory,
            contractId,
            serviceGroupId,
            cancellationToken);

        return Ok(items);
    }

    /// <summary>Chi tiết một phiên bản Bảng giá của Khách hàng đã liên kết ở chế độ chỉ đọc (UC-57 bước 6).</summary>
    [HttpGet("price-lists/{id:guid}")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> PriceListDetail(Guid id, CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var detail = await priceLists.GetDetailAsync(customerId, id, cancellationToken);
        if (detail is null)
            return PriceListNotFound();

        return Ok(detail);
    }

    /// <summary>Chuỗi lịch sử các phiên bản của một Bảng giá thuộc Khách hàng đã liên kết (UC-57 bước 4–5).</summary>
    [HttpGet("price-lists/{id:guid}/versions")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> PriceListVersions(Guid id, CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var versions = await priceLists.GetVersionsAsync(customerId, id, cancellationToken);
        if (versions is null)
            return PriceListNotFound();

        return Ok(versions);
    }

    private ObjectResult NotLinked() => Error(
        StatusCodes.Status403Forbidden,
        "customer_portal.not_linked",
        "Tài khoản chưa được liên kết với Hồ sơ Khách hàng. Vui lòng liên hệ Bộ phận Kinh doanh.");

    private ObjectResult PriceListNotFound() => Error(
        StatusCodes.Status404NotFound,
        "customer_portal.price_list_not_found",
        "Phiên bản bảng giá không tồn tại hoặc bạn không có quyền xem.");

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
