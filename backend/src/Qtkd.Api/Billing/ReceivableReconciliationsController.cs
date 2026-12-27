using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Qtkd.Api.Attachments;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

public class RespondReceivableReconciliationFormRequest
{
    public string? Status { get; set; }
    public string? Message { get; set; }
    public string? ResolutionResult { get; set; }
    public List<IFormFile>? Files { get; set; }
}

/// <summary>
/// API nội bộ Kế toán tiếp nhận, trao đổi và ghi kết quả xử lý Đề nghị đối chiếu công nợ của Khách hàng (PB-64, UC-63, TASK-97).
/// Tách route <c>/api/v1/receivable-reconciliations</c> độc lập với <c>/api/v1/receivables</c> (TASK-94/95).
/// </summary>
[ApiController]
[Route("api/v1/receivable-reconciliations")]
[Authorize]
public class ReceivableReconciliationsController(
    ReceivableReconciliationsService service,
    ICurrentUser currentUser) : ControllerBase
{
    private const long MaxUploadRequestBytes =
        (AttachmentRules.MaxFilesPerUpload * AttachmentRules.MaxFileSizeBytes) + (1024 * 1024);

    [HttpGet]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> List(
        [FromQuery] string? status = null,
        [FromQuery] Guid? customerId = null,
        [FromQuery] string? requestCode = null,
        CancellationToken cancellationToken = default)
    {
        var result = await service.ListAsync(status, customerId, requestCode, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> GetDetail(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetDetailAsync(id, cancellationToken);
        return ToActionResult(result);
    }

    [HttpPost("{id:guid}/respond")]
    [RequirePermission(Permissions.SettlementCreate)]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    public async Task<IActionResult> Respond(
        Guid id,
        [FromForm] RespondReceivableReconciliationFormRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await service.RespondAsync(
            id,
            currentUser.Id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            new RespondReceivableReconciliationInput(
                request.Status,
                request.Message,
                request.ResolutionResult,
                request.Files),
            cancellationToken);

        return ToActionResult(result);
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    [RequirePermission(Permissions.SettlementView)]
    public async Task<IActionResult> DownloadAttachment(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var result = await service.OpenAttachmentAsync(id, attachmentId, cancellationToken);
        if (result.Data is null)
            return Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

        return File(result.Data.Stream, result.Data.ContentType, result.Data.FileName, enableRangeProcessing: true);
    }

    private IActionResult ToActionResult<T>(ReceivableReconciliationOperationResult<T> result) =>
        result.Data is not null
            ? StatusCode(result.StatusCode, result.Data)
            : Error(result.StatusCode, result.ErrorCode!, result.ErrorMessage!, result.Errors);

    private ObjectResult Error(
        int statusCode,
        string code,
        string message,
        Dictionary<string, string[]>? errors = null) =>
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
