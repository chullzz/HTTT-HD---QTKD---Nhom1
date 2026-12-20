using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Approvals;

/// <summary>
/// UC-13, PB-15: tạo và sửa Quy trình phê duyệt theo Loại hồ sơ. Chỉ phiên bản Nháp được sửa/xóa;
/// muốn đổi quy trình đang dùng thì tạo phiên bản Nháp mới (sao chép bước), nên Lượt duyệt đang chạy
/// vẫn giữ phiên bản cũ. Sửa bước ở UC-14, kích hoạt ở UC-20 (PB-22).
/// Nhật ký trước/sau do <c>AuditLogInterceptor</c> ghi trong cùng SaveChanges.
/// </summary>
[ApiController]
[Route("api/v1/workflows")]
[RequirePermission(Permissions.SystemManage)]
public class WorkflowsController(AppDbContext db, IWorkflowVersionService workflowVersions, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? documentType, CancellationToken ct)
    {
        var type = Clean(documentType);
        var query = type is null ? Details : Details.Where(w => w.DocumentType == type);
        return Ok(await query.OrderBy(w => w.DocumentType).ThenByDescending(w => w.VersionNumber).ToListAsync(ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await Details.SingleOrDefaultAsync(w => w.Id == id, ct) is { } row ? Ok(row) : NotFound();

    [HttpPost]
    public async Task<IActionResult> Create(WorkflowInput input, CancellationToken ct)
    {
        var documentType = input.DocumentType?.Trim() ?? "";
        var errors = InputErrors(input);
        var typeStatus = await db.Set<DocumentType>().Where(t => t.Code == documentType).Select(t => t.Status).SingleOrDefaultAsync(ct);
        if (typeStatus is null) errors["documentType"] = ["Loại hồ sơ không tồn tại."];
        else if (typeStatus != "Active") errors["documentType"] = ["Loại hồ sơ đã ngừng sử dụng."];

        WorkflowDefinition? source = null;
        if (input.SourceWorkflowId is { } sourceId)
        {
            source = await db.Set<WorkflowDefinition>().AsNoTracking().Include(w => w.Steps).SingleOrDefaultAsync(w => w.Id == sourceId, ct);
            if (source is null) return NotFound(new { title = "Không tìm thấy phiên bản quy trình để sao chép." });
            if (source.DocumentType != documentType)
                errors["sourceWorkflowId"] = ["Phiên bản sao chép phải cùng Loại hồ sơ."];
        }
        if (errors.Count > 0) return Invalid(errors);

        var workflow = new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Name = input.Name!.Trim(),
            Description = Clean(input.Description) ?? source?.Description,
            DocumentType = documentType,
            VersionNumber = await db.Set<WorkflowDefinition>().Where(w => w.DocumentType == documentType).MaxAsync(w => (int?)w.VersionNumber, ct) + 1 ?? 1,
            Status = WorkflowDefinitionStatus.Draft,
        };
        workflow.Steps.AddRange((source?.Steps ?? []).Select(s => new WorkflowStep
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = workflow.Id,
            OrderNo = s.OrderNo,
            Name = s.Name,
            ApproverRoleCode = s.ApproverRoleCode,
            ApproverUserId = s.ApproverUserId,
        }));
        db.Add(workflow);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        // Hai người cùng tạo phiên bản cho một Loại hồ sơ: người sau nhận 409 rồi thử lại.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_workflow_definitions_document_type_version" })
        {
            return Conflict(new { title = "Vừa có phiên bản khác được tạo cho Loại hồ sơ này. Hãy thử lại.", code = "workflow.version_taken" });
        }

        return CreatedAtAction(nameof(Get), new { id = workflow.Id }, await Details.SingleAsync(w => w.Id == workflow.Id, ct));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, WorkflowInput input, CancellationToken ct)
    {
        var workflow = await db.Set<WorkflowDefinition>().SingleOrDefaultAsync(w => w.Id == id, ct);
        if (workflow is null) return NotFound();
        if (workflow.Status != WorkflowDefinitionStatus.Draft) return NotDraft();
        if (input.Version != workflow.Version) return StaleConflict();
        var errors = InputErrors(input);
        if (errors.Count > 0) return Invalid(errors);

        workflow.Name = input.Name!.Trim();
        workflow.Description = Clean(input.Description);
        workflow.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleConflict();
        }
        return Ok(await Details.SingleAsync(w => w.Id == id, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var workflow = await db.Set<WorkflowDefinition>().Include(w => w.Steps).SingleOrDefaultAsync(w => w.Id == id, ct);
        if (workflow is null) return NotFound();
        // Nháp chưa từng kích hoạt nên không có Lượt duyệt nào tham chiếu tới.
        if (workflow.Status != WorkflowDefinitionStatus.Draft) return NotDraft();

        db.Remove(workflow);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleConflict();
        }
        return NoContent();
    }

    private IQueryable<WorkflowDetails> Details =>
        db.Set<WorkflowDefinition>().AsNoTracking().Select(w => new WorkflowDetails
        {
            Id = w.Id,
            DocumentType = w.DocumentType,
            Name = w.Name,
            Description = w.Description,
            VersionNumber = w.VersionNumber,
            Status = w.Status,
            Version = w.Version,
            Steps = w.Steps.OrderBy(s => s.OrderNo).Select(s => new WorkflowStepDetails
            {
                Id = s.Id,
                OrderNo = s.OrderNo,
                Name = s.Name,
                ApproverRoleCode = s.ApproverRoleCode,
                ApproverUserId = s.ApproverUserId,
            }).ToList(),
        });

    private static Dictionary<string, string[]> InputErrors(WorkflowInput input)
    {
        var errors = new Dictionary<string, string[]>();
        if ((input.Name?.Trim().Length ?? 0) is 0 or > 200) errors["name"] = ["Tên quy trình bắt buộc, tối đa 200 ký tự."];
        if (Clean(input.Description)?.Length > 1000) errors["description"] = ["Mô tả tối đa 1000 ký tự."];
        return errors;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private BadRequestObjectResult Invalid(Dictionary<string, string[]> errors) =>
        BadRequest(new { title = "Thông tin Quy trình phê duyệt không hợp lệ.", errors });

    private ConflictObjectResult NotDraft() =>
        Conflict(new { title = "Chỉ sửa hoặc xóa được phiên bản Nháp. Hãy tạo phiên bản mới.", code = "workflow.not_draft" });

    private ConflictObjectResult StaleConflict() =>
        Conflict(new { title = "Quy trình vừa được người khác cập nhật. Hãy tải lại.", code = "workflow.stale" });

    [HttpGet("{workflowId:guid}/activation-preview")]
    public async Task<ActionResult<WorkflowActivationPreview>> GetActivationPreview(
        Guid workflowId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await workflowVersions.GetActivationPreviewAsync(workflowId, cancellationToken));
        }
        catch (ApprovalNotFoundException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (WorkflowStepValidationException ex)
        {
            return BadRequest(new { title = ex.Message, stepErrors = ex.StepErrors });
        }
        catch (ApprovalValidationException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (ApprovalConflictException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }

    [HttpPost("{workflowId:guid}/activate")]
    public async Task<ActionResult<WorkflowActivationResult>> Activate(
        Guid workflowId,
        ActivateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await workflowVersions.ActivateAsync(workflowId, request.Version, currentUser.Id, cancellationToken);
            return Ok(result);
        }
        catch (ApprovalNotFoundException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (WorkflowStepValidationException ex)
        {
            return BadRequest(new { title = ex.Message, stepErrors = ex.StepErrors });
        }
        catch (ApprovalValidationException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (ApprovalConflictException ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(
                detail: "Phiên bản quy trình vừa bị thay đổi bởi thao tác khác, vui lòng tải lại.",
                statusCode: StatusCodes.Status409Conflict);
        }
    }
}

/// <summary><c>DocumentType</c> và <c>SourceWorkflowId</c> chỉ dùng khi tạo; <c>Version</c> chỉ dùng khi sửa.</summary>
public sealed record WorkflowInput(string? DocumentType, string? Name, string? Description, Guid? SourceWorkflowId, int? Version);

public sealed class WorkflowDetails
{
    public Guid Id { get; init; }
    public required string DocumentType { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public int VersionNumber { get; init; }
    [JsonConverter(typeof(JsonStringEnumConverter<WorkflowDefinitionStatus>))]
    public WorkflowDefinitionStatus Status { get; init; }
    public int Version { get; init; }
    public required List<WorkflowStepDetails> Steps { get; init; }
}

public sealed class WorkflowStepDetails
{
    public Guid Id { get; init; }
    public int OrderNo { get; init; }
    public required string Name { get; init; }
    public string? ApproverRoleCode { get; init; }
    public Guid? ApproverUserId { get; init; }
}

public sealed record ActivateWorkflowRequest(int Version);
