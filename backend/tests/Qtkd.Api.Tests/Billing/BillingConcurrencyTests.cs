using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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

/// <summary>
/// Kiểm thử tích hợp đồng thời (concurrency test) trên PostgreSQL thật cho phân hệ Bảng thanh toán và Công nợ
/// (TASK-98, PB-40, PB-46, UC-38, UC-43, UC-45):
/// - Nhiều yêu cầu HTTP đồng thời lập Bảng thanh toán cho cùng Hợp đồng và Kỳ sản lượng (không sinh 2 bảng trùng).
/// - Nhiều yêu cầu HTTP đồng thời lập Hồ sơ điều chỉnh / hủy cho cùng một Bảng thanh toán gốc (tối đa 1 hồ sơ mở).
/// - Nhiều yêu cầu HTTP đồng thời ghi nhận thanh toán lên cùng một khoản Công nợ qua <c>POST /api/v1/receivables/{id}/payments</c>
///   (không mất giao dịch JSONB, số đã thu và còn nợ luôn nhất quán, không thu lố số còn nợ).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BillingConcurrencyTests(RealContractApiFactory api)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record BillingReadyFixture(
        Guid CustomerId,
        Guid ContractId,
        Guid PeriodId,
        Guid Service1Id,
        Guid Service2Id,
        Guid PriceListId);

    private sealed record ConflictErrorBody(
        string? Title,
        Guid? ExistingPaymentSheetId,
        string? ExistingPaymentSheetCode,
        Guid? ExistingAdjustmentId,
        string? ExistingAdjustmentCode);

    private sealed record PaymentValidationErrorBody(
        string? Title,
        decimal? RemainingAmount);

    [Fact]
    public async Task Concurrent_create_payment_sheet_requests_with_distinct_keys_create_only_one_sheet()
    {
        var fx = await SeedBillingReadyScenarioAsync();
        var payload = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        var clients = Enumerable.Range(0, 5)
            .Select(i => api.CreateClientAs(i % 2 == 0 ? IdentitySeed.Users.ThuHuong.Id : IdentitySeed.Users.BaoNgoc.Id))
            .ToArray();

        (HttpStatusCode StatusCode, string Raw)[] results;
        try
        {
            results = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
                {
                    Content = JsonContent.Create(payload),
                };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                using var response = await client.SendAsync(msg);
                var raw = await response.Content.ReadAsStringAsync();
                return (response.StatusCode, Raw: raw);
            });
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        var created = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        var createdDetail = JsonSerializer.Deserialize<PaymentSheetDetail>(created.Raw, JsonOptions)!;
        Assert.Equal(21_700_000m, createdDetail.GrandTotal);

        var conflicts = results.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(4, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            var body = JsonSerializer.Deserialize<ConflictErrorBody>(conflict.Raw, JsonOptions)!;
            Assert.Equal(createdDetail.Id, body.ExistingPaymentSheetId);
            Assert.Equal(createdDetail.Code, body.ExistingPaymentSheetCode);
        }

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var sheetsInDb = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(ps => ps.PeriodId == fx.PeriodId && !ps.IsAdjustment)
            .ToListAsync();
        var onlySheet = Assert.Single(sheetsInDb);
        Assert.Equal(createdDetail.Id, onlySheet.Id);

        var lineCount = await db.Set<PaymentSheetLine>().AsNoTracking()
            .CountAsync(l => l.PaymentSheetId == onlySheet.Id);
        Assert.Equal(2, lineCount);

        var auditCount = await db.Set<SystemAuditLog>().AsNoTracking()
            .CountAsync(a => a.EntityId == onlySheet.Id && a.Action == "CreatePaymentSheet");
        Assert.Equal(1, auditCount);
    }

    [Fact]
    public async Task Concurrent_create_payment_sheet_requests_with_same_idempotency_key_replay_without_duplicates()
    {
        var fx = await SeedBillingReadyScenarioAsync();
        var payload = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
        var sharedKey = Guid.NewGuid().ToString();
        var clients = Enumerable.Range(0, 4)
            .Select(_ => api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id))
            .ToArray();

        (HttpStatusCode StatusCode, PaymentSheetDetail? Detail)[] results;
        try
        {
            results = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
                {
                    Content = JsonContent.Create(payload),
                };
                msg.Headers.Add("Idempotency-Key", sharedKey);
                using var response = await client.SendAsync(msg);
                var detail = await response.Content.ReadFromJsonAsync<PaymentSheetDetail>(JsonOptions);
                return (response.StatusCode, Detail: detail);
            });
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.OK));

        var distinctIds = results.Select(r => r.Detail!.Id).Distinct().ToList();
        var sheetId = Assert.Single(distinctIds);

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Set<PaymentSheet>().AsNoTracking().CountAsync(ps => ps.PeriodId == fx.PeriodId));
        Assert.Equal(1, await db.Set<SystemAuditLog>().AsNoTracking().CountAsync(a => a.EntityId == sheetId && a.Action == "CreatePaymentSheet"));
    }

    [Fact]
    public async Task Concurrent_create_adjustments_on_same_original_sheet_allow_at_most_one_open_adjustment()
    {
        var original = await PaymentSheetScenario.SeedSheetAsync(api, PaymentSheetSigningDocumentHandler.ApprovedStatus);
        var clients = Enumerable.Range(0, 4)
            .Select(i => api.CreateClientAs(i % 2 == 0 ? IdentitySeed.Users.ThuHuong.Id : IdentitySeed.Users.BaoNgoc.Id))
            .ToArray();

        (HttpStatusCode StatusCode, string Raw)[] results;
        try
        {
            results = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var msg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payment-sheets/{original.Id}/adjustments")
                {
                    Content = JsonContent.Create(new PaymentSheetAdjustmentRequest(
                        PaymentSheetAdjustmentKinds.Cancellation,
                        "Hủy bảng thanh toán gốc do sai đối tượng lập bảng.")),
                };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                using var response = await client.SendAsync(msg);
                var raw = await response.Content.ReadAsStringAsync();
                return (response.StatusCode, Raw: raw);
            });
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        var created = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        var createdAdjustment = JsonSerializer.Deserialize<PaymentSheetDetail>(created.Raw, JsonOptions)!;

        var conflicts = results.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(3, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            var body = JsonSerializer.Deserialize<ConflictErrorBody>(conflict.Raw, JsonOptions)!;
            Assert.Equal(createdAdjustment.Id, body.ExistingAdjustmentId);
            Assert.Equal(createdAdjustment.Code, body.ExistingAdjustmentCode);
        }

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var openAdjustments = await db.Set<PaymentSheet>().AsNoTracking()
            .CountAsync(ps => ps.OriginalPaymentSheetId == original.Id && ps.IsAdjustment);
        Assert.Equal(1, openAdjustments);
    }

    [Fact]
    public async Task Concurrent_partial_payments_via_http_on_same_receivable_preserve_all_transactions_and_exact_balances()
    {
        var receivable = await SeedReceivableAsync(totalAmount: 10_000_000m);
        var paidDate = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var amounts = new[] { 2_500_000m, 3_000_000m, 1_500_000m, 3_000_000m };
        var prepared = amounts.Select((amount, idx) => (
            Client: api.CreateClientAs(idx % 2 == 0 ? IdentitySeed.Users.ThuHuong.Id : IdentitySeed.Users.BaoNgoc.Id),
            Amount: amount,
            Index: idx)).ToArray();

        try
        {
            var statuses = await ConcurrencyTestBarrier.RunSynchronizedAsync(prepared, async item =>
            {
                using var form = BuildPaymentForm(item.Amount, paidDate, $"UNC-CONC-{item.Index + 1:D3}", $"Thanh toán đợt {item.Index + 1}");
                using var msg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/receivables/{receivable.Id}/payments")
                {
                    Content = form,
                };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                using var response = await item.Client.SendAsync(msg);
                return response.StatusCode;
            });

            Assert.All(statuses, s => Assert.Equal(HttpStatusCode.Created, s));
        }
        finally
        {
            foreach (var item in prepared) item.Client.Dispose();
        }

        await using var verifyScope = api.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var updated = await verifyDb.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == receivable.Id);
        Assert.Equal(10_000_000m, updated.TotalAmount);
        Assert.Equal(10_000_000m, updated.PaidAmount);
        Assert.Equal(0m, updated.RemainingAmount);
        Assert.Equal(ReceivableStatuses.Settled, updated.Status);

        var parsedRecords = ReceivablePaymentRecordParser.Parse(updated.PaymentRecords);
        Assert.Equal(4, parsedRecords.Count);
        Assert.Equal(10_000_000m, parsedRecords.Sum(r => r.Amount));
        for (var idx = 0; idx < amounts.Length; idx++)
        {
            Assert.Contains(parsedRecords, r => r.DocumentNumber == $"UNC-CONC-{idx + 1:D3}" && r.Amount == amounts[idx]);
        }

        var auditLogs = await verifyDb.Set<SystemAuditLog>().AsNoTracking()
            .CountAsync(a => a.EntityId == receivable.Id && a.Action == "RecordCustomerPayment");
        Assert.Equal(4, auditLogs);
    }

    [Fact]
    public async Task Concurrent_payments_via_http_exceeding_remaining_balance_prevent_overpayment_and_keep_exact_balance()
    {
        var receivable = await SeedReceivableAsync(totalAmount: 10_000_000m);
        var paidDate = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 3 yêu cầu HTTP đồng thời, mỗi yêu cầu 7.000.000 <= 10.000.000 nhưng tổng 21.000.000 > 10.000.000:
        // đúng 1 yêu cầu 201 Created, 2 yêu cầu còn lại 400 Bad Request kèm remainingAmount = 3.000.000.
        var prepared = Enumerable.Range(0, 3)
            .Select(idx => (Client: api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id), Index: idx))
            .ToArray();

        (HttpStatusCode StatusCode, string Raw)[] outcomes;
        try
        {
            outcomes = await ConcurrencyTestBarrier.RunSynchronizedAsync(prepared, async item =>
            {
                using var form = BuildPaymentForm(7_000_000m, paidDate, $"UNC-OVER-{item.Index + 1:D2}", "Thanh toán vượt dư nợ khi đua đồng thời");
                using var msg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/receivables/{receivable.Id}/payments")
                {
                    Content = form,
                };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                using var response = await item.Client.SendAsync(msg);
                var raw = await response.Content.ReadAsStringAsync();
                return (response.StatusCode, Raw: raw);
            });
        }
        finally
        {
            foreach (var item in prepared) item.Client.Dispose();
        }

        var winner = Assert.Single(outcomes, o => o.StatusCode == HttpStatusCode.Created);
        var winnerBody = JsonSerializer.Deserialize<RecordedReceivablePayment>(winner.Raw, JsonOptions)!;
        Assert.Equal(7_000_000m, winnerBody.Receivable.PaidAmount);
        Assert.Equal(3_000_000m, winnerBody.Receivable.RemainingAmount);

        var rejected = outcomes.Where(o => o.StatusCode == HttpStatusCode.BadRequest).ToList();
        Assert.Equal(2, rejected.Count);
        foreach (var bad in rejected)
        {
            var err = JsonSerializer.Deserialize<PaymentValidationErrorBody>(bad.Raw, JsonOptions)!;
            Assert.Equal(3_000_000m, err.RemainingAmount);
        }

        await using var verifyScope = api.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updated = await verifyDb.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == receivable.Id);
        Assert.Equal(7_000_000m, updated.PaidAmount);
        Assert.Equal(3_000_000m, updated.RemainingAmount);
        Assert.Equal(ReceivableStatuses.PartiallyPaid, updated.Status);
        Assert.Single(ReceivablePaymentRecordParser.Parse(updated.PaymentRecords));
    }

    [Fact]
    public async Task Concurrent_payments_via_http_with_same_idempotency_key_record_once_and_db_enforces_balance_invariant()
    {
        var receivable = await SeedReceivableAsync(totalAmount: 10_000_000m);
        var paidDate = ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var sharedKey = Guid.NewGuid().ToString();
        var clients = Enumerable.Range(0, 4)
            .Select(_ => api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id))
            .ToArray();

        try
        {
            var statuses = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var form = BuildPaymentForm(4_000_000m, paidDate, "UNC-IDEM-001", "Thu đợt 1");
                using var msg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/receivables/{receivable.Id}/payments")
                {
                    Content = form,
                };
                msg.Headers.Add("Idempotency-Key", sharedKey);
                using var response = await client.SendAsync(msg);
                return response.StatusCode;
            });

            Assert.Single(statuses, s => s == HttpStatusCode.Created);
            Assert.Equal(3, statuses.Count(s => s == HttpStatusCode.OK));
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        await using var verifyScope = api.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var updated = await verifyDb.Set<Receivable>().AsNoTracking().SingleAsync(r => r.Id == receivable.Id);
        Assert.Equal(4_000_000m, updated.PaidAmount);
        Assert.Equal(6_000_000m, updated.RemainingAmount);
        Assert.Single(ReceivablePaymentRecordParser.Parse(updated.PaymentRecords));

        // Kiểm tra ràng buộc tầng PostgreSQL chk_receivables_balance chặn mọi cập nhật làm lệch total = paid + remaining.
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            verifyDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE receivables SET paid_amount = 5000000 WHERE id = {receivable.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
    }

    private static MultipartFormDataContent BuildPaymentForm(decimal amount, string paidDate, string documentNumber, string note) =>
        new()
        {
            { new StringContent(amount.ToString("0.##", CultureInfo.InvariantCulture)), "Amount" },
            { new StringContent(paidDate), "PaidAt" },
            { new StringContent(ReceivablePaymentMethods.BankTransfer), "Method" },
            { new StringContent(documentNumber), "DocumentNumber" },
            { new StringContent(note), "Note" },
        };

    private async Task<Receivable> SeedReceivableAsync(decimal totalAmount)
    {
        var sheet = await PaymentSheetScenario.SeedSheetAsync(api, PaymentSheetSigningDocumentHandler.PublishedStatus);

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var receivable = new Receivable
        {
            Id = Guid.NewGuid(),
            PaymentSheetId = sheet.Id,
            CustomerId = sheet.CustomerId,
            TotalAmount = totalAmount,
            PaidAmount = 0m,
            RemainingAmount = totalAmount,
            DueDate = ReceivableStatuses.ToStoredDueDate(ReceivableStatuses.TodayInVietnam(DateTimeOffset.UtcNow).AddDays(15)),
            Status = ReceivableStatuses.Outstanding,
            PaymentRecords = "[]",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Add(receivable);
        await db.SaveChangesAsync();
        return receivable;
    }

    private async Task<BillingReadyFixture> SeedBillingReadyScenarioAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N")[..8];

        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = $"ContC-{token}" };
        var tax8 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT8C-{token}", Rate = 0.08m };
        var tax10 = new TaxRate { Id = Guid.NewGuid(), Name = $"VAT10C-{token}", Rate = 0.10m };

        var s1 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DVC1-{token}",
            Name = $"Bốc xếp {token}",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax8.Id,
        };
        var s2 = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DVC2-{token}",
            Name = $"Lưu bãi {token}",
            ServiceGroupId = CatalogSeed.Groups[1].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax10.Id,
        };

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KHC-{token}",
            Name = $"Khách hàng C {token}",
            TaxCode = $"04{token}",
            Address = "TP.HCM",
            Representative = "Nguyễn Văn A",
            ContactPerson = "Trần Thị B",
            Phone = "0901234567",
            Status = CustomerStatus.Active,
        };

        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HDC-{token}",
            CustomerId = customer.Id,
            Name = $"Hợp đồng C {token}",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            EffectiveDate = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            ExpiryDate = DateTimeOffset.Parse("2026-12-31T00:00:00Z"),
            Status = ContractStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var priceList = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = $"BGC-{token}",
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
            IsLocked = true,
            LockedBy = IdentitySeed.Users.QuangHuy.Id,
            LockedAt = DateTimeOffset.UtcNow,
            ReconciliationStatus = ReconciliationStatuses.Agreed,
            StatementVersion = 1,
        };

        db.AddRange(unit, tax8, tax10, s1, s2, customer, contract, priceList, period);
        db.AddRange(
            new PriceListLine { Id = Guid.NewGuid(), PriceListId = priceList.Id, ServiceId = s1.Id, Unit = unit.Name, UnitPrice = 1_000_000m },
            new PriceListLine { Id = Guid.NewGuid(), PriceListId = priceList.Id, ServiceId = s2.Id, Unit = unit.Name, UnitPrice = 250_000m });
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
        return new BillingReadyFixture(customer.Id, contract.Id, period.Id, s1.Id, s2.Id, priceList.Id);
    }
}
