using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Signing;

public sealed record SendContractForSigningRequest(
    int ExpectedVersion,
    Guid DirectorUserId,
    string? CustomerSignerName,
    string? CustomerSignerEmail,
    Guid? CustomerAccountId = null);

/// <summary>
/// API nội bộ cho luồng Gửi ký điện tử từ Hợp đồng / Phụ lục Đã duyệt (UC-16, PB-18, TASK-66).
/// </summary>
[ApiController]
[Route("api/v1/signing")]
[Authorize]
public sealed class ContractSigningController(
    ContractSigningService service,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("contracts/{contractId:guid}/preview")]
    public async Task<IActionResult> Preview(Guid contractId, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(Permissions.ContractView)
            && !currentUser.HasPermission(Permissions.ContractViewAll)
            && !currentUser.HasPermission(Permissions.AmendmentView))
        {
            return Forbid();
        }

        var result = await service.GetPreviewAsync(
            contractId,
            currentUser.Id,
            currentUser.HasPermission(Permissions.ContractSubmit),
            currentUser.HasPermission(Permissions.AmendmentSubmit),
            cancellationToken);

        return ToActionResult(result);
    }

    [HttpPost("contracts/{contractId:guid}/send")]
    public async Task<IActionResult> Send(
        Guid contractId,
        [FromBody] SendContractForSigningRequest request,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var result = await service.SendAsync(
            contractId,
            currentUser.Id,
            currentUser.HasPermission(Permissions.ContractSubmit),
            currentUser.HasPermission(Permissions.AmendmentSubmit),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            idempotencyKey,
            new SendContractForSigningInput(
                request.ExpectedVersion,
                request.DirectorUserId,
                request.CustomerSignerName,
                request.CustomerSignerEmail,
                request.CustomerAccountId),
            cancellationToken);

        return ToActionResult(result);
    }

    private IActionResult ToActionResult<T>(SigningOperationResult<T> result) =>
        result.Data is not null
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new
            {
                code = result.ErrorCode,
                message = result.ErrorMessage,
                errors = result.Errors,
            });
}
