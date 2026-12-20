using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Approvals;

public sealed record WorkflowStepSummary(
    Guid Id,
    int OrderNo,
    string Name,
    string? ApproverRoleCode,
    Guid? ApproverUserId);

public sealed record WorkflowVersionSummary(
    Guid Id,
    string Name,
    string DocumentType,
    int VersionNumber,
    [property: JsonConverter(typeof(JsonStringEnumConverter<WorkflowDefinitionStatus>))]
    WorkflowDefinitionStatus Status,
    int Version,
    IReadOnlyList<WorkflowStepSummary> Steps);

public sealed record WorkflowActivationPreview(
    WorkflowVersionSummary TargetWorkflow,
    WorkflowVersionSummary? CurrentActiveWorkflow,
    int RunningInstanceCount);

public sealed record WorkflowActivationResult(
    WorkflowVersionSummary ActivatedWorkflow,
    int? PreviousActiveVersionNumber);

public sealed record WorkflowStepValidationError(int OrderNo, string StepName, string Message);

public sealed class WorkflowStepValidationException(
    string message,
    IReadOnlyList<WorkflowStepValidationError> stepErrors) : ApprovalValidationException(message)
{
    public IReadOnlyList<WorkflowStepValidationError> StepErrors { get; } = stepErrors;
}

/// <summary>
/// UC-20, PB-22: Xem danh sách phiên bản quy trình, kiểm tra điều kiện kích hoạt và kích hoạt phiên bản Nháp.
/// </summary>
public interface IWorkflowVersionService
{
    Task<IReadOnlyList<WorkflowVersionSummary>> ListAsync(string? documentType, CancellationToken cancellationToken = default);

    Task<WorkflowActivationPreview> GetActivationPreviewAsync(Guid workflowId, CancellationToken cancellationToken = default);

    Task<WorkflowActivationResult> ActivateAsync(
        Guid workflowId,
        int expectedVersion,
        Guid actorUserId,
        CancellationToken cancellationToken = default);
}

public sealed class WorkflowVersionService(AppDbContext db, TimeProvider clock) : IWorkflowVersionService
{
    public async Task<IReadOnlyList<WorkflowVersionSummary>> ListAsync(
        string? documentType,
        CancellationToken cancellationToken = default)
    {
        var query = db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .Include(w => w.Steps)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(documentType))
        {
            var trimmed = documentType.Trim();
            query = query.Where(w => w.DocumentType == trimmed);
        }

        var items = await query
            .OrderBy(w => w.DocumentType)
            .ThenByDescending(w => w.VersionNumber)
            .ToListAsync(cancellationToken);

        return items.Select(ToSummary).ToList();
    }

    public async Task<WorkflowActivationPreview> GetActivationPreviewAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        var target = await db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .Include(w => w.Steps)
            .SingleOrDefaultAsync(w => w.Id == workflowId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy phiên bản Quy trình phê duyệt.");

        if (target.Status != WorkflowDefinitionStatus.Draft)
        {
            throw new ApprovalConflictException(
                "Chỉ kích hoạt được phiên bản ở trạng thái Nháp. Hãy sao chép thành phiên bản Nháp mới nếu muốn dùng lại.");
        }

        await ValidateStepsAsync(target, cancellationToken);

        var currentActive = await db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .Include(w => w.Steps)
            .SingleOrDefaultAsync(
                w => w.DocumentType == target.DocumentType && w.Status == WorkflowDefinitionStatus.Active,
                cancellationToken);

        var runningCount = currentActive is null
            ? 0
            : await db.Set<ApprovalInstance>()
                .CountAsync(
                    i => i.WorkflowDefinitionId == currentActive.Id && i.Status == ApprovalInstanceStatus.Running,
                    cancellationToken);

        return new WorkflowActivationPreview(
            ToSummary(target),
            currentActive is null ? null : ToSummary(currentActive),
            runningCount);
    }

    public async Task<WorkflowActivationResult> ActivateAsync(
        Guid workflowId,
        int expectedVersion,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var targetMeta = await db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .Where(w => w.Id == workflowId)
            .Select(w => new { w.Id, w.DocumentType })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy phiên bản Quy trình phê duyệt.");

        // Tuần tự hóa thao tác kích hoạt theo từng Loại hồ sơ để tránh xung đột khi hai quản trị viên kích hoạt cùng lúc.
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM workflow_definitions WHERE document_type = {targetMeta.DocumentType} FOR UPDATE",
                cancellationToken);
        }

        var target = await db.Set<WorkflowDefinition>()
            .Include(w => w.Steps)
            .SingleOrDefaultAsync(w => w.Id == workflowId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy phiên bản Quy trình phê duyệt.");

        if (target.Status != WorkflowDefinitionStatus.Draft)
        {
            throw new ApprovalConflictException(
                "Phiên bản quy trình không còn ở trạng thái Nháp, vui lòng tải lại.");
        }

        if (target.Version != expectedVersion)
        {
            throw new ApprovalConflictException(
                "Phiên bản quy trình vừa bị thay đổi bởi thao tác khác, vui lòng tải lại.");
        }

        await ValidateStepsAsync(target, cancellationToken);

        var currentActive = await db.Set<WorkflowDefinition>()
            .SingleOrDefaultAsync(
                w => w.DocumentType == target.DocumentType
                    && w.Status == WorkflowDefinitionStatus.Active
                    && w.Id != target.Id,
                cancellationToken);

        int? previousActiveVersionNumber = null;
        Guid? previousActiveWorkflowId = null;

        if (currentActive is not null)
        {
            previousActiveWorkflowId = currentActive.Id;
            previousActiveVersionNumber = currentActive.VersionNumber;
            currentActive.Status = WorkflowDefinitionStatus.Inactive;
            currentActive.Version++;

            // Lưu bản cũ về Inactive trước khi bật Active bản mới để thỏa partial unique index trong cùng transaction.
            await db.SaveChangesAsync(cancellationToken);
        }

        var now = clock.GetUtcNow();
        target.Status = WorkflowDefinitionStatus.Active;
        target.Version++;

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = actorUserId,
            Action = "ActivateWorkflowVersion",
            EntityType = "WorkflowDefinition",
            EntityId = target.Id,
            EntityCode = $"{target.DocumentType}:v{target.VersionNumber}",
            StatusBefore = nameof(WorkflowDefinitionStatus.Draft),
            StatusAfter = nameof(WorkflowDefinitionStatus.Active),
            ChangesJson = JsonSerializer.Serialize(new
            {
                before = new
                {
                    status = nameof(WorkflowDefinitionStatus.Draft),
                    previousActiveWorkflowId,
                    previousActiveVersionNumber,
                },
                after = new
                {
                    status = nameof(WorkflowDefinitionStatus.Active),
                    activatedWorkflowId = target.Id,
                    activatedVersionNumber = target.VersionNumber,
                    documentType = target.DocumentType,
                }
            }),
            CreatedAt = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new WorkflowActivationResult(ToSummary(target), previousActiveVersionNumber);
    }

    private async Task ValidateStepsAsync(WorkflowDefinition workflow, CancellationToken cancellationToken)
    {
        var orderedSteps = workflow.Steps.OrderBy(s => s.OrderNo).ToList();
        if (orderedSteps.Count == 0)
        {
            throw new WorkflowStepValidationException(
                "Quy trình phê duyệt phải có ít nhất một Bước duyệt trước khi kích hoạt.",
                []);
        }

        var stepErrors = new List<WorkflowStepValidationError>();
        for (var i = 0; i < orderedSteps.Count; i++)
        {
            var step = orderedSteps[i];
            if (step.OrderNo != i + 1)
            {
                stepErrors.Add(new WorkflowStepValidationError(
                    step.OrderNo,
                    step.Name,
                    $"Thứ tự bước duyệt phải liên tục từ 1 (phát hiện bước thứ {i + 1} có OrderNo = {step.OrderNo})."));
            }

            var hasUser = step.ApproverUserId.HasValue;
            var hasRole = !string.IsNullOrWhiteSpace(step.ApproverRoleCode);
            if (hasUser == hasRole)
            {
                stepErrors.Add(new WorkflowStepValidationError(
                    step.OrderNo,
                    step.Name,
                    "Mỗi bước duyệt phải chỉ định đúng một Vai trò hoặc một Người dùng cụ thể."));
                continue;
            }

            var hasActiveApprover = await HasActiveEligibleApproverAsync(step, cancellationToken);
            if (!hasActiveApprover)
            {
                stepErrors.Add(new WorkflowStepValidationError(
                    step.OrderNo,
                    step.Name,
                    $"Bước '{step.Name}' không có Người dùng đang hoạt động nào có quyền phê duyệt."));
            }
        }

        if (stepErrors.Count > 0)
        {
            throw new WorkflowStepValidationException(
                "Cấu hình bước duyệt chưa hợp lệ, vui lòng kiểm tra lại trước khi kích hoạt.",
                stepErrors);
        }
    }

    private async Task<bool> HasActiveEligibleApproverAsync(WorkflowStep step, CancellationToken cancellationToken)
    {
        var query = db.Set<User>()
            .WithoutLockedAccounts()
            .AsNoTracking();

        if (step.ApproverUserId is { } userId)
        {
            query = query.Where(u => u.Id == userId);
        }
        else
        {
            query = query.Where(u => u.Role.Code == step.ApproverRoleCode);
        }

        var candidates = await query
            .Select(u => u.Role.Permissions)
            .ToListAsync(cancellationToken);

        return candidates.Any(permissions => ApprovalPermissionImpact.CanDecide(permissions ?? []));
    }

    private static WorkflowVersionSummary ToSummary(WorkflowDefinition workflow) =>
        new(
            workflow.Id,
            workflow.Name,
            workflow.DocumentType,
            workflow.VersionNumber,
            workflow.Status,
            workflow.Version,
            workflow.Steps
                .OrderBy(s => s.OrderNo)
                .Select(s => new WorkflowStepSummary(s.Id, s.OrderNo, s.Name, s.ApproverRoleCode, s.ApproverUserId))
                .ToList());
}
