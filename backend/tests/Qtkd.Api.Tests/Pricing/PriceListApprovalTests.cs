using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

// TASK-34 (PB-34): Ban Giám đốc phê duyệt Bảng giá qua module Phê duyệt dùng chung.
public partial class PriceListVersionTests
{
    [Fact]
    public async Task Director_approval_marks_price_list_approved_and_it_becomes_active_only_from_start_date()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-03-01", end: "2027-03-31"));
        var instanceId = await Submit(sales, id);

        var detail = await director.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{instanceId}");
        Assert.True(detail!.IsActionable);

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, instanceId, "Approve", null)).StatusCode);
        Assert.Equal("Approved", await Status(id));
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(ApprovalInstanceStatus.Approved, (await db.Set<ApprovalInstance>().SingleAsync(i => i.Id == instanceId)).Status);
            Assert.True(await db.Set<SystemAuditLog>().AnyAsync(a => a.EntityId == id && a.Action == "Approve" && a.UserId == IdentitySeed.Users.DucHung.Id));

            // Đường chạy của PriceListActivationJob: trước ngày bắt đầu chưa áp dụng, tới ngày thì Đang áp dụng.
            var operations = scope.ServiceProvider.GetRequiredService<PriceListOperations>();
            await operations.ActivateDuePriceListsAsync(DateTimeOffset.Parse("2027-02-28T23:59:59Z"), default);
        }
        Assert.Equal("Approved", await Status(id));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PriceListOperations>().ActivateDuePriceListsAsync(DateTimeOffset.Parse("2027-03-01T00:00:00Z"), default);
        Assert.Equal("Active", await Status(id));
    }

    [Fact]
    public async Task Approving_new_version_keeps_current_version_active_until_new_start_date()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var (v1, v2) = await ActiveVersionWithPendingChild(sales);
        var instanceId = (await sales.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v2}"))!.ApprovalInstanceId!.Value;

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, instanceId, "Approve", null)).StatusCode);
        Assert.Equal("Approved", await Status(v2));
        Assert.Equal("Active", await Status(v1));

        using (var scope = api.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<PriceListOperations>()
                .ActivateVersionAsync(v2, DateTimeOffset.Parse("2027-06-01T00:00:00Z"), default));
        Assert.Equal("Active", await Status(v2));
        Assert.Equal("Superseded", await Status(v1));
    }

    [Theory]
    [InlineData("Reject", "Rejected")]
    [InlineData("RequestRevision", "RevisionRequested")]
    public async Task Reject_or_revision_requires_reason_and_leaves_current_price_list_untouched(string decision, string expectedStatus)
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var (v1, v2) = await ActiveVersionWithPendingChild(sales);
        var instanceId = (await sales.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v2}"))!.ApprovalInstanceId!.Value;

        foreach (var blank in new[] { null, "", "   " })
            Assert.Equal(HttpStatusCode.BadRequest, (await Decide(director, instanceId, decision, blank)).StatusCode);
        Assert.Equal("PendingApproval", await Status(v2));
        await AssertRunning(instanceId);

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, instanceId, decision, "  Đơn giá chưa khớp phụ lục  ")).StatusCode);
        Assert.Equal(expectedStatus, await Status(v2));
        Assert.Equal("Active", await Status(v1));
        using var scope = api.Services.CreateScope();
        var step = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ApprovalInstanceStep>().SingleAsync(s => s.ApprovalInstanceId == instanceId);
        Assert.Equal("Đơn giá chưa khớp phụ lục", step.Reason);
    }

    [Fact]
    public async Task Approving_second_overlapping_price_list_returns_conflict_and_rolls_back_everything()
    {
        // PRC-03: hai Bảng giá chồng kỳ cùng Chờ duyệt; lúc gửi chưa bảng nào được duyệt nên đều lọt qua.
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var first = await CreatedId(await Create(sales, customer, services, start: "2027-01-01", end: "2027-01-31"));
        var second = await CreatedId(await Create(sales, customer, services, start: "2027-01-15", end: "2027-02-15"));
        var firstRound = await Submit(sales, first);
        var secondRound = await Submit(sales, second);

        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, firstRound, "Approve", null)).StatusCode);
        using var conflict = await Decide(director, secondRound, "Approve", null);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var firstCode = (await sales.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{first}"))!.Code;
        Assert.Contains(firstCode, (await conflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());

        // Engine đã lưu Bước duyệt trước khi handler ném lỗi; transaction phải rollback toàn bộ.
        // Bảng giá đã duyệt trước đó không bị lượt duyệt thất bại làm đổi trạng thái.
        Assert.Equal("Approved", await Status(first));
        Assert.Equal("PendingApproval", await Status(second));
        await AssertRunning(secondRound);
        using (var scope = api.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AnyAsync(a => a.EntityId == second && a.Action == "Approve"));

        // Không bị treo: Ban Giám đốc vẫn Yêu cầu sửa được.
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, secondRound, "RequestRevision", "Đổi ngày bắt đầu sau 31/01/2027")).StatusCode);
        Assert.Equal("RevisionRequested", await Status(second));
        Assert.Equal("Approved", await Status(first));
    }

    [Fact]
    public async Task Activation_job_activates_only_due_version_and_supersedes_only_its_previous_version()
    {
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var (v1, v2) = await ActiveVersionWithPendingChild(sales);
        var v2Round = (await sales.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v2}"))!.ApprovalInstanceId!.Value;
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, v2Round, "Approve", null)).StatusCode);

        // Bảng giá khác đang áp dụng (không có bản kế tiếp) và bảng giá đã duyệt nhưng chưa tới ngày.
        var (otherCustomer, otherServices) = await Fixture();
        var otherActive = await CreatedId(await Create(sales, otherCustomer, otherServices, start: "2027-01-01", end: "2027-08-31"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == otherActive).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        var notYetDue = await CreatedId(await Create(sales, otherCustomer, otherServices, start: "2027-09-01", end: "2027-12-31"));
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, notYetDue), "Approve", null)).StatusCode);

        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PriceListOperations>().ActivateDuePriceListsAsync(DateTimeOffset.Parse("2027-06-01T00:00:00Z"), default);

        Assert.Equal("Active", await Status(v2));
        Assert.Equal("Superseded", await Status(v1));
        Assert.Equal("Active", await Status(otherActive));
        Assert.Equal("Approved", await Status(notYetDue));

        using (var scope = api.Services.CreateScope())
        {
            var ids = new[] { v1, v2, otherActive, notYetDue };
            var changes = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
                .Where(a => ids.Contains(a.EntityId) && (a.Action == "ActivatePriceList" || a.Action == "SupersedePriceList"))
                .Select(a => new { a.EntityId, a.Action })
                .ToListAsync();
            Assert.Equal(2, changes.Count);
            Assert.Contains(changes, c => c.EntityId == v2 && c.Action == "ActivatePriceList");
            Assert.Contains(changes, c => c.EntityId == v1 && c.Action == "SupersedePriceList");
        }
    }

    private async Task<(Guid V1, Guid V2)> ActiveVersionWithPendingChild(HttpClient sales)
    {
        var (customer, services) = await Fixture();
        var v1 = await CreatedId(await Create(sales, customer, services, price: "100.00", start: "2027-01-01", end: "2027-12-31"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == v1).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        using var version = await CreateVersion(sales, v1, services, price: "160.00", start: "2027-06-01", end: "2027-12-31");
        Assert.Equal(HttpStatusCode.Created, version.StatusCode);
        var v2 = (await version.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;
        await Submit(sales, v2);
        return (v1, v2);
    }

    private static async Task<Guid> CreatedId(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }
    }

    private static async Task<Guid> Submit(HttpClient client, Guid id)
    {
        using var response = await client.PostAsync($"/api/v1/pricelists/{id}/submit", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PriceListDetail>())!.ApprovalInstanceId!.Value;
    }

    private static Task<HttpResponseMessage> Decide(HttpClient director, Guid instanceId, string decision, string? reason)
        => director.PostAsJsonAsync($"/api/v1/approvals/{instanceId}/decision", new ApprovalDecisionRequest(decision, reason));

    private async Task<string> Status(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id).Select(p => p.Status).SingleAsync();
    }

    private async Task AssertRunning(Guid instanceId)
    {
        using var scope = api.Services.CreateScope();
        var instance = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ApprovalInstance>().Include(i => i.Steps).SingleAsync(i => i.Id == instanceId);
        Assert.Equal(ApprovalInstanceStatus.Running, instance.Status);
        Assert.Equal(ApprovalStepStatus.InProgress, Assert.Single(instance.Steps).Status);
    }
}
