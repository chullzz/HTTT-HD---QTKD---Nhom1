using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Approvals;

// TASK-57 (PB-22, UC-20): kích hoạt phiên bản quy trình mới; hồ sơ đang duyệt giữ nguyên phiên bản cũ; ghi nhật ký.
[Collection(ApiCollection.Name)]
public class WorkflowActivationTests(ApiFactory api)
{
    private const string BaseUrl = "/api/v1/workflows";

    private HttpClient Admin() => api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

    [Fact]
    public async Task Activate_new_version_deactivates_previous_active_and_keeps_only_one_active_per_document_type()
    {
        var documentType = $"Versioned_{Guid.NewGuid():N}"[..24];
        var v1Id = Guid.NewGuid();
        var v2Id = Guid.NewGuid();

        try
        {
            await SeedWorkflowsAsync(
                CreateTwoStepWorkflow(v1Id, documentType, versionNumber: 1, WorkflowDefinitionStatus.Active),
                CreateOneStepDirectorWorkflow(v2Id, documentType, versionNumber: 2, WorkflowDefinitionStatus.Draft));

            using var client = Admin();
            var list = (await client.GetFromJsonAsync<List<WorkflowVersionSummary>>($"{BaseUrl}?documentType={documentType}"))!;
            Assert.Equal([2, 1], list.Select(w => w.VersionNumber));

            var preview = (await client.GetFromJsonAsync<WorkflowActivationPreview>($"{BaseUrl}/{v2Id}/activation-preview"))!;
            Assert.Equal(v2Id, preview.TargetWorkflow.Id);
            Assert.NotNull(preview.CurrentActiveWorkflow);
            Assert.Equal(v1Id, preview.CurrentActiveWorkflow.Id);
            Assert.Equal(0, preview.RunningInstanceCount);

            using var response = await client.PostAsJsonAsync($"{BaseUrl}/{v2Id}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var result = (await response.Content.ReadFromJsonAsync<WorkflowActivationResult>())!;
            Assert.Equal(WorkflowDefinitionStatus.Active, result.ActivatedWorkflow.Status);
            Assert.Equal(2, result.ActivatedWorkflow.VersionNumber);
            Assert.Equal(1, result.PreviousActiveVersionNumber);

            await WithDbAsync(async db =>
            {
                var versions = await db.Set<WorkflowDefinition>()
                    .AsNoTracking()
                    .Where(w => w.DocumentType == documentType)
                    .OrderBy(w => w.VersionNumber)
                    .ToListAsync();

                Assert.Equal(2, versions.Count);
                Assert.Equal(WorkflowDefinitionStatus.Inactive, versions[0].Status);
                Assert.Equal(WorkflowDefinitionStatus.Active, versions[1].Status);
                Assert.Single(versions, v => v.Status == WorkflowDefinitionStatus.Active);
                return true;
            });
        }
        finally
        {
            await CleanupAsync(documentType, [v1Id, v2Id]);
        }
    }

    [Fact]
    public async Task Activate_first_draft_version_succeeds_without_previous_active_version()
    {
        var documentType = $"FirstWf_{Guid.NewGuid():N}"[..24];
        var v1Id = Guid.NewGuid();

        try
        {
            await SeedWorkflowsAsync(
                CreateOneStepDirectorWorkflow(v1Id, documentType, versionNumber: 1, WorkflowDefinitionStatus.Draft));

            using var client = Admin();
            var preview = (await client.GetFromJsonAsync<WorkflowActivationPreview>($"{BaseUrl}/{v1Id}/activation-preview"))!;
            Assert.Null(preview.CurrentActiveWorkflow);
            Assert.Equal(0, preview.RunningInstanceCount);

            using var response = await client.PostAsJsonAsync($"{BaseUrl}/{v1Id}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var result = (await response.Content.ReadFromJsonAsync<WorkflowActivationResult>())!;
            Assert.Equal(WorkflowDefinitionStatus.Active, result.ActivatedWorkflow.Status);
            Assert.Null(result.PreviousActiveVersionNumber);
        }
        finally
        {
            await CleanupAsync(documentType, [v1Id]);
        }
    }

    [Fact]
    public async Task Documents_submitted_after_activation_use_new_version_while_running_instances_stay_on_old_version()
    {
        // Dùng "VersionedContract" vì ApprovalService.SubmitAsync yêu cầu documentType có FakeApprovalHandler trong ApiFactory.
        const string documentType = "VersionedContract";
        var v1Id = Guid.NewGuid();
        var v2Id = Guid.NewGuid();
        var docOnV1 = Guid.NewGuid();
        var docOnV2 = Guid.NewGuid();

        try
        {
            await SeedWorkflowsAsync(
                CreateTwoStepWorkflow(v1Id, documentType, versionNumber: 1, WorkflowDefinitionStatus.Active),
                CreateOneStepDirectorWorkflow(v2Id, documentType, versionNumber: 2, WorkflowDefinitionStatus.Draft));

            var runningOnV1 = await WithApprovalsAsync(approvals =>
                approvals.SubmitAsync(documentType, docOnV1, IdentitySeed.Users.MinhAnh.Id));
            Assert.Equal(v1Id, runningOnV1.WorkflowDefinitionId);
            Assert.Equal(1, runningOnV1.WorkflowVersionNumber);

            using var client = Admin();
            var preview = (await client.GetFromJsonAsync<WorkflowActivationPreview>($"{BaseUrl}/{v2Id}/activation-preview"))!;
            Assert.Equal(1, preview.RunningInstanceCount);

            using var activateResponse = await client.PostAsJsonAsync($"{BaseUrl}/{v2Id}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.OK, activateResponse.StatusCode);

            var runningOnV2 = await WithApprovalsAsync(approvals =>
                approvals.SubmitAsync(documentType, docOnV2, IdentitySeed.Users.MinhAnh.Id));
            Assert.Equal(v2Id, runningOnV2.WorkflowDefinitionId);
            Assert.Equal(2, runningOnV2.WorkflowVersionNumber);
            Assert.Single(runningOnV2.Steps);

            // Hồ sơ đã gửi ở v1 vẫn chạy đủ 2 bước của v1 (Pháp chế → Ban Giám đốc).
            var afterStep1 = await WithApprovalsAsync(approvals =>
                approvals.ApproveAsync(runningOnV1.Id, IdentitySeed.Users.QuocMinh.Id));
            Assert.Equal(ApprovalInstanceStatus.Running, afterStep1.Status);
            Assert.Equal(ApprovalStepStatus.InProgress, afterStep1.Steps.Single(s => s.OrderNo == 2).Status);

            var completedV1 = await WithApprovalsAsync(approvals =>
                approvals.ApproveAsync(runningOnV1.Id, IdentitySeed.Users.DucHung.Id));
            Assert.Equal(ApprovalInstanceStatus.Approved, completedV1.Status);
            Assert.Equal(v1Id, completedV1.WorkflowDefinitionId);
            Assert.Equal(1, completedV1.WorkflowVersionNumber);
        }
        finally
        {
            await CleanupAsync(documentType, [v1Id, v2Id]);
        }
    }

    [Fact]
    public async Task Activating_workflow_writes_audit_log_with_before_and_after_versions()
    {
        var documentType = $"AuditWf_{Guid.NewGuid():N}"[..24];
        var v1Id = Guid.NewGuid();
        var v2Id = Guid.NewGuid();

        try
        {
            await SeedWorkflowsAsync(
                CreateTwoStepWorkflow(v1Id, documentType, versionNumber: 1, WorkflowDefinitionStatus.Active),
                CreateOneStepDirectorWorkflow(v2Id, documentType, versionNumber: 2, WorkflowDefinitionStatus.Draft));

            using var client = Admin();
            using var response = await client.PostAsJsonAsync($"{BaseUrl}/{v2Id}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            await WithDbAsync(async db =>
            {
                var log = await db.Set<SystemAuditLog>()
                    .AsNoTracking()
                    .SingleOrDefaultAsync(l => l.EntityId == v2Id && l.Action == "ActivateWorkflowVersion");

                Assert.NotNull(log);
                Assert.Equal(IdentitySeed.Users.QuanTriVien.Id, log.UserId);
                Assert.Equal("WorkflowDefinition", log.EntityType);
                Assert.Equal($"{documentType}:v2", log.EntityCode);
                Assert.Equal("Draft", log.StatusBefore);
                Assert.Equal("Active", log.StatusAfter);
                Assert.NotNull(log.ChangesJson);
                using var doc = JsonDocument.Parse(log.ChangesJson);
                Assert.Equal(1, doc.RootElement.GetProperty("before").GetProperty("previousActiveVersionNumber").GetInt32());
                Assert.Equal(2, doc.RootElement.GetProperty("after").GetProperty("activatedVersionNumber").GetInt32());
                return true;
            });
        }
        finally
        {
            await CleanupAsync(documentType, [v1Id, v2Id]);
        }
    }

    [Fact]
    public async Task Activate_rejects_non_draft_version_and_stale_concurrency_version()
    {
        var documentType = $"ConflictWf_{Guid.NewGuid():N}"[..24];
        var activeId = Guid.NewGuid();
        var draftId = Guid.NewGuid();

        try
        {
            await SeedWorkflowsAsync(
                CreateOneStepDirectorWorkflow(activeId, documentType, versionNumber: 1, WorkflowDefinitionStatus.Active),
                CreateOneStepDirectorWorkflow(draftId, documentType, versionNumber: 2, WorkflowDefinitionStatus.Draft));

            using var client = Admin();

            using var previewActive = await client.GetAsync($"{BaseUrl}/{activeId}/activation-preview");
            Assert.Equal(HttpStatusCode.Conflict, previewActive.StatusCode);

            using var activateActive = await client.PostAsJsonAsync($"{BaseUrl}/{activeId}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.Conflict, activateActive.StatusCode);

            using var staleVersion = await client.PostAsJsonAsync($"{BaseUrl}/{draftId}/activate", new ActivateWorkflowRequest(99));
            Assert.Equal(HttpStatusCode.Conflict, staleVersion.StatusCode);
        }
        finally
        {
            await CleanupAsync(documentType, [activeId, draftId]);
        }
    }

    [Fact]
    public async Task Activate_rejects_workflow_with_missing_steps_or_locked_approver()
    {
        var documentType = $"InvalidWf_{Guid.NewGuid():N}"[..24];
        var emptyStepsId = Guid.NewGuid();
        var lockedApproverWfId = Guid.NewGuid();
        var lockedUserId = Guid.NewGuid();

        try
        {
            var emptyWorkflow = new WorkflowDefinition
            {
                Id = emptyStepsId,
                Name = "Quy trình rỗng (test)",
                DocumentType = documentType,
                VersionNumber = 1,
                Status = WorkflowDefinitionStatus.Draft,
            };

            await WithDbAsync(async db =>
            {
                db.Set<User>().Add(new User
                {
                    Id = lockedUserId,
                    FullName = "Người duyệt bị khóa",
                    Email = $"locked-{lockedUserId:N}@abc.local",
                    DepartmentId = IdentitySeed.Departments.PhapChe.Id,
                    RoleId = IdentitySeed.Roles.NhanVienPhapChe.Id,
                    Status = UserStatuses.Locked,
                });
                await db.SaveChangesAsync();
                return true;
            });

            var lockedApproverWorkflow = new WorkflowDefinition
            {
                Id = lockedApproverWfId,
                Name = "Quy trình có người duyệt bị khóa (test)",
                DocumentType = documentType,
                VersionNumber = 2,
                Status = WorkflowDefinitionStatus.Draft,
                Steps =
                [
                    new WorkflowStep
                    {
                        Id = Guid.NewGuid(),
                        WorkflowDefinitionId = lockedApproverWfId,
                        OrderNo = 1,
                        Name = "Pháp chế chỉ định",
                        ApproverUserId = lockedUserId,
                    }
                ]
            };

            await SeedWorkflowsAsync(emptyWorkflow, lockedApproverWorkflow);

            using var client = Admin();

            using var emptyResponse = await client.PostAsJsonAsync($"{BaseUrl}/{emptyStepsId}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);

            using var lockedResponse = await client.PostAsJsonAsync($"{BaseUrl}/{lockedApproverWfId}/activate", new ActivateWorkflowRequest(1));
            Assert.Equal(HttpStatusCode.BadRequest, lockedResponse.StatusCode);
            var body = await lockedResponse.Content.ReadAsStringAsync();
            Assert.Contains("Pháp chế chỉ định", body);
        }
        finally
        {
            await CleanupAsync(documentType, [emptyStepsId, lockedApproverWfId]);
            await WithDbAsync(async db =>
            {
                await db.Set<User>().Where(u => u.Id == lockedUserId).ExecuteDeleteAsync();
                return true;
            });
        }
    }

    [Fact]
    public async Task Non_admin_user_cannot_activate_workflow_version()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var response = await client.PostAsJsonAsync($"{BaseUrl}/{Guid.NewGuid()}/activate", new ActivateWorkflowRequest(1));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private Task SeedWorkflowsAsync(params WorkflowDefinition[] workflows) =>
        WithDbAsync(async db =>
        {
            db.Set<WorkflowDefinition>().AddRange(workflows);
            await db.SaveChangesAsync();
            return true;
        });

    private Task CleanupAsync(string documentType, Guid[] workflowIds) =>
        WithDbAsync(async db =>
        {
            await db.Set<ApprovalInstance>()
                .Where(i => i.DocumentType == documentType)
                .ExecuteDeleteAsync();
            await db.Set<WorkflowDefinition>()
                .Where(w => workflowIds.Contains(w.Id))
                .ExecuteDeleteAsync();
            return true;
        });

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await action(db);
    }

    private async Task<T> WithApprovalsAsync<T>(Func<IApprovalService, Task<T>> action)
    {
        using var scope = api.Services.CreateScope();
        var approvals = scope.ServiceProvider.GetRequiredService<IApprovalService>();
        return await action(approvals);
    }

    private static WorkflowDefinition CreateTwoStepWorkflow(
        Guid workflowId,
        string documentType,
        int versionNumber,
        WorkflowDefinitionStatus status) =>
        new()
        {
            Id = workflowId,
            Name = $"Quy trình {documentType} v{versionNumber}",
            DocumentType = documentType,
            VersionNumber = versionNumber,
            Status = status,
            Steps =
            [
                new WorkflowStep
                {
                    Id = Guid.NewGuid(),
                    WorkflowDefinitionId = workflowId,
                    OrderNo = 1,
                    Name = "Pháp chế",
                    ApproverRoleCode = IdentitySeed.Roles.NhanVienPhapChe.Code,
                },
                new WorkflowStep
                {
                    Id = Guid.NewGuid(),
                    WorkflowDefinitionId = workflowId,
                    OrderNo = 2,
                    Name = "Ban Giám đốc",
                    ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
                }
            ]
        };

    private static WorkflowDefinition CreateOneStepDirectorWorkflow(
        Guid workflowId,
        string documentType,
        int versionNumber,
        WorkflowDefinitionStatus status) =>
        new()
        {
            Id = workflowId,
            Name = $"Quy trình {documentType} v{versionNumber}",
            DocumentType = documentType,
            VersionNumber = versionNumber,
            Status = status,
            Steps =
            [
                new WorkflowStep
                {
                    Id = Guid.NewGuid(),
                    WorkflowDefinitionId = workflowId,
                    OrderNo = 1,
                    Name = "Ban Giám đốc",
                    ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code,
                }
            ]
        };
}
