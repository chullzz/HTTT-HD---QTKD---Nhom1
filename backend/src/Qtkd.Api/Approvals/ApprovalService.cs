using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Approvals;

/// <summary>
/// Engine phê duyệt dùng chung (ADR 0005, ADR 0006). Quy trình và các Bước duyệt đọc từ dữ liệu;
/// Loại hồ sơ cắm vào qua <see cref="IDocumentApprovalHandler"/>.
/// </summary>
public sealed class ApprovalService(
    AppDbContext db, IEnumerable<IDocumentApprovalHandler> handlers, RolePermissionAccess rolePermissions) : IApprovalService
{
    public async Task<ApprovalInstance> SubmitAsync(string documentType, Guid documentId, Guid submittedByUserId, CancellationToken cancellationToken = default)
    {
        var running = await FindRunningInstanceTrackedAsync(documentType, documentId, cancellationToken);
        if (running is not null)
        {
            if (running.SubmittedByUserId != submittedByUserId)
            {
                throw new ApprovalForbiddenException("Hồ sơ đang có Lượt duyệt do người khác Gửi duyệt.");
            }

            return running;
        }

        var handler = FindHandler(documentType);
        // ADR 0016: đọc cấu hình hiện hành của Loại hồ sơ; không khai báo thì coi như Kết thúc (ADR 0004).
        var allowsResubmit = await db.Set<DocumentType>()
            .AnyAsync(t => t.Code == documentType && t.RejectionBehavior == RejectionBehavior.AllowResubmit, cancellationToken);
        if (!allowsResubmit && await HasRejectedInstanceAsync(documentType, documentId, cancellationToken))
        {
            throw new ApprovalConflictException("Hồ sơ đã bị Từ chối, không gửi duyệt lại được (ADR 0004).");
        }

        if (!await handler.CanSubmitAsync(documentId, submittedByUserId, cancellationToken))
        {
            throw new ApprovalValidationException("Hồ sơ chưa đủ điều kiện để gửi duyệt.");
        }

        var workflow = await db.Set<WorkflowDefinition>()
            .Include(d => d.Steps)
            .SingleOrDefaultAsync(d => d.DocumentType == documentType && d.Status == WorkflowDefinitionStatus.Active, cancellationToken)
            ?? throw new ApprovalValidationException($"Loại hồ sơ '{documentType}' chưa có Quy trình phê duyệt đang hoạt động.");

        var workflowSteps = workflow.Steps.OrderBy(s => s.OrderNo).ToList();
        if (workflowSteps.Count == 0)
        {
            throw new ApprovalValidationException($"Quy trình phê duyệt của Loại hồ sơ '{documentType}' chưa có Bước duyệt nào.");
        }

        var firstWorkflowStep = workflowSteps[0];
        var instance = new ApprovalInstance
        {
            Id = Guid.NewGuid(),
            DocumentType = documentType,
            DocumentId = documentId,
            WorkflowDefinitionId = workflow.Id,
            WorkflowVersionNumber = workflow.VersionNumber,
            Status = ApprovalInstanceStatus.Running,
            SubmittedByUserId = submittedByUserId,
            SubmittedAtUtc = DateTimeOffset.UtcNow,
        };

        foreach (var workflowStep in workflowSteps)
        {
            instance.Steps.Add(new ApprovalInstanceStep
            {
                Id = Guid.NewGuid(),
                WorkflowStepId = workflowStep.Id,
                OrderNo = workflowStep.OrderNo,
                Status = workflowStep.Id == firstWorkflowStep.Id ? ApprovalStepStatus.InProgress : ApprovalStepStatus.Pending,
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var firstInstanceStep = instance.Steps.Single(s => s.OrderNo == firstWorkflowStep.OrderNo);
        await SnapshotApproversAsync(firstInstanceStep, firstWorkflowStep, submittedByUserId, cancellationToken);

        db.Set<ApprovalInstance>().Add(instance);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Hai lần Gửi duyệt đồng thời: ràng buộc duy nhất có điều kiện trong DB giữ đúng một Lượt duyệt
            // đang chạy (ADR 0005), lần gửi sau trả về Lượt duyệt hiện có.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            var existing = await FindRunningInstanceTrackedAsync(documentType, documentId, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }

            throw;
        }

        // Trạng thái Hồ sơ đổi trong cùng transaction với Lượt duyệt, qua interface của Loại hồ sơ (ADR 0005).
        await handler.OnSubmittedAsync(documentId, cancellationToken);
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = submittedByUserId,
            Action = "SubmitApproval",
            EntityType = documentType,
            EntityId = documentId,
            StatusBefore = "Draft",
            StatusAfter = "PendingApproval",
            CreatedAt = instance.SubmittedAtUtc
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return instance;
    }

    public Task<ApprovalInstance> ApproveAsync(Guid approvalInstanceId, Guid approverUserId, string? note = null, CancellationToken cancellationToken = default) =>
        ActAsync(approvalInstanceId, approverUserId, ApprovalAction.Approve, note, cancellationToken);

    public Task<ApprovalInstance> RequestRevisionAsync(Guid approvalInstanceId, Guid approverUserId, string reason, CancellationToken cancellationToken = default) =>
        ActAsync(approvalInstanceId, approverUserId, ApprovalAction.RequestRevision, reason, cancellationToken);

    public Task<ApprovalInstance> RejectAsync(Guid approvalInstanceId, Guid approverUserId, string reason, CancellationToken cancellationToken = default) =>
        ActAsync(approvalInstanceId, approverUserId, ApprovalAction.Reject, reason, cancellationToken);

    public async Task<IReadOnlyList<Guid>> CancelRunningInstanceAsync(
        string documentType,
        Guid documentId,
        Guid cancelledByUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var running = await FindRunningInstanceTrackedAsync(documentType, documentId, cancellationToken);
        if (running is null)
        {
            return [];
        }

        var now = DateTimeOffset.UtcNow;
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > 1000 })
        {
            trimmedReason = trimmedReason[..1000];
        }

        var currentStepApprovers = running.Steps
            .Where(s => s.Status == ApprovalStepStatus.InProgress)
            .SelectMany(s => s.Approvers.Select(a => a.UserId))
            .Distinct()
            .ToList();

        running.Status = ApprovalInstanceStatus.Cancelled;
        running.CompletedAtUtc = now;

        foreach (var step in running.Steps.Where(s => s.Status is ApprovalStepStatus.InProgress or ApprovalStepStatus.Pending))
        {
            step.Status = ApprovalStepStatus.Cancelled;
            step.CompletedByUserId = cancelledByUserId;
            step.Reason = trimmedReason;
            step.CompletedAtUtc = now;
        }

        return currentStepApprovers;
    }

    private async Task<ApprovalInstance> ActAsync(
        Guid approvalInstanceId,
        Guid approverUserId,
        ApprovalAction action,
        string? comment,
        CancellationToken cancellationToken)
    {
        var trimmedComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (action != ApprovalAction.Approve && trimmedComment is null)
        {
            throw new ApprovalValidationException("Yêu cầu sửa và Từ chối bắt buộc phải nhập lý do."); // APR-03
        }

        if (trimmedComment is { Length: > 1000 })
        {
            throw new ApprovalValidationException("Lý do / ý kiến không được dài quá 1000 ký tự.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Tuần tự hóa các thao tác quyết định đồng thời trên cùng một Lượt duyệt (PB-12, APR-02).
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM approval_instances WHERE id = {approvalInstanceId} FOR UPDATE",
                cancellationToken);
        }

        var instance = await db.Set<ApprovalInstance>()
            .Include(i => i.Steps)
            .ThenInclude(s => s.Approvers)
            .Include(i => i.WorkflowDefinition)
            .ThenInclude(d => d.Steps)
            .SingleOrDefaultAsync(i => i.Id == approvalInstanceId, cancellationToken)
            ?? throw new ApprovalNotFoundException("Không tìm thấy Lượt duyệt.");

        if (instance.Status != ApprovalInstanceStatus.Running)
        {
            throw new ApprovalConflictException("Lượt duyệt đã kết thúc.");
        }

        var currentStep = instance.Steps.SingleOrDefault(s => s.Status == ApprovalStepStatus.InProgress)
            ?? throw new ApprovalConflictException("Lượt duyệt không có Bước duyệt nào đang xử lý.");

        if (!currentStep.Approvers.Any(a => a.UserId == approverUserId))
        {
            // Người đã là Người duyệt của một bước đã xong thì báo đúng lý do (APR-02), còn lại là
            // không có quyền xử lý bước hiện tại (APR-01).
            if (instance.Steps.Any(s => s.Status == ApprovalStepStatus.Completed && s.Approvers.Any(a => a.UserId == approverUserId)))
            {
                throw new ApprovalConflictException("Bước duyệt này đã được xử lý.");
            }

            throw new ApprovalForbiddenException("Người dùng không phải Người duyệt của Bước duyệt hiện tại."); // APR-01
        }

        var now = DateTimeOffset.UtcNow;
        currentStep.Status = ApprovalStepStatus.Completed;
        currentStep.CompletedByUserId = approverUserId;
        currentStep.CompletedAtUtc = now;
        currentStep.Action = action;
        currentStep.Reason = trimmedComment;

        var handler = FindHandler(instance.DocumentType);

        var beforeStatus = instance.Status.ToString();
        var afterStatus = beforeStatus;

        switch (action)
        {
            case ApprovalAction.Approve:
                {
                    var nextStep = instance.Steps
                        .Where(s => s.Status == ApprovalStepStatus.Pending)
                        .OrderBy(s => s.OrderNo)
                        .FirstOrDefault();

                    if (nextStep is null)
                    {
                        instance.Status = ApprovalInstanceStatus.Approved;
                        instance.CompletedAtUtc = now;
                        afterStatus = "Approved";
                        await db.SaveChangesAsync(cancellationToken);
                        await handler.OnApprovedAsync(instance.DocumentId, cancellationToken);
                    }
                    else
                    {
                        var nextWorkflowStep = instance.WorkflowDefinition.Steps.Single(s => s.Id == nextStep.WorkflowStepId);
                        nextStep.Status = ApprovalStepStatus.InProgress;
                        afterStatus = "Running";
                        await SnapshotApproversAsync(nextStep, nextWorkflowStep, instance.SubmittedByUserId, cancellationToken);
                        await db.SaveChangesAsync(cancellationToken);
                    }

                    break;
                }

            case ApprovalAction.RequestRevision:
                instance.Status = ApprovalInstanceStatus.RevisionRequested;
                instance.CompletedAtUtc = now;
                afterStatus = "RevisionRequested";
                await db.SaveChangesAsync(cancellationToken);
                await handler.OnRevisionRequestedAsync(instance.DocumentId, cancellationToken);
                break;

            case ApprovalAction.Reject:
                instance.Status = ApprovalInstanceStatus.Rejected;
                instance.CompletedAtUtc = now;
                afterStatus = "Rejected";
                await db.SaveChangesAsync(cancellationToken);
                await handler.OnRejectedAsync(instance.DocumentId, cancellationToken);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Hành động phê duyệt không hợp lệ.");
        }

        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = approverUserId,
            Action = action switch
            {
                ApprovalAction.Approve => "Approve",
                ApprovalAction.RequestRevision => "RequestRevision",
                ApprovalAction.Reject => "Reject",
                _ => action.ToString()
            },
            EntityType = instance.DocumentType,
            EntityId = instance.DocumentId,
            StatusBefore = beforeStatus,
            StatusAfter = afterStatus,
            Note = trimmedComment,
            CreatedAt = now
        });

        // Thay đổi Hồ sơ do handler ghi qua AppDbContext dùng chung được lưu trong cùng transaction.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return instance;
    }

    private async Task SnapshotApproversAsync(
        ApprovalInstanceStep instanceStep,
        WorkflowStep workflowStep,
        Guid submittedByUserId,
        CancellationToken cancellationToken)
    {
        // Keep the role grants stable until the new step and its approvers are saved.
        await rolePermissions.LockForApprovalAsync(cancellationToken);
        var approvers = await ResolveApproversAsync(workflowStep, submittedByUserId, cancellationToken);
        if (!approvers.Any(user => !UserStatuses.IsLocked(user.Status)
            && ApprovalPermissionImpact.CanDecide(user.Permissions ?? [])))
        {
            throw new ApprovalValidationException(
                $"Bước duyệt '{workflowStep.Name}' không còn Người duyệt hợp lệ.");
        }

        foreach (var candidate in approvers)
        {
            var approver = new ApprovalStepApprover
            {
                Id = Guid.NewGuid(),
                ApprovalInstanceStepId = instanceStep.Id,
                UserId = candidate.Id,
            };
            instanceStep.Approvers.Add(approver);

            // Id được sinh thủ công nên phải đánh dấu Added, tránh EF coi là bản ghi đã tồn tại.
            db.Set<ApprovalStepApprover>().Add(approver);
        }
    }

    private async Task<List<ApproverCandidate>> ResolveApproversAsync(WorkflowStep workflowStep, Guid submittedByUserId, CancellationToken cancellationToken)
    {
        // Đọc Người dùng / Vai trò của module Identity là đọc dữ liệu, không ghi trực tiếp bảng của module
        // khác (hiến chương, nguyên tắc IV).
        IQueryable<User> query;
        if (workflowStep.ApproverUserId is { } approverUserId)
        {
            query = db.Set<User>().Where(u => u.Id == approverUserId);
        }
        else if (!string.IsNullOrWhiteSpace(workflowStep.ApproverRoleCode))
        {
            query = db.Set<User>().Where(u => u.Role.Code == workflowStep.ApproverRoleCode);
        }
        else
        {
            throw new ApprovalValidationException($"Bước duyệt '{workflowStep.Name}' chưa chỉ định Người duyệt.");
        }

        return await query.AsNoTracking()
            .Where(user => user.Id != submittedByUserId)
            .Select(user => new ApproverCandidate(user.Id, user.Status, user.Role.Permissions))
            .ToListAsync(cancellationToken);
    }

    private sealed record ApproverCandidate(Guid Id, string? Status, string[]? Permissions);

    private Task<ApprovalInstance?> FindRunningInstanceTrackedAsync(string documentType, Guid documentId, CancellationToken cancellationToken) =>
        db.Set<ApprovalInstance>()
            .Include(i => i.Steps)
            .ThenInclude(s => s.Approvers)
            .SingleOrDefaultAsync(
                i => i.DocumentType == documentType
                    && i.DocumentId == documentId
                    && i.Status == ApprovalInstanceStatus.Running,
                cancellationToken);

    private Task<bool> HasRejectedInstanceAsync(string documentType, Guid documentId, CancellationToken cancellationToken) =>
        db.Set<ApprovalInstance>().AnyAsync(
            i => i.DocumentType == documentType
                && i.DocumentId == documentId
                && i.Status == ApprovalInstanceStatus.Rejected,
            cancellationToken);

    private IDocumentApprovalHandler FindHandler(string documentType) =>
        handlers.SingleOrDefault(h => h.DocumentType == documentType)
        ?? throw new ApprovalValidationException($"Chưa có xử lý phê duyệt cho Loại hồ sơ '{documentType}'.");

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
