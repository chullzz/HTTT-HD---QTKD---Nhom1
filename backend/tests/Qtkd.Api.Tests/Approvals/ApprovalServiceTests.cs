using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Approvals;

/// <summary>
/// Test tích hợp cho engine phê duyệt trên PostgreSQL thật (constitution, nguyên tắc VII).
/// Mỗi test dùng một document id riêng nên các test không giẫm lên nhau.
/// </summary>
[Collection(ApiCollection.Name)]
public class ApprovalServiceTests
{
    private readonly ApiFactory _api;

    public ApprovalServiceTests(ApiFactory api)
    {
        _api = api;
        _api.ContractHandler.Reset();
        _api.NoApproverHandler.Reset();
    }

    [Fact]
    public async Task Seed_contract_workflow_is_data_with_two_steps_in_order()
    {
        var workflow = await WithServicesAsync((_, db) => db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .Include(d => d.Steps)
            .SingleAsync(d => d.DocumentType == ApprovalSeed.ContractDocumentType));

        Assert.True(workflow.IsActive);
        Assert.Equal(ApprovalSeed.ContractDefinitionName, workflow.Name);

        var steps = workflow.Steps.OrderBy(s => s.OrderNo).ToList();
        Assert.Equal(new[] { "Pháp chế", "Ban Giám đốc" }, steps.Select(s => s.Name));
        Assert.Equal(
            new[] { IdentitySeed.Roles.NhanVienPhapChe.Code, IdentitySeed.Roles.GiamDoc.Code },
            steps.Select(s => s.ApproverRoleCode));
    }

    [Fact]
    public async Task Submit_creates_one_running_instance_with_the_first_step_approvers()
    {
        var documentId = Guid.NewGuid();

        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        Assert.Equal(ApprovalSeed.ContractDocumentType, instance.DocumentType);
        Assert.Equal(documentId, instance.DocumentId);

        var currentStep = instance.Steps.Single(s => s.Status == ApprovalStepStatus.InProgress);
        Assert.Equal(1, currentStep.OrderNo);
        Assert.Equal(
            new[] { IdentitySeed.Users.QuocMinh.Id, IdentitySeed.Users.ThiTrang.Id }.Order(),
            currentStep.Approvers.Select(a => a.UserId).Order());
        Assert.Contains($"submitted:{documentId}", _api.ContractHandler.Calls);
    }

    [Fact]
    public async Task Submit_never_puts_the_submitter_in_the_approver_list()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.QuocMinh.Id);

        var currentStep = instance.Steps.Single(s => s.Status == ApprovalStepStatus.InProgress);
        Assert.Equal(new[] { IdentitySeed.Users.ThiTrang.Id }, currentStep.Approvers.Select(a => a.UserId));
    }

    [Fact]
    public async Task Submit_twice_returns_the_same_running_instance_and_saves_only_one()
    {
        var documentId = Guid.NewGuid();

        var first = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);
        var second = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        Assert.Equal(first.Id, second.Id);
        var savedCount = await WithServicesAsync((_, db) => db.Set<ApprovalInstance>()
            .CountAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == documentId));
        Assert.Equal(1, savedCount);
    }

    [Fact]
    public async Task Submit_by_another_user_while_an_instance_is_running_is_forbidden()
    {
        var documentId = Guid.NewGuid();
        await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        var exception = await Assert.ThrowsAsync<ApprovalForbiddenException>(() =>
            SubmitAsync(documentId, IdentitySeed.Users.VanBinh.Id));

        Assert.Contains("người khác", exception.Message);
    }

    [Fact]
    public async Task Database_rejects_a_second_running_instance_for_the_same_document()
    {
        var documentId = Guid.NewGuid();
        await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => WithServicesAsync(async (_, db) =>
        {
            db.Set<ApprovalInstance>().Add(new ApprovalInstance
            {
                Id = Guid.NewGuid(),
                DocumentType = ApprovalSeed.ContractDocumentType,
                DocumentId = documentId,
                WorkflowDefinitionId = ApprovalSeed.ContractDefinitionId,
                Status = ApprovalInstanceStatus.Running,
                SubmittedByUserId = IdentitySeed.Users.MinhAnh.Id,
                SubmittedAtUtc = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
            return true;
        }));

        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
    }

    [Fact]
    public async Task Submit_without_a_handler_for_the_document_type_is_rejected()
    {
        var exception = await Assert.ThrowsAsync<ApprovalValidationException>(() =>
            SubmitAsync("UnknownDocumentType", Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id));

        Assert.Contains("Chưa có xử lý phê duyệt", exception.Message);
    }

    [Fact]
    public async Task Submit_when_the_document_is_not_ready_is_rejected()
    {
        _api.ContractHandler.CanSubmit = false;

        var exception = await Assert.ThrowsAsync<ApprovalValidationException>(() =>
            SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id));

        Assert.Contains("chưa đủ điều kiện", exception.Message);
    }

    [Fact]
    public async Task Submit_when_the_handler_fails_rolls_back_the_new_instance()
    {
        var documentId = Guid.NewGuid();
        _api.ContractHandler.ThrowOnSubmitted = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id));

        var savedCount = await WithServicesAsync((_, db) => db.Set<ApprovalInstance>()
            .CountAsync(i => i.DocumentType == ApprovalSeed.ContractDocumentType && i.DocumentId == documentId));
        Assert.Equal(0, savedCount);
    }

    [Fact]
    public async Task Submit_with_no_approver_left_after_removing_the_submitter_is_rejected()
    {
        await CreateWorkflowWithoutApproversAsync();

        var exception = await Assert.ThrowsAsync<ApprovalValidationException>(() =>
            SubmitAsync("ContractWithoutApprovers", Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id));

        Assert.Contains("không còn Người duyệt hợp lệ", exception.Message);
    }

    [Fact]
    public async Task Approve_moves_to_the_next_step_and_snapshots_its_approvers()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);

        var updated = await ApproveAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id);

        var firstStep = updated.Steps.Single(s => s.OrderNo == 1);
        Assert.Equal(ApprovalStepStatus.Completed, firstStep.Status);
        Assert.Equal(ApprovalAction.Approve, firstStep.Action);
        Assert.Equal(IdentitySeed.Users.QuocMinh.Id, firstStep.CompletedByUserId);

        var secondStep = updated.Steps.Single(s => s.OrderNo == 2);
        Assert.Equal(ApprovalStepStatus.InProgress, secondStep.Status);
        Assert.Equal(new[] { IdentitySeed.Users.DucHung.Id }, secondStep.Approvers.Select(a => a.UserId));
    }

    [Fact]
    public async Task Approve_at_the_last_step_marks_the_instance_approved_and_calls_the_handler()
    {
        var documentId = Guid.NewGuid();
        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);
        await ApproveAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id);

        var approved = await ApproveAsync(instance.Id, IdentitySeed.Users.DucHung.Id);

        Assert.Equal(ApprovalInstanceStatus.Approved, approved.Status);
        Assert.NotNull(approved.CompletedAtUtc);
        Assert.Contains($"approved:{documentId}", _api.ContractHandler.Calls);
    }

    [Fact]
    public async Task Approver_list_is_fixed_when_the_instance_enters_the_step()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);
        var newcomerId = Guid.NewGuid();

        try
        {
            // Người mới giữ vai trò Pháp chế sau khi Lượt duyệt đã vào bước 1 không được thêm vào danh sách
            // Người duyệt đã chốt (ADR 0006).
            await AddPhapCheUserAsync(newcomerId);

            var reloaded = await LoadInstanceAsync(instance.Id);
            var currentStep = reloaded.Steps.Single(s => s.Status == ApprovalStepStatus.InProgress);
            Assert.DoesNotContain(newcomerId, currentStep.Approvers.Select(a => a.UserId));

            var exception = await Assert.ThrowsAsync<ApprovalForbiddenException>(() =>
                ApproveAsync(instance.Id, newcomerId));
            Assert.Contains("không phải Người duyệt", exception.Message);
        }
        finally
        {
            await DeleteUserAsync(newcomerId);
        }
    }

    [Fact]
    public async Task Second_approver_after_the_step_is_done_gets_step_already_processed()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);
        await ApproveAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id);

        var exception = await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            ApproveAsync(instance.Id, IdentitySeed.Users.ThiTrang.Id));

        Assert.Contains("đã được xử lý", exception.Message);
    }

    [Fact]
    public async Task A_user_who_is_not_an_approver_of_the_current_step_cannot_act()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);

        var exception = await Assert.ThrowsAsync<ApprovalForbiddenException>(() =>
            ApproveAsync(instance.Id, IdentitySeed.Users.DucHung.Id));

        Assert.Contains("không phải Người duyệt", exception.Message);
    }

    [Fact]
    public async Task Request_revision_requires_a_reason()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);

        var exception = await Assert.ThrowsAsync<ApprovalValidationException>(() =>
            RequestRevisionAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id, "   "));

        Assert.Contains("bắt buộc", exception.Message);
    }

    [Fact]
    public async Task Request_revision_returns_the_document_to_the_owner_and_calls_the_handler()
    {
        var documentId = Guid.NewGuid();
        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        var revised = await RequestRevisionAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id, "Thiếu điều khoản phạt.");

        Assert.Equal(ApprovalInstanceStatus.RevisionRequested, revised.Status);
        Assert.Equal(IdentitySeed.Users.MinhAnh.Id, revised.SubmittedByUserId);
        Assert.Contains($"revision:{documentId}", _api.ContractHandler.Calls);
        Assert.Equal("Thiếu điều khoản phạt.", revised.Steps.Single(s => s.OrderNo == 1).Reason);
    }

    [Fact]
    public async Task Reject_requires_a_reason_and_ends_the_instance()
    {
        var documentId = Guid.NewGuid();
        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        await Assert.ThrowsAsync<ApprovalValidationException>(() =>
            RejectAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id, string.Empty));

        var rejected = await RejectAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id, "Không đạt yêu cầu.");

        Assert.Equal(ApprovalInstanceStatus.Rejected, rejected.Status);
        Assert.Contains($"rejected:{documentId}", _api.ContractHandler.Calls);
    }

    [Fact]
    public async Task A_rejected_document_cannot_be_submitted_again()
    {
        var documentId = Guid.NewGuid();
        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);
        await RejectAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id, "Không đạt yêu cầu.");

        var exception = await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id));

        Assert.Contains("đã bị Từ chối", exception.Message);
    }

    [Fact]
    public async Task Resubmit_after_request_revision_starts_a_new_instance_from_the_first_step()
    {
        var documentId = Guid.NewGuid();
        var first = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);
        await RequestRevisionAsync(first.Id, IdentitySeed.Users.QuocMinh.Id, "Sửa lại giá trị hợp đồng.");

        var second = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);

        Assert.NotEqual(first.Id, second.Id);
        var currentStep = second.Steps.Single(s => s.Status == ApprovalStepStatus.InProgress);
        Assert.Equal(1, currentStep.OrderNo);
    }

    [Fact]
    public async Task Approving_an_instance_that_already_finished_is_rejected()
    {
        var instance = await SubmitAsync(Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);
        await ApproveAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id);
        await ApproveAsync(instance.Id, IdentitySeed.Users.DucHung.Id);

        var exception = await Assert.ThrowsAsync<ApprovalConflictException>(() =>
            ApproveAsync(instance.Id, IdentitySeed.Users.DucHung.Id));

        Assert.Contains("đã kết thúc", exception.Message);
    }

    [Fact]
    public async Task Handler_failure_rolls_back_the_approval_and_the_instance_state()
    {
        var documentId = Guid.NewGuid();
        var instance = await SubmitAsync(documentId, IdentitySeed.Users.MinhAnh.Id);
        await ApproveAsync(instance.Id, IdentitySeed.Users.QuocMinh.Id);
        _api.ContractHandler.ThrowOnApproved = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ApproveAsync(instance.Id, IdentitySeed.Users.DucHung.Id));

        var reloaded = await LoadInstanceAsync(instance.Id);
        Assert.Equal(ApprovalInstanceStatus.Running, reloaded.Status);
        Assert.Null(reloaded.CompletedAtUtc);

        var secondStep = reloaded.Steps.Single(s => s.OrderNo == 2);
        Assert.Equal(ApprovalStepStatus.InProgress, secondStep.Status);
        Assert.Null(secondStep.Action);
        Assert.Null(secondStep.CompletedAtUtc);
    }

    private async Task<T> WithServicesAsync<T>(Func<IApprovalService, AppDbContext, Task<T>> action)
    {
        using var scope = _api.Services.CreateScope();
        var approvals = scope.ServiceProvider.GetRequiredService<IApprovalService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await action(approvals, db);
    }

    private Task<ApprovalInstance> SubmitAsync(Guid documentId, Guid submittedByUserId) =>
        SubmitAsync(ApprovalSeed.ContractDocumentType, documentId, submittedByUserId);

    private Task<ApprovalInstance> SubmitAsync(string documentType, Guid documentId, Guid submittedByUserId) =>
        WithServicesAsync((approvals, _) =>
            approvals.SubmitAsync(documentType, documentId, submittedByUserId, CancellationToken.None));

    private Task<ApprovalInstance> ApproveAsync(Guid approvalInstanceId, Guid approverUserId) =>
        WithServicesAsync((approvals, _) =>
            approvals.ApproveAsync(approvalInstanceId, approverUserId, note: null, CancellationToken.None));

    private Task<ApprovalInstance> RequestRevisionAsync(Guid approvalInstanceId, Guid approverUserId, string reason) =>
        WithServicesAsync((approvals, _) =>
            approvals.RequestRevisionAsync(approvalInstanceId, approverUserId, reason, CancellationToken.None));

    private Task<ApprovalInstance> RejectAsync(Guid approvalInstanceId, Guid approverUserId, string reason) =>
        WithServicesAsync((approvals, _) =>
            approvals.RejectAsync(approvalInstanceId, approverUserId, reason, CancellationToken.None));

    private Task<ApprovalInstance> LoadInstanceAsync(Guid approvalInstanceId) =>
        WithServicesAsync((_, db) => db.Set<ApprovalInstance>()
            .AsNoTracking()
            .Include(i => i.Steps)
            .ThenInclude(s => s.Approvers)
            .SingleAsync(i => i.Id == approvalInstanceId));

    private Task CreateWorkflowWithoutApproversAsync() =>
        WithServicesAsync(async (_, db) =>
        {
            var definition = new WorkflowDefinition
            {
                Id = Guid.NewGuid(),
                Name = "Quy trình không còn Người duyệt (test)",
                DocumentType = "ContractWithoutApprovers",
                IsActive = true,
            };
            definition.Steps.Add(new WorkflowStep
            {
                Id = Guid.NewGuid(),
                WorkflowDefinitionId = definition.Id,
                OrderNo = 1,
                Name = "Chỉ Minh Anh",
                ApproverUserId = IdentitySeed.Users.MinhAnh.Id,
            });

            db.Set<WorkflowDefinition>().Add(definition);
            await db.SaveChangesAsync();
            return true;
        });

    private Task AddPhapCheUserAsync(Guid userId) =>
        WithServicesAsync(async (_, db) =>
        {
            db.Set<User>().Add(new User
            {
                Id = userId,
                FullName = "Người duyệt mới",
                Email = $"approver-{userId:N}@abc.local",
                DepartmentId = IdentitySeed.Departments.PhapChe.Id,
                RoleId = IdentitySeed.Roles.NhanVienPhapChe.Id,
            });
            await db.SaveChangesAsync();
            return true;
        });

    private Task DeleteUserAsync(Guid userId) =>
        WithServicesAsync(async (_, db) =>
        {
            await db.Set<User>().Where(u => u.Id == userId).ExecuteDeleteAsync();
            return true;
        });
}
