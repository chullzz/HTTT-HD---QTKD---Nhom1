using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Approvals;

// TASK-54 (PB-15, UC-13): tạo và sửa Quy trình phê duyệt theo phiên bản.
[Collection(ApiCollection.Name)]
public class WorkflowApiTests(ApiFactory api)
{
    private const string Url = "/api/v1/workflows";

    private HttpClient Admin() => api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

    [Fact]
    public async Task Admin_lists_creates_and_renames_workflow_versions_of_a_document_type()
    {
        var (code, v1Id) = await SeedAsync();
        try
        {
            using var client = Admin();

            using var created = await client.PostAsJsonAsync(Url, new WorkflowInput($" {code} ", " Quy trình mới ", " Dùng cho hồ sơ nhỏ ", null, null));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var draft = (await created.Content.ReadFromJsonAsync<WorkflowDetails>())!;
            Assert.Equal((code, "Quy trình mới", "Dùng cho hồ sơ nhỏ", 2, WorkflowDefinitionStatus.Draft), (draft.DocumentType, draft.Name, draft.Description, draft.VersionNumber, draft.Status));
            Assert.Empty(draft.Steps);

            var versions = (await client.GetFromJsonAsync<List<WorkflowDetails>>($"{Url}?documentType={Uri.EscapeDataString($" {code} ")}"))!;
            Assert.Equal([draft.Id, v1Id], versions.Select(v => v.Id));
            Assert.Equal([1, 2], versions[1].Steps.Select(s => s.OrderNo));

            var allVersions = (await client.GetFromJsonAsync<List<WorkflowDetails>>(Url))!;
            Assert.Contains(allVersions, v => v.Id == draft.Id);
            Assert.Contains(allVersions, v => v.Id == ApprovalSeed.ContractDefinitionId);

            using var renamed = await client.PutAsJsonAsync($"{Url}/{draft.Id}", new WorkflowInput(null, "Đã đổi tên", " Mô tả đã sửa ", null, draft.Version));
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
            var saved = (await renamed.Content.ReadFromJsonAsync<WorkflowDetails>())!;
            Assert.Equal(("Đã đổi tên", "Mô tả đã sửa", draft.Version + 1), (saved.Name, saved.Description, saved.Version));

            // Sửa bằng phiên bản cũ: người khác vừa cập nhật.
            using var stale = await client.PutAsJsonAsync($"{Url}/{draft.Id}", new WorkflowInput(null, "Sửa đè", null, null, draft.Version));
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Contains("workflow.stale", await stale.Content.ReadAsStringAsync());

            using var scope = api.Services.CreateScope();
            var actions = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
                .Where(l => l.EntityId == draft.Id).Select(l => l.Action).ToListAsync();
            Assert.Contains("CreateWorkflowDefinition", actions);
            Assert.Contains("UpdateWorkflowDefinition", actions);

            using var deleted = await client.DeleteAsync($"{Url}/{draft.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{draft.Id}")).StatusCode);
        }
        finally
        {
            await CleanupAsync(code);
        }
    }

    [Fact]
    public async Task Invalid_input_is_rejected_with_field_errors()
    {
        var (code, _) = await SeedAsync();
        try
        {
            using var client = Admin();

            using var invalid = await client.PostAsJsonAsync(Url, new WorkflowInput("KhongTonTai", " ", null, null, null));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var body = await invalid.Content.ReadAsStringAsync();
            Assert.Contains("\"documentType\"", body);
            Assert.Contains("\"name\"", body);

            // Sao chép từ phiên bản của Loại hồ sơ khác.
            using var wrongSource = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Sao chép", null, ApprovalSeed.ContractDefinitionId, null));
            Assert.Equal(HttpStatusCode.BadRequest, wrongSource.StatusCode);
            Assert.Contains("\"sourceWorkflowId\"", await wrongSource.Content.ReadAsStringAsync());

            // Loại hồ sơ đã ngừng sử dụng thì không tạo phiên bản mới.
            await WithDbAsync(db => db.Set<DocumentType>().Where(t => t.Code == code).ExecuteUpdateAsync(t => t.SetProperty(x => x.Status, "Inactive")));
            using var inactive = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Bản mới", null, null, null));
            Assert.Equal(HttpStatusCode.BadRequest, inactive.StatusCode);
            Assert.Contains("ngừng sử dụng", await inactive.Content.ReadAsStringAsync());

            using var missingSource = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Sao chép", null, Guid.NewGuid(), null));
            Assert.Equal(HttpStatusCode.NotFound, missingSource.StatusCode);
        }
        finally
        {
            await CleanupAsync(code);
        }
    }

    [Fact]
    public async Task Changing_a_workflow_in_use_creates_a_new_draft_copy_and_leaves_the_active_version_untouched()
    {
        var (code, v1Id) = await SeedAsync();
        try
        {
            using var client = Admin();
            var before = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{v1Id}"))!;

            // Bản đang kích hoạt và bản đã ngừng không sửa, không xóa được.
            using var editActive = await client.PutAsJsonAsync($"{Url}/{v1Id}", new WorkflowInput(null, "Sửa trực tiếp", null, null, before.Version));
            Assert.Equal(HttpStatusCode.Conflict, editActive.StatusCode);
            Assert.Contains("workflow.not_draft", await editActive.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{Url}/{v1Id}")).StatusCode);

            using var copied = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Bản sao", null, v1Id, null));
            Assert.Equal(HttpStatusCode.Created, copied.StatusCode);
            var draft = (await copied.Content.ReadFromJsonAsync<WorkflowDetails>())!;
            Assert.Equal(WorkflowDefinitionStatus.Draft, draft.Status);
            Assert.Equal(before.Description, draft.Description); // không nhập mô tả thì lấy mô tả của bản nguồn
            Assert.Equal(
                before.Steps.Select(s => (s.OrderNo, s.Name, s.ApproverRoleCode, s.ApproverUserId)),
                draft.Steps.Select(s => (s.OrderNo, s.Name, s.ApproverRoleCode, s.ApproverUserId)));
            Assert.Empty(draft.Steps.Select(s => s.Id).Intersect(before.Steps.Select(s => s.Id)));

            var after = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{v1Id}"))!;
            Assert.Equal((before.Name, before.Status, before.Version), (after.Name, after.Status, after.Version));
            Assert.Equal(before.Steps.Select(s => s.Id), after.Steps.Select(s => s.Id));

            await WithDbAsync(db => db.Set<WorkflowDefinition>().Where(w => w.Id == v1Id)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, WorkflowDefinitionStatus.Inactive)));
            using var editInactive = await client.PutAsJsonAsync($"{Url}/{v1Id}", new WorkflowInput(null, "Sửa bản cũ", null, null, before.Version));
            Assert.Equal(HttpStatusCode.Conflict, editInactive.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{Url}/{v1Id}")).StatusCode);
        }
        finally
        {
            await CleanupAsync(code);
        }
    }

    [Fact]
    public async Task Running_approval_keeps_its_workflow_version_when_the_workflow_is_changed()
    {
        // Loại hồ sơ này có handler giả trong ApiFactory nên Gửi duyệt được.
        var (code, v1Id) = await SeedAsync(api.VersionedHandler.DocumentType);
        try
        {
            api.VersionedHandler.Reset();
            using var scope = api.Services.CreateScope();
            var running = await scope.ServiceProvider.GetRequiredService<IApprovalService>()
                .SubmitAsync(code, Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);
            var before = await SnapshotAsync(running.Id);

            using var client = Admin();
            using var copied = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Bản sửa", null, v1Id, null));
            var draft = (await copied.Content.ReadFromJsonAsync<WorkflowDetails>())!;
            using var renamed = await client.PutAsJsonAsync($"{Url}/{draft.Id}", new WorkflowInput(null, "Bản sửa lần 2", null, null, draft.Version));
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

            Assert.Equal(before, await SnapshotAsync(running.Id));
            Assert.Equal(v1Id, before.WorkflowDefinitionId);
            Assert.Equal(WorkflowDefinitionStatus.Active, (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{v1Id}"))!.Status);
        }
        finally
        {
            await CleanupAsync(code);
        }
    }

    [Fact]
    public async Task User_without_system_manage_permission_is_forbidden()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Url}?documentType={ApprovalSeed.ContractDocumentType}")).StatusCode);
        using var create = await client.PostAsJsonAsync(Url, new WorkflowInput(ApprovalSeed.ContractDocumentType, "X", null, null, null));
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    private sealed record InstanceSnapshot(Guid WorkflowDefinitionId, ApprovalInstanceStatus Status, string Steps);

    private Task<InstanceSnapshot> SnapshotAsync(Guid instanceId) => WithDbAsync(async db =>
    {
        var instance = await db.Set<ApprovalInstance>().AsNoTracking()
            .Include(i => i.Steps).ThenInclude(s => s.Approvers)
            .SingleAsync(i => i.Id == instanceId);
        var steps = string.Join("|", instance.Steps.OrderBy(s => s.OrderNo).Select(s =>
            $"{s.OrderNo}:{s.WorkflowStepId}:{s.Status}:{string.Join(",", s.Approvers.Select(a => a.UserId).Order())}"));
        return new InstanceSnapshot(instance.WorkflowDefinitionId, instance.Status, steps);
    });

    /// <summary>Tạo một Loại hồ sơ riêng kèm phiên bản 1 đang kích hoạt có 2 bước, để không đụng dữ liệu seed.</summary>
    private async Task<(string Code, Guid V1Id)> SeedAsync(string? code = null)
    {
        code ??= $"Wf{Guid.NewGuid():N}"[..20];
        var v1 = new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Name = $"Quy trình {code} v1",
            Description = "Mô tả v1",
            DocumentType = code,
            Status = WorkflowDefinitionStatus.Active,
        };
        v1.Steps.Add(new WorkflowStep { Id = Guid.NewGuid(), OrderNo = 1, Name = "Pháp chế", ApproverRoleCode = IdentitySeed.Roles.NhanVienPhapChe.Code });
        v1.Steps.Add(new WorkflowStep { Id = Guid.NewGuid(), OrderNo = 2, Name = "Ban Giám đốc", ApproverRoleCode = IdentitySeed.Roles.GiamDoc.Code });

        await WithDbAsync(db =>
        {
            db.Add(new DocumentType { Id = Guid.NewGuid(), Code = code, Name = $"Loại {code}", NumberPrefix = Guid.NewGuid().ToString("N")[..10] });
            db.Add(v1);
            return db.SaveChangesAsync();
        });
        return (code, v1.Id);
    }

    private Task CleanupAsync(string code) => WithDbAsync(async db =>
    {
        await db.Set<ApprovalInstance>().Where(i => i.DocumentType == code).ExecuteDeleteAsync();
        await db.Set<WorkflowDefinition>().Where(w => w.DocumentType == code).ExecuteDeleteAsync();
        return await db.Set<DocumentType>().Where(t => t.Code == code).ExecuteDeleteAsync();
    });

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = api.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
