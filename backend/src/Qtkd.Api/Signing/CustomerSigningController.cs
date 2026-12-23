using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Signing;

/// <summary>
/// Bộ API Khách hàng ký điện tử từ xa và Từ chối ký / Đề nghị gửi lại (TASK-68, UC-60, UC-61, PB-61, PB-62).
/// Hỗ trợ song song hai phương thức xác thực:
/// 1) Liên kết ký an toàn truyền qua header <c>X-Signing-Token</c>
/// 2) Tài khoản Cổng khách hàng (TASK-24.1) truyền qua <c>Authorization: Bearer ...</c> (scheme <c>CustomerPortal</c>)
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/customer-portal/signing-sessions")]
public sealed class CustomerSigningController(
    CustomerSigningService customerSigning,
    CustomerSigningLinkTokenService linkTokens) : ControllerBase
{
    public const string SigningTokenHeader = "X-Signing-Token";

    [HttpGet("{sessionId:guid}")]
    public async Task<IActionResult> GetById(Guid sessionId, CancellationToken cancellationToken)
    {
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var detail = await customerSigning.GetSessionAsync(sessionId, actor!, cancellationToken);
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
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var pdf = await customerSigning.OpenPdfAsync(sessionId, actor!, cancellationToken);
            Response.Headers.Append("X-Document-Sha256", pdf.PdfHash);
            return File(pdf.Stream, "application/pdf", enableRangeProcessing: false);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/otp")]
    public async Task<IActionResult> RequestOtp(Guid sessionId, CancellationToken cancellationToken)
    {
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var response = await customerSigning.RequestOtpAsync(sessionId, actor!, cancellationToken);
            return Ok(response);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/sign")]
    public async Task<IActionResult> SubmitSign(
        Guid sessionId,
        [FromBody] SubmitCustomerSignRequest? request,
        CancellationToken cancellationToken)
    {
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await customerSigning.SubmitSignAsync(
                sessionId,
                actor!,
                request ?? new SubmitCustomerSignRequest(DocumentHash: null),
                idempotencyKey,
                cancellationToken);
            return Ok(result);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/decline")]
    public async Task<IActionResult> Decline(
        Guid sessionId,
        [FromBody] DeclineCustomerSignRequest? request,
        CancellationToken cancellationToken)
    {
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var detail = await customerSigning.DeclineAsync(
                sessionId,
                actor!,
                request ?? new DeclineCustomerSignRequest(Reason: null),
                idempotencyKey,
                cancellationToken);
            return Ok(detail);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    [HttpPost("{sessionId:guid}/resend-request")]
    public async Task<IActionResult> RequestResend(
        Guid sessionId,
        [FromBody] RequestCustomerResendRequest? request,
        CancellationToken cancellationToken)
    {
        var (actor, errorResult) = await ResolveActorAsync(sessionId);
        if (errorResult is not null) return errorResult;

        try
        {
            var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await customerSigning.RequestResendAsync(
                sessionId,
                actor!,
                request ?? new RequestCustomerResendRequest(Reason: null),
                idempotencyKey,
                cancellationToken);
            return result.Duplicate ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }

    private async Task<(CustomerSigningActor? Actor, IActionResult? Error)> ResolveActorAsync(Guid sessionId)
    {
        var linkTokenHeader = Request.Headers[SigningTokenHeader].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(linkTokenHeader))
        {
            try
            {
                var payload = linkTokens.ValidateToken(linkTokenHeader, sessionId);
                return (new CustomerSigningActor(
                    IsLinkToken: true,
                    CustomerAccountId: null,
                    CustomerId: null,
                    Email: payload.SignerEmail,
                    DisplayName: null,
                    TokenRoundOrder: payload.RoundOrder), null);
            }
            catch (EsignException error)
            {
                return (null, EsignWebhookRequest.ToResponse(error));
            }
        }

        var authResult = await HttpContext.AuthenticateAsync(CustomerPortalModule.AuthenticationScheme);
        if (!authResult.Succeeded || authResult.Principal is null)
        {
            return (null, Unauthorized(new
            {
                code = "esign.customer.unauthorized",
                message = "Vui lòng đăng nhập Cổng khách hàng hoặc mở bằng liên kết ký hợp lệ.",
            }));
        }

        var principal = authResult.Principal;
        if (!Guid.TryParse(principal.FindFirstValue(AppClaimTypes.CustomerAccountId), out var accountId))
        {
            return (null, Unauthorized(new
            {
                code = "esign.customer.unauthorized",
                message = "Phiên đăng nhập Cổng khách hàng không hợp lệ.",
            }));
        }

        Guid? customerId = null;
        if (HttpContext.Items.TryGetValue(CustomerPortalModule.ResolvedCustomerIdItemKey, out var resolvedObj))
        {
            customerId = resolvedObj as Guid?;
        }
        else if (Guid.TryParse(principal.FindFirstValue(AppClaimTypes.CustomerId), out var parsedCustomerId))
        {
            customerId = parsedCustomerId;
        }

        if (!customerId.HasValue)
        {
            return (null, new ObjectResult(new
            {
                code = "customer_portal.not_linked",
                message = "Tài khoản Cổng khách hàng chưa được liên kết với hồ sơ Khách hàng.",
            })
            { StatusCode = StatusCodes.Status403Forbidden });
        }

        var email = (principal.FindFirstValue(AppClaimTypes.Email)
            ?? principal.FindFirstValue(ClaimTypes.Email))?.Trim() ?? string.Empty;
        var displayName = (principal.FindFirstValue(AppClaimTypes.FullName)
            ?? principal.FindFirstValue(ClaimTypes.Name))?.Trim();

        return (new CustomerSigningActor(
            IsLinkToken: false,
            CustomerAccountId: accountId,
            CustomerId: customerId,
            Email: email,
            DisplayName: displayName), null);
    }
}
