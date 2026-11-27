using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Pricing;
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

        if (result.ErrorCode is not null)
        {
            return Error(StatusCodes.Status409Conflict, result.ErrorCode, result.ErrorMessage!);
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
            return Error(StatusCodes.Status400BadRequest, result.ErrorCode!, result.ErrorMessage!);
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
            var status = result.ErrorCode switch
            {
                "customer_account.not_found" => StatusCodes.Status404NotFound,
                "customer_account.locked" => StatusCodes.Status403Forbidden,
                "customer_account.already_active" => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };
            return Error(status, result.ErrorCode!, result.ErrorMessage!);
        }

        return Ok(new { sent = true, emailSent = result.EmailSent, activationUrl = result.ActivationPreviewUrl });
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

        await auth.LogoutAsync(request?.RefreshToken, accessToken, cancellationToken);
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

    /// <summary>Hợp đồng của Khách hàng đã liên kết; tài khoản chưa liên kết nhận 403.</summary>
    [HttpGet("contracts")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> Contracts(CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var contracts = await db.Set<Contract>().AsNoTracking()
            .Where(contract => contract.CustomerId == customerId
                && (contract.Status == ContractStatus.Active
                    || contract.Status == ContractStatus.Approved
                    || contract.Status == ContractStatus.Expired))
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

    /// <summary>Bảng giá đang áp dụng của Khách hàng đã liên kết; lịch sử phiên bản giá thuộc TASK-36.</summary>
    [HttpGet("price-lists")]
    [Authorize(AuthenticationSchemes = CustomerPortalModule.AuthenticationScheme)]
    public async Task<IActionResult> PriceLists(CancellationToken cancellationToken)
    {
        if (currentCustomer.CustomerId is not { } customerId)
            return NotLinked();

        var priceLists = await db.Set<PriceList>().AsNoTracking()
            .Where(priceList => priceList.CustomerId == customerId && priceList.Status == "Active")
            .OrderByDescending(priceList => priceList.EffectiveFrom)
            .Select(priceList => new
            {
                id = priceList.Id,
                code = priceList.Code,
                versionNumber = priceList.VersionNumber,
                effectiveFrom = priceList.EffectiveFrom,
                effectiveTo = priceList.EffectiveTo
            })
            .ToListAsync(cancellationToken);

        return Ok(priceLists);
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
