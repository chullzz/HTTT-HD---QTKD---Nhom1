using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.Signing;

namespace Qtkd.Api.Billing;

/// <summary>Gửi ký điện tử Bảng thanh toán Đã duyệt (UC-16, PB-43, PAY-06).</summary>
[ApiController]
[Route("api/v1/signing/payment-sheets")]
public sealed class PaymentSheetSigningController(PaymentSheetSigningService service) : ControllerBase
{
    [HttpGet("{id:guid}/preview")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> Preview(Guid id, CancellationToken cancellationToken) =>
        ToActionResult(await service.GetPreviewAsync(id, cancellationToken));

    [HttpPost("{id:guid}/send")]
    [RequirePermission(Permissions.SettlementCreate)]
    public async Task<IActionResult> Send(
        Guid id,
        [FromBody] SendContractForSigningRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ToActionResult(await service.SendAsync(
            id,
            new SendContractForSigningInput(
                request.ExpectedVersion,
                request.DirectorUserId,
                request.CustomerSignerName,
                request.CustomerSignerEmail,
                request.CustomerAccountId),
            idempotencyKey,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken));

    private IActionResult ToActionResult<T>(SigningOperationResult<T> result) =>
        result.Data is not null
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { code = result.ErrorCode, message = result.ErrorMessage, errors = result.Errors });
}
