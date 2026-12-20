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

namespace Qtkd.Api.Tests.Billing;

// PB-40 (UC-38, PAY-01, PAY-02, PAY-03, PRC-05, ADR 0018): Tự lập Bảng thanh toán từ Hợp đồng, Bảng giá và Sản lượng.
[Collection(ApiCollection.Name)]
public sealed class PaymentSheetCreationTests(RealContractApiFactory api)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Preview_and_create_payment_sheet_calculates_lines_taxes_totals_and_snapshots_prices()
    {
        var fx = await SeedScenarioAsync();
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);

        // 1. Xem trước không lưu vào DB
        using var previewResponse = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = (await previewResponse.Content.ReadFromJsonAsync<PaymentSheetPreviewResponse>(JsonOptions))!;

        Assert.Equal(2, preview.Lines.Count);
        // Service 1: (10 + 5) * 1_000_000 = 15_000_000, tax 8% = 1_200_000
        // Service 2: 20 * 250_000 = 5_000_000, tax 10% = 500_000
        Assert.Equal(20_000_000m, preview.Subtotal);
        Assert.Equal(1_700_000m, preview.TotalTax);
        Assert.Equal(21_700_000m, preview.GrandTotal);

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Set<PaymentSheet>().AnyAsync(ps => ps.PeriodId == fx.PeriodId));
        }

        // 2. Lưu bảng thanh toán nháp
        var idempotencyKey = Guid.NewGuid().ToString();
        using var createMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(request),
        };
        createMsg.Headers.Add("Idempotency-Key", idempotencyKey);

        using var createResponse = await accountant.SendAsync(createMsg);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = (await createResponse.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;

        Assert.StartsWith($"TT-{DateTimeOffset.UtcNow.Year}-", created.Code);
        Assert.Equal("Draft", created.Status);
        Assert.Equal(IdentitySeed.Users.ThuHuong.Id, created.CreatedBy);
        Assert.Equal(20_000_000m, created.Subtotal);
        Assert.Equal(1_700_000m, created.TotalTax);
        Assert.Equal(21_700_000m, created.GrandTotal);
        Assert.Equal(2, created.Lines.Count);

        var line1 = Assert.Single(created.Lines, l => l.ServiceId == fx.Service1Id);
        Assert.Equal(fx.PriceListId, line1.PriceListId);
        Assert.Equal(15m, line1.Quantity);
        Assert.Equal(1_000_000m, line1.UnitPrice);
        Assert.Equal(15_000_000m, line1.LineTotal);
        Assert.Equal(0.08m, line1.TaxRate);
        Assert.Equal(1_200_000m, line1.TaxAmount);

        // Kiểm tra Audit Log và PRC-05
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var audit = await db.Set<SystemAuditLog>()
                .SingleAsync(a => a.EntityId == created.Id && a.Action == "CreatePaymentSheet");
            Assert.Equal((IdentitySeed.Users.ThuHuong.Id, "Draft"), (audit.UserId, audit.StatusAfter));

            var priceListDetail = await scope.ServiceProvider.GetRequiredService<PriceListOperations>()
                .DetailAsync(fx.PriceListId, default);
            Assert.True(priceListDetail!.UsedByPaymentSheet);

            // 3. PAY-03: Thay đổi đơn giá ở bảng giá gốc (giả lập biến động) và đổi thuế suất của dịch vụ
            await db.Set<PriceListLine>()
                .Where(l => l.PriceListId == fx.PriceListId && l.ServiceId == fx.Service1Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UnitPrice, 9_999_999m));

            var newTax = new TaxRate
            {
                Id = Guid.NewGuid(),
                Name = "Thuế mới " + Guid.NewGuid().ToString("N")[..6],
                Rate = 0.20m,
            };
            db.Add(newTax);
            await db.SaveChangesAsync();
            await db.Set<Service>()
                .Where(s => s.Id == fx.Service1Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TaxRateId, newTax.Id));
        }

        // Bảng thanh toán đã lập vẫn giữ nguyên snapshot đơn giá & thuế suất
        using var detailResponse = await accountant.GetAsync($"/api/v1/payment-sheets/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var reloaded = (await detailResponse.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;
        var reloadedLine1 = Assert.Single(reloaded.Lines, l => l.ServiceId == fx.Service1Id);
        Assert.Equal(1_000_000m, reloadedLine1.UnitPrice);
        Assert.Equal(0.08m, reloadedLine1.TaxRate);
        Assert.Equal(15_000_000m, reloadedLine1.LineTotal);
        Assert.Equal(1_200_000m, reloadedLine1.TaxAmount);
    }

    [Fact]
    public async Task Mid_period_price_list_change_and_multiple_price_lists_split_lines_by_occurrence_date()
    {
        var fx = await SeedMidPeriodPriceChangeScenarioAsync();
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        using var createMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(request),
        };
        createMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var response = await accountant.SendAsync(createMsg);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sheet = (await response.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;

        // 3 dòng: Service1 theo v1 (05/12 + 14/12 = 15 * 1_000_000), Service1 theo v2 (15/12 + 20/12 = 10 * 1_250_000),
        // Service2 theo bảng giá thứ 2 đã Expired nhưng vẫn phủ ngày phát sinh (8 * 500_000).
        Assert.Equal(3, sheet.Lines.Count);

        var s1V1 = Assert.Single(sheet.Lines, l => l.ServiceId == fx.Service1Id && l.PriceListId == fx.PriceListV1Id);
        Assert.Equal((15m, 1_000_000m, 15_000_000m), (s1V1.Quantity, s1V1.UnitPrice, s1V1.LineTotal));

        var s1V2 = Assert.Single(sheet.Lines, l => l.ServiceId == fx.Service1Id && l.PriceListId == fx.PriceListV2Id);
        Assert.Equal((10m, 1_250_000m, 12_500_000m), (s1V2.Quantity, s1V2.UnitPrice, s1V2.LineTotal));

        var s2 = Assert.Single(sheet.Lines, l => l.ServiceId == fx.Service2Id && l.PriceListId == fx.SecondPriceListId);
        Assert.Equal((8m, 500_000m, 4_000_000m), (s2.Quantity, s2.UnitPrice, s2.LineTotal));

        Assert.Equal(31_500_000m, sheet.Subtotal);
    }

    [Theory]
    [InlineData(ContractStatus.Expired)]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Approved)]
    public async Task Rejects_non_active_contract(ContractStatus contractStatus)
    {
        var fx = await SeedScenarioAsync(contractStatus: contractStatus);
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        using var response = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Hợp đồng không ở trạng thái Hiệu lực", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(false, "Agreed")]
    [InlineData(true, "PendingReReconciliation")]
    [InlineData(true, "Disputed")]
    public async Task Rejects_unlocked_or_not_agreed_period(bool isLocked, string reconciliationStatus)
    {
        var fx = await SeedScenarioAsync(isLocked: isLocked, reconciliationStatus: reconciliationStatus);
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        using var response = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_missing_price_list_for_service_or_date_with_details()
    {
        var fx = await SeedScenarioAsync(includePriceForService2: false);
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        using var response = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var missingPrices = doc.RootElement.GetProperty("missingPrices");
        Assert.Equal(1, missingPrices.GetArrayLength());
        Assert.Equal(fx.Service2Id, missingPrices[0].GetProperty("serviceId").GetGuid());
        Assert.Equal("2026-11-12", missingPrices[0].GetProperty("occurrenceDate").GetString());
    }

    [Fact]
    public async Task Rejects_duplicate_original_payment_sheet_for_same_period_with_existing_id()
    {
        var fx = await SeedScenarioAsync();
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);
        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);

        using var firstMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(request),
        };
        firstMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var firstRes = await accountant.SendAsync(firstMsg);
        Assert.Equal(HttpStatusCode.Created, firstRes.StatusCode);
        var created = (await firstRes.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;

        // Gọi preview lại cho cùng kỳ -> 409 kèm existingPaymentSheetId
        using var previewRes = await accountant.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);
        Assert.Equal(HttpStatusCode.Conflict, previewRes.StatusCode);
        using var previewDoc = JsonDocument.Parse(await previewRes.Content.ReadAsStringAsync());
        Assert.Equal(created.Id, previewDoc.RootElement.GetProperty("existingPaymentSheetId").GetGuid());
        Assert.Equal(created.Code, previewDoc.RootElement.GetProperty("existingPaymentSheetCode").GetString());

        // Gọi create với Idempotency-Key mới cho cùng kỳ -> 409 Conflict
        using var secondMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(request),
        };
        secondMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var secondRes = await accountant.SendAsync(secondMsg);
        Assert.Equal(HttpStatusCode.Conflict, secondRes.StatusCode);
    }

    [Fact]
    public async Task Idempotency_key_replays_same_sheet_and_rejects_different_payload()
    {
        var fx1 = await SeedScenarioAsync();
        var fx2 = await SeedScenarioAsync();
        using var accountant = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);
        var key = Guid.NewGuid().ToString();

        var req1 = new PaymentSheetCalculationRequest(fx1.CustomerId, fx1.ContractId, fx1.PeriodId);
        using var firstMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(req1),
        };
        firstMsg.Headers.Add("Idempotency-Key", key);
        using var firstRes = await accountant.SendAsync(firstMsg);
        Assert.Equal(HttpStatusCode.Created, firstRes.StatusCode);
        var created = (await firstRes.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;

        // Replay cùng Idempotency-Key + cùng payload -> 200 OK trả đúng bảng thanh toán đã tạo
        using var replayMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(req1),
        };
        replayMsg.Headers.Add("Idempotency-Key", key);
        using var replayRes = await accountant.SendAsync(replayMsg);
        Assert.Equal(HttpStatusCode.OK, replayRes.StatusCode);
        var replayed = (await replayRes.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions))!;
        Assert.Equal(created.Id, replayed.Id);
        Assert.Equal(created.Code, replayed.Code);

        // Dùng lại Idempotency-Key với payload khác -> 409 Conflict
        var req2 = new PaymentSheetCalculationRequest(fx2.CustomerId, fx2.ContractId, fx2.PeriodId);
        using var mismatchMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(req2),
        };
        mismatchMsg.Headers.Add("Idempotency-Key", key);
        using var mismatchRes = await accountant.SendAsync(mismatchMsg);
        Assert.Equal(HttpStatusCode.Conflict, mismatchRes.StatusCode);
    }

    [Fact]
    public async Task Unauthorized_user_without_settlement_create_permission_receives_403()
    {
        var fx = await SeedScenarioAsync();
        using var sales = api.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var request = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);

        using var lookupRes = await sales.GetAsync("/api/v1/payment-sheets/lookups");
        Assert.Equal(HttpStatusCode.Forbidden, lookupRes.StatusCode);

        using var previewRes = await sales.PostAsJsonAsync("/api/v1/payment-sheets/preview", request);
        Assert.Equal(HttpStatusCode.Forbidden, previewRes.StatusCode);

        using var createMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
        {
            Content = JsonContent.Create(request),
        };
        createMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var createRes = await sales.SendAsync(createMsg);
        Assert.Equal(HttpStatusCode.Forbidden, createRes.StatusCode);
    }

    private async Task<BasicScenario> SeedScenarioAsync(
        ContractStatus contractStatus = ContractStatus.Active,
        bool isLocked = true,
        string reconciliationStatus = "Agreed",
        bool includePriceForService2 = true)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N")[..8];

        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"Cont-{token}" };
        var tax8 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT8-{token}", Rate = 0.08m };
        var tax10 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT10-{token}", Rate = 0.10m };
        var s1 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV1-{token}",
            Name = $"Bốc xếp {token}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax8.Id,
        };
        var s2 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV2-{token}",
            Name = $"Lưu bãi {token}",
            ServiceGroupId = CatalogSeed.Groups[1].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax10.Id,
        };

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{token}",
            Name = $"Khách hàng {token}",
            TaxCode = $"03{token}",
            Address = "TP.HCM",
            Representative = "Nguyễn Văn A",
            ContactPerson = "Trần Thị B",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
        };
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{token}",
            CustomerId = customer.Id,
            Name = $"Hợp đồng {token}",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            EffectiveDate = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            ExpiryDate = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = contractStatus,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BG-{token}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = DateTimeOffset.Parse("2026-11-01T00:00:00Z"),
            EffectiveTo = DateTimeOffset.Parse("2026-11-30T00:00:00Z"),
            Status = "Active",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contract.Id,
            PeriodName = $"Kỳ 11/2026 {token}",
            PeriodStart = DateTimeOffset.Parse("2026-11-01T00:00:00Z"),
            PeriodEnd = DateTimeOffset.Parse("2026-11-30T00:00:00Z"),
            IsLocked = isLocked,
            LockedBy = isLocked ? IdentitySeed.Users.MinhHoang.Id : null,
            LockedAt = isLocked ? DateTimeOffset.UtcNow : null,
            ReconciliationStatus = reconciliationStatus,
        };

        db.AddRange(unit, tax8, tax10, s1, s2, customer, contract, priceList, period);
        db.Add(new PriceListLine
        {
            Id = Guid.NewGuid(),
            PriceListId = priceList.Id,
            ServiceId = s1.Id,
            Unit = unit.Name,
            UnitPrice = 1_000_000m,
        });
        if (includePriceForService2)
        {
            db.Add(new PriceListLine
            {
                Id = Guid.NewGuid(),
                PriceListId = priceList.Id,
                ServiceId = s2.Id,
                Unit = unit.Name,
                UnitPrice = 250_000m,
            });
        }

        db.AddRange(
            new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = period.Id,
                ServiceId = s1.Id,
                OccurrenceDate = DateTimeOffset.Parse("2026-11-05T00:00:00Z"),
                Quantity = 10m,
                Unit = unit.Name,
                CreatedBy = IdentitySeed.Users.MinhHoang.Id,
            },
            new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = period.Id,
                ServiceId = s1.Id,
                OccurrenceDate = DateTimeOffset.Parse("2026-11-18T00:00:00Z"),
                Quantity = 5m,
                Unit = unit.Name,
                CreatedBy = IdentitySeed.Users.MinhHoang.Id,
            },
            new ProductionVolume
            {
                Id = Guid.NewGuid(),
                PeriodId = period.Id,
                ServiceId = s2.Id,
                OccurrenceDate = DateTimeOffset.Parse("2026-11-12T00:00:00Z"),
                Quantity = 20m,
                Unit = unit.Name,
                CreatedBy = IdentitySeed.Users.MinhHoang.Id,
            });

        await db.SaveChangesAsync();
        return new BasicScenario(customer.Id, contract.Id, period.Id, priceList.Id, s1.Id, s2.Id);
    }

    private async Task<MidPeriodScenario> SeedMidPeriodPriceChangeScenarioAsync()
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N")[..8];

        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"Chuyen-{token}" };
        var tax8 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT8M-{token}", Rate = 0.08m };
        var s1 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DVA-{token}",
            Name = $"Vận chuyển A {token}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax8.Id,
        };
        var s2 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DVB-{token}",
            Name = $"Lưu kho B {token}",
            ServiceGroupId = CatalogSeed.Groups[1].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax8.Id,
        };

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KHM-{token}",
            Name = $"Khách hàng M {token}",
            TaxCode = $"04{token}",
            Address = "Hải Phòng",
            Representative = "Lê Văn C",
            ContactPerson = "Phạm Thị D",
            Phone = "0907654321",
            Status = CustomerStatus.Active,
        };
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HDM-{token}",
            CustomerId = customer.Id,
            Name = $"Hợp đồng M {token}",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            EffectiveDate = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            ExpiryDate = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        // v1 bị Superseded không cắt ngắn EffectiveTo gốc (ADR 0018)
        var plV1 = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BGM1-{token}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = DateTimeOffset.Parse("2026-12-01T00:00:00Z"),
            EffectiveTo = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = "Superseded",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var plV2 = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BGM2-{token}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 2,
            PreviousVersionId = plV1.Id,
            EffectiveFrom = DateTimeOffset.Parse("2026-12-15T00:00:00Z"),
            EffectiveTo = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = "Active",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        var plB = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BGMB-{token}",
            CustomerId = customer.Id,
            ContractId = contract.Id,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            VersionNumber = 1,
            EffectiveFrom = DateTimeOffset.Parse("2026-12-01T00:00:00Z"),
            EffectiveTo = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = "Expired",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contract.Id,
            PeriodName = $"Kỳ 12/2026 {token}",
            PeriodStart = DateTimeOffset.Parse("2026-12-01T00:00:00Z"),
            PeriodEnd = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            IsLocked = true,
            LockedBy = IdentitySeed.Users.MinhHoang.Id,
            LockedAt = DateTimeOffset.UtcNow,
            ReconciliationStatus = "Agreed",
        };

        db.AddRange(unit, tax8, s1, s2, customer, contract, plV1, plV2, plB, period);
        db.AddRange(
            new PriceListLine { Id = Guid.NewGuid(), PriceListId = plV1.Id, ServiceId = s1.Id, Unit = unit.Name, UnitPrice = 1_000_000m },
            new PriceListLine { Id = Guid.NewGuid(), PriceListId = plV2.Id, ServiceId = s1.Id, Unit = unit.Name, UnitPrice = 1_250_000m },
            new PriceListLine { Id = Guid.NewGuid(), PriceListId = plB.Id, ServiceId = s2.Id, Unit = unit.Name, UnitPrice = 500_000m });

        db.AddRange(
            new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = s1.Id, OccurrenceDate = DateTimeOffset.Parse("2026-12-05T00:00:00Z"), Quantity = 10m, Unit = unit.Name, CreatedBy = IdentitySeed.Users.MinhHoang.Id },
            new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = s1.Id, OccurrenceDate = DateTimeOffset.Parse("2026-12-14T00:00:00Z"), Quantity = 5m, Unit = unit.Name, CreatedBy = IdentitySeed.Users.MinhHoang.Id },
            new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = s1.Id, OccurrenceDate = DateTimeOffset.Parse("2026-12-15T00:00:00Z"), Quantity = 8m, Unit = unit.Name, CreatedBy = IdentitySeed.Users.MinhHoang.Id },
            new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = s1.Id, OccurrenceDate = DateTimeOffset.Parse("2026-12-20T00:00:00Z"), Quantity = 2m, Unit = unit.Name, CreatedBy = IdentitySeed.Users.MinhHoang.Id },
            new ProductionVolume { Id = Guid.NewGuid(), PeriodId = period.Id, ServiceId = s2.Id, OccurrenceDate = DateTimeOffset.Parse("2026-12-10T00:00:00Z"), Quantity = 8m, Unit = unit.Name, CreatedBy = IdentitySeed.Users.MinhHoang.Id });

        await db.SaveChangesAsync();
        return new MidPeriodScenario(customer.Id, contract.Id, period.Id, plV1.Id, plV2.Id, plB.Id, s1.Id, s2.Id);
    }

    private sealed record BasicScenario(Guid CustomerId, Guid ContractId, Guid PeriodId, Guid PriceListId, Guid Service1Id, Guid Service2Id);

    private sealed record MidPeriodScenario(
        Guid CustomerId,
        Guid ContractId,
        Guid PeriodId,
        Guid PriceListV1Id,
        Guid PriceListV2Id,
        Guid SecondPriceListId,
        Guid Service1Id,
        Guid Service2Id);
}
