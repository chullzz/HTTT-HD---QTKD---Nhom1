using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Approvals;

// TASK-55 (PB-16, UC-14): khai báo Bước duyệt và người xử lý trên phiên bản Quy trình Nháp.
[Collection(ApiCollection.Name)]
public class WorkflowStepApiTests(ApiFactory api)
{
    private const string Url = "/api/v1/workflows";

    private HttpClient Admin() => api.CreateClientAs(IdentitySeed.Users.QuanTriVien.Id);

    private static readonly string PhapChe = IdentitySeed.Roles.NhanVienPhapChe.Code;
    private static readonly string GiamDoc = IdentitySeed.Roles.GiamDoc.Code;

    // ---- Nghiệm thu 1: thêm, sắp xếp, xóa Bước duyệt ----

    [Fact]
    public async Task Admin_adds_updates_reorders_and_deletes_steps_of_a_draft()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, sourceId: null);

            draft = await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput(" Pháp chế ", PhapChe, null, draft.Version)));
            draft = await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Giám đốc", null, IdentitySeed.Users.DucHung.Id, draft.Version)));
            draft = await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Kiểm tra cuối", GiamDoc, null, draft.Version)));
            Assert.Equal(["Pháp chế", "Giám đốc", "Kiểm tra cuối"], draft.Steps.Select(s => s.Name));
            Assert.Equal([1, 2, 3], draft.Steps.Select(s => s.OrderNo));
            Assert.Equal((null, IdentitySeed.Users.DucHung.Id), (draft.Steps[1].ApproverRoleCode, draft.Steps[1].ApproverUserId));

            // Đổi bước theo Người dùng thành theo Vai trò.
            var second = draft.Steps[1];
            draft = await OkAsync(client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/{second.Id}", new WorkflowStepInput("Ban Giám đốc", GiamDoc, null, draft.Version)));
            Assert.Equal(("Ban Giám đốc", GiamDoc, (Guid?)null), (draft.Steps[1].Name, draft.Steps[1].ApproverRoleCode, draft.Steps[1].ApproverUserId));

            // Sắp xếp lại: bước cuối lên đầu.
            var reversed = draft.Steps.Select(s => s.Id).Reverse().ToList();
            draft = await OkAsync(client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/order", new WorkflowStepOrderInput(reversed, draft.Version)));
            Assert.Equal(reversed, draft.Steps.Select(s => s.Id));
            Assert.Equal([1, 2, 3], draft.Steps.Select(s => s.OrderNo));

            // Xóa bước giữa: thứ tự còn lại liên tục từ 1.
            var middle = draft.Steps[1];
            draft = await OkAsync(client.DeleteAsync($"{Url}/{draft.Id}/steps/{middle.Id}?version={draft.Version}"));
            Assert.Equal([reversed[0], reversed[2]], draft.Steps.Select(s => s.Id));
            Assert.Equal([1, 2], draft.Steps.Select(s => s.OrderNo));

            var actions = await WithDbAsync(db => db.Set<SystemAuditLog>()
                .Where(l => l.EntityId == middle.Id).Select(l => l.Action).ToListAsync());
            Assert.Contains("CreateWorkflowStep", actions);
            Assert.Contains("DeleteWorkflowStep", actions);
            var reorderLogs = await WithDbAsync(db => db.Set<SystemAuditLog>()
                .Where(l => l.EntityId == draft.Id && l.Action == "ReorderWorkflowSteps").CountAsync());
            Assert.Equal(2, reorderLogs); // một lần sắp xếp, một lần xóa bước
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    [Fact]
    public async Task Deleting_the_last_step_keeps_order_and_writes_no_reorder_log()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, sourceId: null);
            draft = await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Pháp chế", PhapChe, null, draft.Version)));
            draft = await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Ban Giám đốc", GiamDoc, null, draft.Version)));
            var last = draft.Steps[1];

            draft = await OkAsync(client.DeleteAsync($"{Url}/{draft.Id}/steps/{last.Id}?version={draft.Version}"));

            Assert.Equal(["Pháp chế"], draft.Steps.Select(s => s.Name));
            Assert.Equal([1], draft.Steps.Select(s => s.OrderNo));
            var deleteLogs = await WithDbAsync(db => db.Set<SystemAuditLog>()
                .Where(l => l.EntityId == last.Id && l.Action == "DeleteWorkflowStep").CountAsync());
            Assert.Equal(1, deleteLogs);
            var reorderLogs = await WithDbAsync(db => db.Set<SystemAuditLog>()
                .Where(l => l.EntityId == draft.Id && l.Action == "ReorderWorkflowSteps").CountAsync());
            Assert.Equal(0, reorderLogs);
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    [Fact]
    public async Task Reorder_requires_exactly_the_current_steps()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, seed.ActiveId);
            var ids = draft.Steps.Select(s => s.Id).ToList();

            List<Guid>[] wrongLists = [[ids[0]], [ids[0], ids[0]], [ids[0], ids[1], Guid.NewGuid()], [ids[0], Guid.NewGuid()]];
            foreach (var wrong in wrongLists)
            {
                using var response = await client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/order", new WorkflowStepOrderInput(wrong, draft.Version));
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Contains("\"stepIds\"", await response.Content.ReadAsStringAsync());
            }

            var after = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{draft.Id}"))!;
            Assert.Equal(ids, after.Steps.Select(s => s.Id));
            Assert.Equal(draft.Version, after.Version);
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    // ---- Nghiệm thu 2: mỗi bước chọn Vai trò hoặc Người dùng, người được chọn phải đang hoạt động ----

    [Fact]
    public async Task Step_needs_exactly_one_role_or_user_that_yields_an_active_approver()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, sourceId: null);

            var invalid = new (WorkflowStepInput Input, string Field)[]
            {
                (new(" ", PhapChe, null, draft.Version), "name"),
                (new("Không chọn", null, null, draft.Version), "approver"),
                (new("Chọn cả hai", PhapChe, IdentitySeed.Users.DucHung.Id, draft.Version), "approver"),
                (new("Vai trò không tồn tại", "KHONG_TON_TAI", null, draft.Version), "approver"),
                // Vai trò có quyền duyệt nhưng thành viên duy nhất đã bị khóa.
                (new("Vai trò chỉ còn người bị khóa", seed.RoleCode, null, draft.Version), "approver"),
                // Trưởng phòng Kinh doanh không có quyền duyệt.
                (new("Vai trò không có quyền duyệt", IdentitySeed.Roles.TruongPhongKinhDoanh.Code, null, draft.Version), "approver"),
                (new("Người dùng bị khóa", null, seed.LockedUserId, draft.Version), "approver"),
                (new("Người dùng không có quyền duyệt", null, IdentitySeed.Users.MinhAnh.Id, draft.Version), "approver"),
                (new("Người dùng không tồn tại", null, Guid.NewGuid(), draft.Version), "approver"),
            };
            foreach (var (input, field) in invalid)
            {
                using var response = await client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", input);
                Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{input.Name}: {response.StatusCode}");
                Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
            }
            Assert.Empty((await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{draft.Id}"))!.Steps);

            // Mở khóa thì Vai trò lại có Người duyệt hợp lệ.
            await WithDbAsync(db => db.Set<User>().Where(u => u.Id == seed.LockedUserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, UserStatuses.Active)));
            await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Vai trò thử", seed.RoleCode, null, draft.Version)));
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    [Fact]
    public async Task Approver_options_mark_who_can_approve()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var options = (await client.GetFromJsonAsync<ApproverOptions>($"{Url}/approver-options"))!;

            Assert.Equal(0, options.Roles.Single(r => r.Code == seed.RoleCode).ApproverCount);
            Assert.Equal(0, options.Roles.Single(r => r.Code == IdentitySeed.Roles.TruongPhongKinhDoanh.Code).ApproverCount);
            Assert.True(options.Roles.Single(r => r.Code == PhapChe).ApproverCount >= 2);
            Assert.True(options.Users.Single(u => u.Id == IdentitySeed.Users.DucHung.Id).CanApprove);
            Assert.False(options.Users.Single(u => u.Id == seed.LockedUserId).CanApprove);
            Assert.False(options.Users.Single(u => u.Id == IdentitySeed.Users.MinhAnh.Id).CanApprove);
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    // ---- Nghiệm thu 4: thay đổi bước không làm đổi Lượt duyệt đang chạy ----

    [Fact]
    public async Task Steps_of_an_active_or_inactive_version_cannot_be_changed()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var active = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{seed.ActiveId}"))!;
            var step = active.Steps[0];

            await AssertNotDraftAsync(client.PostAsJsonAsync($"{Url}/{active.Id}/steps", new WorkflowStepInput("Thêm", GiamDoc, null, active.Version)));
            await AssertNotDraftAsync(client.PutAsJsonAsync($"{Url}/{active.Id}/steps/{step.Id}", new WorkflowStepInput("Sửa", GiamDoc, null, active.Version)));
            await AssertNotDraftAsync(client.DeleteAsync($"{Url}/{active.Id}/steps/{step.Id}?version={active.Version}"));
            await AssertNotDraftAsync(client.PutAsJsonAsync($"{Url}/{active.Id}/steps/order", new WorkflowStepOrderInput(active.Steps.Select(s => s.Id).Reverse().ToList(), active.Version)));

            await WithDbAsync(db => db.Set<WorkflowDefinition>().Where(w => w.Id == seed.ActiveId)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, WorkflowDefinitionStatus.Inactive)));
            await AssertNotDraftAsync(client.PutAsJsonAsync($"{Url}/{active.Id}/steps/{step.Id}", new WorkflowStepInput("Sửa", GiamDoc, null, active.Version)));

            var after = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{seed.ActiveId}"))!;
            Assert.Equal(
                active.Steps.Select(s => (s.Id, s.OrderNo, s.Name, s.ApproverRoleCode)),
                after.Steps.Select(s => (s.Id, s.OrderNo, s.Name, s.ApproverRoleCode)));
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    [Fact]
    public async Task Running_approval_is_unchanged_when_steps_of_a_new_draft_are_changed()
    {
        // Loại hồ sơ này có handler giả trong ApiFactory nên Gửi duyệt được.
        var seed = await SeedAsync(api.VersionedHandler.DocumentType);
        try
        {
            api.VersionedHandler.Reset();
            var running = await SubmitAsync(seed.Code);
            var before = await SnapshotAsync(running);

            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, seed.ActiveId);
            draft = await OkAsync(client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/{draft.Steps[0].Id}", new WorkflowStepInput("Chỉ Ban Giám đốc", GiamDoc, null, draft.Version)));
            draft = await OkAsync(client.DeleteAsync($"{Url}/{draft.Id}/steps/{draft.Steps[1].Id}?version={draft.Version}"));
            await OkAsync(client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Thêm", null, IdentitySeed.Users.DucHung.Id, draft.Version)));

            Assert.Equal(before, await SnapshotAsync(running));
            Assert.Equal(seed.ActiveId, before.WorkflowDefinitionId);
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    // ---- Chống sửa đè và phân quyền ----

    [Fact]
    public async Task Stale_version_is_rejected_and_changes_nothing()
    {
        var seed = await SeedAsync();
        try
        {
            using var client = Admin();
            var draft = await CreateDraftAsync(client, seed.Code, seed.ActiveId);
            var stale = draft.Version;
            await OkAsync(client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/{draft.Steps[0].Id}", new WorkflowStepInput("Đổi tên", PhapChe, null, stale)));

            using var add = await client.PostAsJsonAsync($"{Url}/{draft.Id}/steps", new WorkflowStepInput("Thêm", GiamDoc, null, stale));
            using var delete = await client.DeleteAsync($"{Url}/{draft.Id}/steps/{draft.Steps[1].Id}?version={stale}");
            using var reorder = await client.PutAsJsonAsync($"{Url}/{draft.Id}/steps/order", new WorkflowStepOrderInput(draft.Steps.Select(s => s.Id).Reverse().ToList(), stale));
            foreach (var response in new[] { add, delete, reorder })
            {
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                Assert.Contains("workflow.stale", await response.Content.ReadAsStringAsync());
            }

            var after = (await client.GetFromJsonAsync<WorkflowDetails>($"{Url}/{draft.Id}"))!;
            Assert.Equal(draft.Steps.Select(s => s.Id), after.Steps.Select(s => s.Id));
            Assert.Equal("Đổi tên", after.Steps[0].Name);
        }
        finally
        {
            await CleanupAsync(seed);
        }
    }

    [Fact]
    public async Task User_without_system_manage_permission_is_forbidden()
    {
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Url}/approver-options")).StatusCode);
        using var add = await client.PostAsJsonAsync($"{Url}/{ApprovalSeed.ContractDefinitionId}/steps", new WorkflowStepInput("X", GiamDoc, null, 1));
        Assert.Equal(HttpStatusCode.Forbidden, add.StatusCode);
    }

    private static async Task AssertNotDraftAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("workflow.not_draft", await response.Content.ReadAsStringAsync());
    }

    private static async Task<WorkflowDetails> OkAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<WorkflowDetails>())!;
    }

    private static async Task<WorkflowDetails> CreateDraftAsync(HttpClient client, string code, Guid? sourceId)
    {
        using var created = await client.PostAsJsonAsync(Url, new WorkflowInput(code, "Bản Nháp", null, sourceId, null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<WorkflowDetails>())!;
    }

    private async Task<Guid> SubmitAsync(string code)
    {
        using var scope = api.Services.CreateScope();
        var instance = await scope.ServiceProvider.GetRequiredService<IApprovalService>()
            .SubmitAsync(code, Guid.NewGuid(), IdentitySeed.Users.MinhAnh.Id);
        return instance.Id;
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

    private sealed record Seed(string Code, Guid ActiveId, string RoleCode, Guid RoleId, Guid LockedUserId);

    /// <summary>
    /// Loại hồ sơ riêng kèm phiên bản 1 đang kích hoạt có 2 bước (Pháp chế, Ban Giám đốc), và một Vai trò có quyền duyệt
    /// mà thành viên duy nhất đã bị khóa, để không đụng dữ liệu seed.
    /// </summary>
    private async Task<Seed> SeedAsync(string? code = null)
    {
        code ??= $"Ws{Guid.NewGuid():N}"[..20];
        var active = new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            Name = $"Quy trình {code} v1",
            DocumentType = code,
            Status = WorkflowDefinitionStatus.Active,
        };
        active.Steps.Add(new WorkflowStep { Id = Guid.NewGuid(), OrderNo = 1, Name = "Pháp chế", ApproverRoleCode = PhapChe });
        active.Steps.Add(new WorkflowStep { Id = Guid.NewGuid(), OrderNo = 2, Name = "Ban Giám đốc", ApproverRoleCode = GiamDoc });

        var role = new Role
        {
            Id = Guid.NewGuid(),
            Code = $"TEST_{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
            Name = "Vai trò duyệt thử nghiệm",
            Permissions = [Permissions.ApprovalView, Permissions.ApprovalReview],
        };
        var locked = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Người duyệt đã bị khóa",
            Email = $"{Guid.NewGuid():N}@test.local",
            DepartmentId = IdentitySeed.Departments.PhapChe.Id,
            RoleId = role.Id,
            Status = UserStatuses.Locked,
        };

        await WithDbAsync(db =>
        {
            db.Add(new DocumentType { Id = Guid.NewGuid(), Code = code, Name = $"Loại {code}", NumberPrefix = Guid.NewGuid().ToString("N")[..10] });
            db.Add(active);
            db.Add(role);
            db.Add(locked);
            return db.SaveChangesAsync();
        });
        return new Seed(code, active.Id, role.Code, role.Id, locked.Id);
    }

    private Task CleanupAsync(Seed seed) => WithDbAsync(async db =>
    {
        await db.Set<ApprovalInstance>().Where(i => i.DocumentType == seed.Code).ExecuteDeleteAsync();
        await db.Set<WorkflowDefinition>().Where(w => w.DocumentType == seed.Code).ExecuteDeleteAsync();
        await db.Set<DocumentType>().Where(t => t.Code == seed.Code).ExecuteDeleteAsync();
        await db.Set<User>().Where(u => u.Id == seed.LockedUserId).ExecuteDeleteAsync();
        return await db.Set<Role>().Where(r => r.Id == seed.RoleId).ExecuteDeleteAsync();
    });

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = api.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
