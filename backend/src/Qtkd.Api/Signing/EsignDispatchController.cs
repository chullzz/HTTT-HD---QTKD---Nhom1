using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Signing;

[ApiController]
[Authorize]
[Route("api/v1/esign/sessions")]
public sealed class EsignDispatchController(
    EsignService signing,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("{sessionId:guid}/dispatch-status")]
    public async Task<IActionResult> GetDispatchStatus(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var status = await signing.GetDispatchStatusAsync(sessionId, cancellationToken);
            var isContractDocument = status.DocumentType is "Contract" or "Addendum";
            var canView = status.CreatedBy == currentUser.Id
                || (isContractDocument && currentUser.HasPermission(Permissions.ContractViewAll))
                || currentUser.HasPermission(Permissions.AuditLogView)
                || string.Equals(currentUser.RoleCode, RoleCodes.QuanTri, StringComparison.OrdinalIgnoreCase);

            if (!canView)
            {
                return Forbid();
            }

            return Ok(status);
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }
}
