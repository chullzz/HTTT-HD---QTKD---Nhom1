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
    IEnumerable<ISigningDocumentHandler> documentHandlers,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("{sessionId:guid}/dispatch-status")]
    public async Task<IActionResult> GetDispatchStatus(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            var status = await signing.GetDispatchStatusAsync(sessionId, cancellationToken);
            var canView = status.CreatedBy == currentUser.Id
                || currentUser.HasPermission(Permissions.AuditLogView)
                || string.Equals(currentUser.RoleCode, RoleCodes.QuanTri, StringComparison.OrdinalIgnoreCase);

            if (!canView)
            {
                var handler = documentHandlers.FirstOrDefault(h =>
                    string.Equals(h.DocumentType, status.DocumentType, StringComparison.OrdinalIgnoreCase));
                if (handler is not null)
                {
                    var document = await handler.GetDocumentAsync(status.DocumentId, cancellationToken);
                    canView = document is not null && handler.CanView(document, currentUser);
                }
                else
                {
                    var isContractDocument = string.Equals(status.DocumentType, "Contract", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(status.DocumentType, "Addendum", StringComparison.OrdinalIgnoreCase);
                    canView = isContractDocument && currentUser.HasPermission(Permissions.ContractViewAll);
                }
            }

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
