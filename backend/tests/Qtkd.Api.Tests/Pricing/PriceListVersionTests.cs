using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Pricing;

[Collection(ApiCollection.Name)]
public partial class PriceListVersionTests(RealContractApiFactory api)
{
    [Fact]
    public async Task Create_new_version_from_approved_or_active_price_list_increments_version_and_records_audit()
    {
        // Nghiệm thu 1: Tạo được phiên bản mới từ bảng giá đang dùng (Approved hoặc Active)
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        // 1. Tạo bản gốc v1 và chuyển sang Approved
        using var created = await Create(client, customer, services, price: "100.00", start: "2027-01-01", end: "2027-01-31");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var v1Id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == v1Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        }

        // 2. Kiểm tra context tạo phiên bản mới
        var contextRes = await client.GetAsync($"/api/v1/pricelists/{v1Id}/new-version-context");
        Assert.Equal(HttpStatusCode.OK, contextRes.StatusCode);
        var context = await contextRes.Content.ReadFromJsonAsync<PriceListVersionContextDto>();
        Assert.NotNull(context);
        Assert.Equal(2, context.NextVersionNumber);
        Assert.Equal(v1Id, context.ParentPriceList.Id);
        Assert.Equal(2, context.ParentPriceList.Lines.Count);

        // 3. Tạo phiên bản mới v2 với giá mới 150.00
        var key = Guid.NewGuid();
        using var versionRes = await CreateVersion(client, v1Id, services, key: key, price: "150.00", start: "2027-02-01", end: "2027-02-28", note: "Điều chỉnh tăng giá vận chuyển");
        Assert.Equal(HttpStatusCode.Created, versionRes.StatusCode);
        var v2Detail = await versionRes.Content.ReadFromJsonAsync<PriceListDetail>();
        Assert.NotNull(v2Detail);
        Assert.Equal(2, v2Detail.VersionNumber);
        Assert.Equal("Draft", v2Detail.Status);
        Assert.Equal(v1Id, v2Detail.PreviousVersionId);
        Assert.Equal(customer, v2Detail.CustomerId);
        Assert.Equal("2027-02-01", v2Detail.StartDate);
        Assert.Equal("2027-02-28", v2Detail.EndDate);

        // Kiểm tra diff so sánh đơn giá cũ/mới (UC-31 luồng chính bước 7)
        Assert.All(v2Detail.Lines, line =>
        {
            Assert.Equal("150.00", line.UnitPrice);
            Assert.Equal("100.00", line.PreviousUnitPrice);
        });

        // 4. Kiểm tra Idempotency replay
        using var replayRes = await CreateVersion(client, v1Id, services, key: key, price: "150.00", start: "2027-02-01", end: "2027-02-28", note: "Điều chỉnh tăng giá vận chuyển");
        Assert.Equal(HttpStatusCode.OK, replayRes.StatusCode);
        var replayDetail = await replayRes.Content.ReadFromJsonAsync<PriceListDetail>();
        Assert.Equal(v2Detail.Id, replayDetail!.Id);

        // Idempotency với payload khác -> 409 Conflict
        using var conflictKeyRes = await CreateVersion(client, v1Id, services, key: key, price: "180.00", start: "2027-02-01", end: "2027-02-28");
        Assert.Equal(HttpStatusCode.Conflict, conflictKeyRes.StatusCode);

        // 5. Kiểm tra ghi nhận SystemAuditLog
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var audit = await db.Set<SystemAuditLog>()
                .Where(a => a.EntityType == "PriceList" && a.EntityId == v2Detail.Id && a.Action == "CreatePriceListVersion")
                .SingleOrDefaultAsync();
            Assert.NotNull(audit);
            Assert.Equal(IdentitySeed.Users.MinhAnh.Id, audit.UserId);
            Assert.Equal("Draft", audit.StatusAfter);
        }
    }

    [Fact]
    public async Task Cannot_create_version_if_parent_is_not_approved_or_has_pending_child()
    {
        // UC-31 Ngoại lệ A2 & A3
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        // 1. Bản gốc ở trạng thái Draft -> từ chối tạo version mới (A2)
        using var created = await Create(client, customer, services, price: "100.00", start: "2027-01-01", end: "2027-01-31");
        var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var contextDraft = await client.GetAsync($"/api/v1/pricelists/{draftId}/new-version-context");
        Assert.Equal(HttpStatusCode.BadRequest, contextDraft.StatusCode);

        using var createDraftVersion = await CreateVersion(client, draftId, services, start: "2027-02-01", end: "2027-02-28");
        Assert.Equal(HttpStatusCode.BadRequest, createDraftVersion.StatusCode);

        // Chuyển sang Approved
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == draftId).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        }

        // 2. Tạo phiên bản 2 ở trạng thái Draft
        using var version1 = await CreateVersion(client, draftId, services, start: "2027-02-01", end: "2027-02-28");
        Assert.Equal(HttpStatusCode.Created, version1.StatusCode);
        var v2Id = (await version1.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;

        // 3. Cố gắng tạo thêm phiên bản khác trong khi v2 đang Draft -> Báo 409 Conflict kèm draftChildId (A3)
        using var contextChild = await client.GetAsync($"/api/v1/pricelists/{draftId}/new-version-context");
        Assert.Equal(HttpStatusCode.Conflict, contextChild.StatusCode);
        var childConflict = await contextChild.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(v2Id, childConflict.GetProperty("draftChildId").GetGuid());

        using var secondVersion = await CreateVersion(client, draftId, services, start: "2027-03-01", end: "2027-03-31");
        Assert.Equal(HttpStatusCode.Conflict, secondVersion.StatusCode);
    }

    [Fact]
    public async Task Version_validates_dates_and_excludes_parent_from_conflicts()
    {
        // PRC-02 & PRC-03
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        using var created = await Create(client, customer, services, price: "100.00", start: "2027-01-01", end: "2027-01-31");
        var parentId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == parentId).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        }

        // Ngày bắt đầu phiên bản mới <= ngày bắt đầu bản gốc -> Lỗi PRC-02
        using var invalidStart = await CreateVersion(client, parentId, services, start: "2027-01-01", end: "2027-01-31");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStart.StatusCode);
        var errors = (await invalidStart.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("startDate", out _));

        // Ngày bắt đầu > ngày kết thúc -> Lỗi PRC-02
        using var invertedDates = await CreateVersion(client, parentId, services, start: "2027-02-15", end: "2027-02-10");
        Assert.Equal(HttpStatusCode.BadRequest, invertedDates.StatusCode);

        // Ngày hợp lệ (2027-01-15 -> 2027-02-28, trùng một phần với bản gốc đang Active 2027-01-01 -> 2027-01-31)
        // nhưng bản gốc là bản được thay thế nên KHÔNG bị báo trùng kỳ theo PRC-03
        using var validVersion = await CreateVersion(client, parentId, services, start: "2027-01-15", end: "2027-02-28");
        Assert.Equal(HttpStatusCode.Created, validVersion.StatusCode);
    }

    [Fact]
    public async Task When_new_version_becomes_effective_parent_version_is_superseded_and_ceases_to_apply()
    {
        // Nghiệm thu 2: Phiên bản mới có hiệu lực thì bản cũ ngừng áp dụng (PRC-04)
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        // 1. Tạo và kích hoạt bản gốc v1 (Active)
        using var created = await Create(client, customer, services, price: "100.00", start: "2027-01-01", end: "2027-12-31");
        var v1Id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == v1Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        }

        // 2. Tạo phiên bản v2 kế thừa từ v1
        using var versionRes = await CreateVersion(client, v1Id, services, price: "160.00", start: "2027-06-01", end: "2027-12-31");
        Assert.Equal(HttpStatusCode.Created, versionRes.StatusCode);
        var v2Id = (await versionRes.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;

        // Giả lập v2 đã được phê duyệt (Approved)
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == v2Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        }

        // Trước ngày hiệu lực của v2: v1 vẫn Active, v2 Approved
        var v1Before = await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v1Id}");
        var v2Before = await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v2Id}");
        Assert.Equal("Active", v1Before!.Status);
        Assert.Equal("Approved", v2Before!.Status);

        // 3. Kích hoạt hiệu lực cho phiên bản mới v2 tại mốc thời gian 2027-06-01
        var asOf = DateTimeOffset.Parse("2027-06-01T00:00:00Z");
        using (var activationScope = api.Services.CreateScope())
            Assert.True(await activationScope.ServiceProvider.GetRequiredService<PriceListOperations>().ActivateVersionAsync(v2Id, asOf, default));

        // 4. Kiểm tra: v2 trở thành Active, v1 tự động chuyển sang Superseded ("Bị thay thế" - ngừng áp dụng)
        var v1After = await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v1Id}");
        var v2After = await client.GetFromJsonAsync<PriceListDetail>($"/api/v1/pricelists/{v2Id}");
        Assert.Equal("Superseded", v1After!.Status);
        Assert.Equal("Active", v2After!.Status);

        // 5. Kiểm tra nhật ký hệ thống ghi nhận chuyển trạng thái cả 2 bản
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var supersedeAudit = await db.Set<SystemAuditLog>()
                .Where(a => a.EntityType == "PriceList" && a.EntityId == v1Id && a.Action == "SupersedePriceList")
                .SingleOrDefaultAsync();
            Assert.NotNull(supersedeAudit);
            Assert.Equal("Active", supersedeAudit.StatusBefore);
            Assert.Equal("Superseded", supersedeAudit.StatusAfter);

            var activateAudit = await db.Set<SystemAuditLog>()
                .Where(a => a.EntityType == "PriceList" && a.EntityId == v2Id && a.Action == "ActivatePriceList")
                .SingleOrDefaultAsync();
            Assert.NotNull(activateAudit);
            Assert.Equal("Approved", activateAudit.StatusBefore);
            Assert.Equal("Active", activateAudit.StatusAfter);
        }
    }

    [Fact]
    public async Task Existing_payment_sheets_retain_original_prices_when_new_price_list_version_is_created_and_activated()
    {
        // Nghiệm thu 3: Bảng thanh toán đã lập vẫn giữ giá cũ (PAY-03)
        var (customer, services) = await Fixture();
        using var client = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);

        // 1. Tạo bảng giá v1 với đơn giá 100.00
        using var created = await Create(client, customer, services, price: "100.00", start: "2027-01-01", end: "2027-12-31");
        var v1Id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == v1Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Active"));
        }

        // 2. Tạo Hợp đồng, Kỳ sản lượng và Bảng thanh toán gắn với Bảng giá v1
        var paymentSheetId = Guid.NewGuid();
        var paymentSheetLineId = Guid.NewGuid();
        const decimal originalUnitPrice = 100.00m;
        const decimal quantity = 50m;
        const decimal expectedLineTotal = 5000.00m;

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
            db.Add(contract);

            var period = new ProductionPeriod
            {
                Id = Guid.NewGuid(),
                ContractId = contract.Id,
                PeriodName = "Kỳ tháng 01/2027",
                PeriodStart = DateTimeOffset.Parse("2027-01-01T00:00:00Z"),
                PeriodEnd = DateTimeOffset.Parse("2027-01-31T23:59:59Z"),
            };
            db.Add(period);

            var paymentSheet = new PaymentSheet
            {
                Id = paymentSheetId,
                Code = "BTT-" + Guid.NewGuid().ToString("N")[..8],
                CustomerId = customer,
                ContractId = contract.Id,
                PeriodId = period.Id,
                DocumentTypeId = DocumentTypeSeed.PaymentSheet.Id,
                Subtotal = expectedLineTotal,
                TotalTax = expectedLineTotal * 0.1m,
                GrandTotal = expectedLineTotal * 1.1m,
                Status = "Draft",
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            };
            db.Add(paymentSheet);

            var paymentSheetLine = new PaymentSheetLine
            {
                Id = paymentSheetLineId,
                PaymentSheetId = paymentSheetId,
                ServiceId = services[0],
                PriceListId = v1Id, // Liên kết với bảng giá v1 (ADR 0018)
                Unit = "Container",
                Quantity = quantity,
                UnitPrice = originalUnitPrice, // Đơn giá 100.00
                LineTotal = expectedLineTotal,
                TaxRate = 0.1m,
                TaxAmount = expectedLineTotal * 0.1m,
            };
            db.Add(paymentSheetLine);

            await db.SaveChangesAsync();
        }

        // 3. Tạo phiên bản v2 với giá mới tăng vọt lên 250.00
        using var versionRes = await CreateVersion(client, v1Id, services, price: "250.00", start: "2027-02-01", end: "2027-12-31");
        Assert.Equal(HttpStatusCode.Created, versionRes.StatusCode);
        var v2Id = (await versionRes.Content.ReadFromJsonAsync<PriceListDetail>())!.Id;

        // Kích hoạt v2 -> v1 trở thành Superseded
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Set<PriceList>().Where(p => p.Id == v2Id).ExecuteUpdateAsync(p => p.SetProperty(x => x.Status, "Approved"));
        }
        var asOf = DateTimeOffset.Parse("2027-02-01T00:00:00Z");
        using (var activationScope = api.Services.CreateScope())
            Assert.True(await activationScope.ServiceProvider.GetRequiredService<PriceListOperations>().ActivateVersionAsync(v2Id, asOf, default));

        // 4. Kiểm tra tính toàn vẹn của Bảng thanh toán đã lập trước đó (PAY-03):
        // Bảng thanh toán vẫn giữ nguyên PriceListId là v1, UnitPrice là 100.00, LineTotal và Subtotal không đổi!
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var savedSheet = await db.Set<PaymentSheet>().SingleAsync(ps => ps.Id == paymentSheetId);
            Assert.Equal(expectedLineTotal, savedSheet.Subtotal);

            var savedLine = await db.Set<PaymentSheetLine>().SingleAsync(psl => psl.Id == paymentSheetLineId);
            Assert.Equal(v1Id, savedLine.PriceListId);
            Assert.Equal(originalUnitPrice, savedLine.UnitPrice);
            Assert.Equal(expectedLineTotal, savedLine.LineTotal);
            Assert.Equal(quantity, savedLine.Quantity);
        }
    }

    private static Task<HttpResponseMessage> CreateVersion(HttpClient client, Guid parentId, Guid[] services, Guid? key = null,
        string price = "150.00", string start = "2027-02-01", string end = "2027-02-28", Guid? addendumId = null, string note = "Update price list", bool isRenewal = false)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(start), "StartDate" },
            { new StringContent(end), "EndDate" },
            { new StringContent(note), "Note" },
            { new StringContent(isRenewal.ToString()), "IsRenewal" },
        };
        if (addendumId.HasValue) form.Add(new StringContent(addendumId.Value.ToString()), "AddendumId");
        for (var i = 0; i < services.Length; i++)
        {
            form.Add(new StringContent(services[i].ToString()), $"Lines[{i}].ServiceId");
            form.Add(new StringContent(price), $"Lines[{i}].UnitPrice");
            form.Add(new StringContent($"Ghi chú dòng {i + 1}"), $"Lines[{i}].Note");
        }
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/pricelists/{parentId}/versions") { Content = form };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return client.SendAsync(request);
    }

    private async Task<(Guid CustomerId, Guid[] Services)> Fixture()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = "KH-" + Guid.NewGuid().ToString("N")[..9],
            Name = "Pricing version customer",
            TaxCode = Random.Shared.NextInt64(1000000000, 9999999999).ToString(),
            Address = "Test Address",
            Representative = "Test Representative",
            ContactPerson = "Test Contact",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var unit = await db.Set<UnitOfMeasure>().SingleOrDefaultAsync(u => u.Name == "Container");
        if (unit is null) { unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Container" }; db.Add(unit); }
        var tax = new TaxRate { Id = Guid.NewGuid(), Name = "VAT-" + Guid.NewGuid().ToString("N"), Rate = 0.1m };
        db.AddRange(customer, tax);
        db.Add(PriceListTestData.Contract(customer.Id));
        var services = Enumerable.Range(0, 2).Select(_ => new Service
        {
            Id = Guid.NewGuid(),
            Code = "S" + Guid.NewGuid().ToString("N")[..20],
            Name = "Logistics service",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
        }).ToArray();
        db.AddRange(services);
        await db.SaveChangesAsync();
        return (customer.Id, services.Select(s => s.Id).ToArray());
    }

    private async Task<HttpResponseMessage> Create(HttpClient client, Guid customer, Guid[] services, Guid? key = null,
        string price = "100.00", string start = "2027-01-01", string end = "2027-01-31", Guid? groupId = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(customer.ToString()), "CustomerId" },
            { new StringContent(start), "StartDate" },
            { new StringContent(end), "EndDate" },
        };
        if (await PriceListTestData.ContractId(api, customer) is { } contractId)
            form.Add(new StringContent(contractId.ToString()), "ContractId");
        if (groupId.HasValue) form.Add(new StringContent(groupId.Value.ToString()), "ServiceGroupId");
        for (var i = 0; i < services.Length; i++)
        {
            form.Add(new StringContent(services[i].ToString()), $"Lines[{i}].ServiceId");
            form.Add(new StringContent(price), $"Lines[{i}].UnitPrice");
            form.Add(new StringContent("Điều kiện áp dụng dòng giá"), $"Lines[{i}].Note");
        }
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pricelists") { Content = form };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return await client.SendAsync(request);
    }
}
