using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

// TASK-32 (PB-32, UC-30): sửa Bảng giá chưa duyệt.
public partial class PriceListVersionTests
{
    [Fact]
    public async Task Owner_edits_draft_scope_dates_and_lines_and_the_change_is_audited()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-04-01", end: "2027-04-30"));
        var version = (await Detail(sales, id)).Version;

        using var response = await Update(sales, id, version, customer, [services[1]], "250.5", "2027-05-01", "2027-05-31", CatalogSeed.Groups[0].Id, note: "  Ghi chú mới  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<PriceListDetail>())!;
        Assert.Equal("Draft", updated.Status);
        Assert.Equal(version + 1, updated.Version);
        Assert.Equal(("2027-05-01", "2027-05-31"), (updated.StartDate, updated.EndDate));
        Assert.Equal(CatalogSeed.Groups[0].Id, updated.ServiceGroupId);
        Assert.Equal("Ghi chú mới", updated.Note);
        Assert.False(updated.UsedByPaymentSheet);
        var line = Assert.Single(updated.Lines);
        Assert.Equal((services[1], "Container", "250.50"), (line.ServiceId, line.Unit, line.UnitPrice));

        using var scope = api.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .SingleAsync(a => a.EntityId == id && a.Action == "UpdatePriceList");
        Assert.Equal((IdentitySeed.Users.MinhAnh.Id, "Draft", "Draft"), (audit.UserId!.Value, audit.StatusBefore, audit.StatusAfter));
        var changes = JsonDocument.Parse(audit.ChangesJson!).RootElement;
        Assert.Equal("2027-04-01", changes.GetProperty("before").GetProperty("StartDate").GetString());
        Assert.Equal(2, changes.GetProperty("before").GetProperty("Lines").GetArrayLength());
        Assert.Equal("250.50", changes.GetProperty("after").GetProperty("Lines")[0].GetProperty("UnitPrice").GetString());
        Assert.Equal("Ghi chú mới", changes.GetProperty("after").GetProperty("Note").GetString());
    }

    [Theory]
    [InlineData("Reject", "Rejected")]
    [InlineData("RequestRevision", "RevisionRequested")]
    public async Task Rejected_or_returned_price_list_is_edited_back_to_draft_and_submitted_again(string decision, string returnedStatus)
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-08-01", end: "2027-08-31"));
        var firstRound = await Submit(sales, id);
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, firstRound, decision, "Đơn giá chưa hợp lý")).StatusCode);
        Assert.Equal(returnedStatus, await Status(id));
        Assert.Equal("Đơn giá chưa hợp lý", (await Detail(sales, id)).LastDecisionReason);

        // Chưa sửa thì chưa gửi lại được: chỉ Bảng giá Nháp được gửi duyệt.
        using (var early = await sales.PostAsync($"/api/v1/pricelists/{id}/submit", null))
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        using var edited = await Update(sales, id, (await Detail(sales, id)).Version, customer, services, "120.00", "2027-08-01", "2027-08-31");
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal("Draft", await Status(id));
        Assert.Null((await Detail(sales, id)).LastDecisionReason);

        var secondRound = await Submit(sales, id);
        Assert.NotEqual(firstRound, secondRound);
        Assert.Equal("PendingApproval", await Status(id));
        using var scope = api.Services.CreateScope();
        var rounds = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ApprovalInstance>()
            .Where(i => i.DocumentType == ApprovalSeed.PriceListDocumentType && i.DocumentId == id).ToListAsync();
        Assert.Equal(2, rounds.Count);
        Assert.Equal(ApprovalInstanceStatus.Running, rounds.Single(i => i.Id == secondRound).Status);
    }

    [Fact]
    public async Task Rejected_price_list_cannot_be_edited_when_its_document_type_terminates_on_rejection()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-10-01", end: "2027-10-31"));
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, id), "Reject", "Không đạt")).StatusCode);

        await SetPriceListRejectionBehavior(RejectionBehavior.Terminate);
        try
        {
            using var response = await Update(sales, id, (await Detail(sales, id)).Version, customer, services, "120.00", "2027-10-01", "2027-10-31");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            await AssertUnchanged(sales, id, "Rejected");
        }
        finally
        {
            await SetPriceListRejectionBehavior(RejectionBehavior.AllowResubmit);
        }
    }

    private async Task SetPriceListRejectionBehavior(RejectionBehavior behavior)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<DocumentType>()
            .Where(t => t.Id == DocumentTypeSeed.PriceList.Id)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.RejectionBehavior, behavior));
    }

    [Theory]
    [InlineData("PendingApproval", HttpStatusCode.Forbidden)]
    [InlineData("Approved", HttpStatusCode.BadRequest)]
    [InlineData("Active", HttpStatusCode.BadRequest)]
    [InlineData("Superseded", HttpStatusCode.BadRequest)]
    [InlineData("Expired", HttpStatusCode.BadRequest)]
    public async Task Price_list_that_is_not_draft_or_returned_cannot_be_edited(string status, HttpStatusCode expected)
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-09-01", end: "2027-09-30"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, status));

        using var response = await Update(sales, id, (await Detail(sales, id)).Version, customer, services, "999.00", "2027-09-01", "2027-09-30");

        Assert.Equal(expected, response.StatusCode);
        await AssertUnchanged(sales, id, status);
    }

    [Fact]
    public async Task Price_list_used_by_a_payment_sheet_cannot_be_edited()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-10-01", end: "2027-10-31"));
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var contract = new Contract
            {
                Id = Guid.NewGuid(),
                Code = "HD-" + Guid.NewGuid().ToString("N")[..8],
                Name = "Hợp đồng dịch vụ cảng",
                CustomerId = customer,
                DocumentTypeId = DocumentTypeSeed.Contract.Id,
                Status = ContractStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            var period = new ProductionPeriod
            {
                Id = Guid.NewGuid(),
                ContractId = contract.Id,
                PeriodName = "Kỳ tháng 10/2027",
                PeriodStart = DateTimeOffset.Parse("2027-10-01T00:00:00Z"),
                PeriodEnd = DateTimeOffset.Parse("2027-10-31T23:59:59Z"),
            };
            var sheet = new PaymentSheet
            {
                Id = Guid.NewGuid(),
                Code = "BTT-" + Guid.NewGuid().ToString("N")[..8],
                CustomerId = customer,
                ContractId = contract.Id,
                PeriodId = period.Id,
                DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            db.AddRange(contract, period, sheet, new PaymentSheetLine
            {
                Id = Guid.NewGuid(),
                PaymentSheetId = sheet.Id,
                ServiceId = services[0],
                PriceListId = id,
                Unit = "Container",
                Quantity = 1,
                UnitPrice = 100,
                LineTotal = 100,
                TaxRate = 0.08m,
                TaxAmount = 8,
            });
            await db.SaveChangesAsync();
        }

        Assert.True((await Detail(sales, id)).UsedByPaymentSheet);
        using var response = await Update(sales, id, (await Detail(sales, id)).Version, customer, services, "999.00", "2027-10-01", "2027-10-31");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Bảng thanh toán", await response.Content.ReadAsStringAsync());
        await AssertUnchanged(sales, id, "Draft");
    }

    [Fact]
    public async Task Edit_with_outdated_version_is_rejected_without_overwriting()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(sales, customer, services, start: "2027-11-01", end: "2027-11-30"));
        var openedVersion = (await Detail(sales, id)).Version;
        using (var first = await Update(sales, id, openedVersion, customer, services, "150.00", "2027-11-01", "2027-11-30"))
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var stale = await Update(sales, id, openedVersion, customer, services, "999.00", "2027-11-01", "2027-11-30");

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.All((await Detail(sales, id)).Lines, l => Assert.Equal("150.00", l.UnitPrice));
    }

    [Fact]
    public async Task Edit_validates_like_creation_and_rejects_overlap_with_approved_price_list()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var approved = await CreatedId(await Create(sales, customer, services, start: "2028-01-01", end: "2028-01-31"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == approved)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        var id = await CreatedId(await Create(sales, customer, services, start: "2028-03-01", end: "2028-03-31"));
        var version = (await Detail(sales, id)).Version;

        using (var reversed = await Update(sales, id, version, customer, services, "100.00", "2028-03-31", "2028-03-01"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
            Assert.True((await reversed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("startDate", out _));
        }
        using (var overlap = await Update(sales, id, version, customer, services, "100.00", "2028-01-15", "2028-02-15"))
        {
            Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
            var conflict = (await overlap.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conflicts")[0];
            Assert.Equal(approved, conflict.GetProperty("id").GetGuid());
        }
        await AssertUnchanged(sales, id, "Draft");
    }

    [Fact]
    public async Task Edited_version_draft_keeps_inherited_scope_and_must_start_after_its_parent()
    {
        var (customer, services) = await Fixture();
        var (otherCustomer, _) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var parent = await CreatedId(await Create(sales, customer, services, start: "2028-05-01", end: "2028-12-31"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == parent)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        using var created = await CreateVersion(sales, parent, services, price: "130.00", start: "2028-07-01", end: "2028-12-31");
        var child = (await created.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;
        var version = (await Detail(sales, child)).Version;

        using (var early = await Update(sales, child, version, customer, services, "140.00", "2028-05-01", "2028-12-31"))
            Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        using var edited = await Update(sales, child, version, otherCustomer, services, "140.00", "2028-08-01", "2028-12-31");

        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var detail = (await edited.Content.ReadFromJsonAsync<PriceListDetail>())!;
        Assert.Equal((customer, parent, "2028-08-01"), (detail.CustomerId!.Value, detail.PreviousVersionId!.Value, detail.StartDate));
    }

    [Fact]
    public async Task Parent_price_list_keeps_only_one_unfinished_version()
    {
        var (customer, services) = await Fixture();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var director = api.CreateClientAs(IdentitySeed.Users.DucHung.Id);
        var parent = await CreatedId(await Create(sales, customer, services, start: "2029-01-01", end: "2029-12-31"));
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == parent)
                .ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));

        // Phiên bản bị Yêu cầu sửa vẫn đang xử lý: chưa tạo được phiên bản khác.
        using var first = await CreateVersion(sales, parent, services, price: "110.00", start: "2029-03-01", end: "2029-12-31");
        var returned = (await first.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, returned), "RequestRevision", "Sửa ngày")).StatusCode);
        using (var blocked = await CreateVersion(sales, parent, services, price: "120.00", start: "2029-04-01", end: "2029-12-31"))
            Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        // Phiên bản bị Từ chối không chặn tạo phiên bản mới, nhưng sau đó không được sửa để chạy song song.
        Assert.Equal(HttpStatusCode.NoContent, (await Decide(director, await Submit(sales, await EditBack(sales, returned, customer, services)), "Reject", "Không đạt")).StatusCode);
        using (var next = await CreateVersion(sales, parent, services, price: "130.00", start: "2029-05-01", end: "2029-12-31"))
            Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        using var revived = await Update(sales, returned, (await Detail(sales, returned)).Version, customer, services, "140.00", "2029-06-01", "2029-12-31");

        Assert.Equal(HttpStatusCode.Conflict, revived.StatusCode);
        Assert.Equal("Rejected", await Status(returned));
    }

    private async Task<Guid> EditBack(HttpClient sales, Guid id, Guid customer, Guid[] services)
    {
        using var response = await Update(sales, id, (await Detail(sales, id)).Version, customer, services, "115.00", "2029-03-01", "2029-12-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return id;
    }

    [Fact]
    public async Task Only_the_owner_can_edit_a_price_list()
    {
        var (customer, services) = await Fixture();
        using var owner = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        using var head = api.CreateClientAs(IdentitySeed.Users.ThuHa.Id);
        using var colleague = api.CreateClientAs(IdentitySeed.Users.VanBinh.Id);
        var id = await CreatedId(await Create(owner, customer, services, start: "2028-06-01", end: "2028-06-30"));
        var version = (await Detail(owner, id)).Version;

        using (var byHead = await Update(head, id, version, customer, services, "999.00", "2028-06-01", "2028-06-30"))
            Assert.Equal(HttpStatusCode.Forbidden, byHead.StatusCode);
        using (var byColleague = await Update(colleague, id, version, customer, services, "999.00", "2028-06-01", "2028-06-30"))
            Assert.Equal(HttpStatusCode.NotFound, byColleague.StatusCode);
        await AssertUnchanged(owner, id, "Draft");
    }

    [Fact]
    public async Task Sales_role_without_update_permission_cannot_edit()
    {
        var (customer, services) = await Fixture();
        using var owner = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var id = await CreatedId(await Create(owner, customer, services, start: "2029-08-01", end: "2029-08-31"));
        using var revoked = ClientWithout(IdentitySeed.Users.MinhAnh.Id, Permissions.PriceListUpdate);

        using var response = await Update(revoked, id, (await Detail(owner, id)).Version, customer, services, "999.00", "2029-08-01", "2029-08-31");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertUnchanged(owner, id, "Draft");
    }

    // Phiên đăng nhập mang quyền của vai trò trừ một quyền, như khi Quản trị thu hồi quyền qua ma trận phân quyền;
    // chỉ đổi trên token, không sửa vai trò dùng chung của các test khác.
    private HttpClient ClientWithout(Guid userId, string permission)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var user = db.Set<User>().AsNoTracking().Include(u => u.Department).Include(u => u.Role).Single(u => u.Id == userId);
        user.Role.Permissions = user.Role.Permissions!.Where(p => p != permission).ToArray();
        var token = tokens.GenerateAccessToken(user).Token;
        db.Add(new UserSession
        {
            Id = Guid.NewGuid(),
            UserType = UserTypes.InternalUser,
            UserId = userId,
            AccessTokenHash = tokens.HashToken(token),
            RefreshTokenHash = tokens.HashToken(Guid.NewGuid().ToString()),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(2),
        });
        db.SaveChanges();
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<PriceListDetail> Detail(HttpClient client, Guid id)
        => (await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{id}"))!;

    private async Task<HttpResponseMessage> Update(HttpClient client, Guid id, int version, Guid customer, Guid[] services,
        string price, string start, string end, Guid? groupId = null, string? note = null)
        => await client.PutAsJsonAsync($"/api/v1/pricelists/{id}", new
        {
            version,
            customerId = customer,
            contractId = await PriceListTestData.ContractId(api, customer),
            serviceGroupId = groupId,
            startDate = start,
            endDate = end,
            note,
            lines = services.Select(s => new { serviceId = s, unitPrice = price }),
        });

    // Bảng giá giữ nguyên trạng thái và đơn giá lúc tạo (100.00) khi lần sửa bị từ chối.
    private async Task AssertUnchanged(HttpClient owner, Guid id, string status)
    {
        Assert.Equal(status, await Status(id));
        var detail = await Detail(owner, id);
        Assert.Equal(2, detail.Lines.Count);
        Assert.All(detail.Lines, l => Assert.Equal("100.00", l.UnitPrice));
    }
}
