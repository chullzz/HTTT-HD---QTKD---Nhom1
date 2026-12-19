using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Approvals;

/// <summary>
/// UC-14, PB-16: thêm, sửa, xóa và sắp xếp Bước duyệt của một phiên bản Quy trình phê duyệt đang Nháp.
/// Mỗi bước chỉ định một Vai trò hoặc một Người dùng (ADR 0006); quy tắc phải ra được ít nhất một Người dùng
/// không bị khóa và có quyền duyệt, đúng điều kiện engine dùng khi chốt Người duyệt.
/// Chỉ bản Nháp được sửa nên Lượt duyệt đang chạy không đổi (UC-13 A3.1).
/// Hành vi khi bị Từ chối thuộc Loại hồ sơ, không cấu hình ở bước (ADR 0016).
/// Nhật ký trước/sau do <c>AuditLogInterceptor</c> ghi trong cùng SaveChanges.
/// </summary>
[ApiController]
[Route("api/v1/workflows")]
[RequirePermission(Permissions.SystemManage)]
public class WorkflowStepsController(AppDbContext db, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>Vai trò và Người dùng để chọn khi khai báo bước; <c>CanApprove</c> cho biết ai được chốt làm Người duyệt.</summary>
    [HttpGet("approver-options")]
    public async Task<ApproverOptions> ApproverOptions(CancellationToken ct)
    {
        var roles = await db.Set<Role>().AsNoTracking().OrderBy(r => r.Name)
            .Select(r => new { r.Code, r.Name, r.Permissions }).ToListAsync(ct);
        var users = await db.Set<User>().AsNoTracking().OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Status, RoleCode = u.Role.Code, RoleName = u.Role.Name, u.Role.Permissions })
            .ToListAsync(ct);

        var userOptions = users
            .Select(u => new ApproverUserOption(u.Id, u.FullName, u.RoleName, CanApprove(u.Status, u.Permissions)))
            .ToList();
        var roleOptions = roles
            .Select(r => new ApproverRoleOption(r.Code, r.Name,
                users.Count(u => u.RoleCode == r.Code && CanApprove(u.Status, u.Permissions))))
            .ToList();
        return new ApproverOptions(roleOptions, userOptions);
    }

    [HttpPost("{workflowId:guid}/steps")]
    public async Task<IActionResult> Add(Guid workflowId, WorkflowStepInput input, CancellationToken ct)
    {
        var (workflow, failure) = await LoadDraftAsync(workflowId, input.Version, ct);
        if (failure is not null) return failure;

        var errors = await StepErrorsAsync(input, ct);
        if (errors.Count > 0) return Invalid(errors);

        db.Add(new WorkflowStep
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = workflow!.Id,
            OrderNo = workflow.Steps.Count + 1,
            Name = input.Name!.Trim(),
            ApproverRoleCode = Clean(input.ApproverRoleCode),
            ApproverUserId = input.ApproverUserId,
        });
        return await SaveAsync(workflow, newOrder: null, ct);
    }

    [HttpPut("{workflowId:guid}/steps/{stepId:guid}")]
    public async Task<IActionResult> Update(Guid workflowId, Guid stepId, WorkflowStepInput input, CancellationToken ct)
    {
        var (workflow, failure) = await LoadDraftAsync(workflowId, input.Version, ct);
        if (failure is not null) return failure;
        var step = workflow!.Steps.SingleOrDefault(s => s.Id == stepId);
        if (step is null) return NotFound(new { title = "Không tìm thấy Bước duyệt trong phiên bản này." });

        var errors = await StepErrorsAsync(input, ct);
        if (errors.Count > 0) return Invalid(errors);

        step.Name = input.Name!.Trim();
        step.ApproverRoleCode = Clean(input.ApproverRoleCode);
        step.ApproverUserId = input.ApproverUserId;
        return await SaveAsync(workflow, newOrder: null, ct);
    }

    [HttpDelete("{workflowId:guid}/steps/{stepId:guid}")]
    public async Task<IActionResult> Delete(Guid workflowId, Guid stepId, [FromQuery] int? version, CancellationToken ct)
    {
        var (workflow, failure) = await LoadDraftAsync(workflowId, version, ct);
        if (failure is not null) return failure;
        var step = workflow!.Steps.SingleOrDefault(s => s.Id == stepId);
        if (step is null) return NotFound(new { title = "Không tìm thấy Bước duyệt trong phiên bản này." });

        // Các bước sau bước bị xóa đánh lại thứ tự liên tục từ 1 (UC-14 A1.1); xóa bước cuối thì thứ tự không đổi.
        var remaining = step.OrderNo < workflow.Steps.Max(s => s.OrderNo)
            ? workflow.Steps.Where(s => s.Id != stepId).OrderBy(s => s.OrderNo).ToList()
            : null;
        db.Remove(step);
        return await SaveAsync(workflow, remaining, ct);
    }

    [HttpPut("{workflowId:guid}/steps/order")]
    public async Task<IActionResult> Reorder(Guid workflowId, WorkflowStepOrderInput input, CancellationToken ct)
    {
        var (workflow, failure) = await LoadDraftAsync(workflowId, input.Version, ct);
        if (failure is not null) return failure;

        var ids = input.StepIds ?? [];
        var current = workflow!.Steps.Select(s => s.Id).ToHashSet();
        if (ids.Count != current.Count || ids.Distinct().Count() != ids.Count || !ids.All(current.Contains))
            return Invalid(new() { ["stepIds"] = ["Danh sách phải gồm đúng các Bước duyệt hiện có, mỗi bước một lần."] });

        var byId = workflow.Steps.ToDictionary(s => s.Id);
        return await SaveAsync(workflow, ids.Select(id => byId[id]).ToList(), ct);
    }

    private async Task<(WorkflowDefinition? Workflow, IActionResult? Failure)> LoadDraftAsync(Guid workflowId, int? version, CancellationToken ct)
    {
        var workflow = await db.Set<WorkflowDefinition>().Include(w => w.Steps).SingleOrDefaultAsync(w => w.Id == workflowId, ct);
        if (workflow is null) return (null, NotFound());
        // Bản đang kích hoạt hoặc đã ngừng có thể đang được Lượt duyệt tham chiếu: chỉ sửa bản Nháp.
        if (workflow.Status != WorkflowDefinitionStatus.Draft)
            return (null, Conflict(new { title = "Chỉ sửa được Bước duyệt của phiên bản Nháp. Hãy tạo phiên bản mới.", code = "workflow.not_draft" }));
        if (version != workflow.Version) return (null, StaleConflict());
        return (workflow, null);
    }

    /// <summary>
    /// Lưu thay đổi bước và tăng <c>Version</c> của phiên bản để chặn sửa đè. <paramref name="newOrder"/> khác null thì
    /// đánh lại <c>OrderNo</c> 1..n theo đúng thứ tự đó (xóa bước, sắp xếp lại).
    /// </summary>
    private async Task<IActionResult> SaveAsync(WorkflowDefinition workflow, List<WorkflowStep>? newOrder, CancellationToken ct)
    {
        workflow.Version++;
        if (newOrder is not null)
        {
            // Nhật ký thủ công trên phiên bản thay cho nhật ký tự động: ghi thứ tự bước trước/sau.
            db.Add(new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                UserId = currentUser.Id,
                Action = "ReorderWorkflowSteps",
                EntityType = nameof(WorkflowDefinition),
                EntityId = workflow.Id,
                ChangesJson = JsonSerializer.Serialize(new
                {
                    Before = workflow.Steps.OrderBy(s => s.OrderNo).Select(s => s.Name),
                    After = newOrder.Select(s => s.Name),
                }),
            });
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Lưu trước để kiểm tra Version: phiên bản cũ thì dừng, chưa đổi thứ tự bước nào.
            await db.SaveChangesAsync(ct);
            if (newOrder is not null)
            {
                // Chỉ mục duy nhất (phiên bản, OrderNo) không hoãn được tới cuối lệnh: đổi sang số âm tạm rồi mới gán số mới.
                await db.Set<WorkflowStep>().Where(s => s.WorkflowDefinitionId == workflow.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.OrderNo, x => -x.OrderNo), ct);
                for (var i = 0; i < newOrder.Count; i++)
                {
                    var id = newOrder[i].Id;
                    var orderNo = i + 1;
                    await db.Set<WorkflowStep>().Where(s => s.Id == id)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.OrderNo, orderNo), ct);
                }
            }
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleConflict();
        }
        return Ok(await DetailsAsync(workflow.Id, ct));
    }

    private async Task<Dictionary<string, string[]>> StepErrorsAsync(WorkflowStepInput input, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if ((input.Name?.Trim().Length ?? 0) is 0 or > 200) errors["name"] = ["Tên bước bắt buộc, tối đa 200 ký tự."];

        var roleCode = Clean(input.ApproverRoleCode);
        if ((roleCode is null) == (input.ApproverUserId is null))
        {
            errors["approver"] = ["Chọn đúng một trong Vai trò hoặc Người dùng xử lý bước."];
            return errors;
        }

        // Cùng điều kiện với engine khi chốt Người duyệt: không bị khóa và có quyền duyệt (ADR 0006, UC-14 A6).
        if (roleCode is not null)
        {
            var role = await db.Set<Role>().AsNoTracking().Where(r => r.Code == roleCode)
                .Select(r => new { r.Permissions }).SingleOrDefaultAsync(ct);
            if (role is null) errors["approver"] = ["Vai trò không tồn tại."];
            else
            {
                var statuses = await db.Set<User>().AsNoTracking().Where(u => u.Role.Code == roleCode).Select(u => u.Status).ToListAsync(ct);
                if (!statuses.Any(status => CanApprove(status, role.Permissions)))
                    errors["approver"] = ["Vai trò chưa có Người dùng nào đang hoạt động và có quyền duyệt."];
            }
        }
        else
        {
            var user = await db.Set<User>().AsNoTracking().Where(u => u.Id == input.ApproverUserId)
                .Select(u => new { u.Status, u.Role.Permissions }).SingleOrDefaultAsync(ct);
            if (user is null) errors["approver"] = ["Người dùng không tồn tại."];
            else if (UserStatuses.IsLocked(user.Status)) errors["approver"] = ["Người dùng đã bị khóa."];
            else if (!ApprovalPermissionImpact.CanDecide(user.Permissions ?? [])) errors["approver"] = ["Người dùng không có quyền duyệt."];
        }
        return errors;
    }

    private static bool CanApprove(string? status, string[]? permissions) =>
        !UserStatuses.IsLocked(status) && ApprovalPermissionImpact.CanDecide(permissions ?? []);

    private Task<WorkflowDetails> DetailsAsync(Guid id, CancellationToken ct) =>
        db.Set<WorkflowDefinition>().AsNoTracking().Where(w => w.Id == id).Select(w => new WorkflowDetails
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
        }).SingleAsync(ct);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private BadRequestObjectResult Invalid(Dictionary<string, string[]> errors) =>
        BadRequest(new { title = "Thông tin Bước duyệt không hợp lệ.", errors });

    private ConflictObjectResult StaleConflict() =>
        Conflict(new { title = "Quy trình vừa được người khác cập nhật. Hãy tải lại.", code = "workflow.stale" });
}

/// <summary>Đúng một trong <c>ApproverRoleCode</c> và <c>ApproverUserId</c>; <c>Version</c> là phiên bản Quy trình đang sửa.</summary>
public sealed record WorkflowStepInput(string? Name, string? ApproverRoleCode, Guid? ApproverUserId, int? Version);

public sealed record WorkflowStepOrderInput(List<Guid>? StepIds, int? Version);

public sealed record ApproverOptions(List<ApproverRoleOption> Roles, List<ApproverUserOption> Users);

/// <summary><c>ApproverCount</c>: số Người dùng giữ Vai trò, không bị khóa và có quyền duyệt.</summary>
public sealed record ApproverRoleOption(string Code, string Name, int ApproverCount);

public sealed record ApproverUserOption(Guid Id, string FullName, string RoleName, bool CanApprove);
