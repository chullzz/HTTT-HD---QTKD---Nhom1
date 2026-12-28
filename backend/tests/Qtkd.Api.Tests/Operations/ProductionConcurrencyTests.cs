using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Qtkd.Api.Approvals;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Operations;

/// <summary>
/// Kiểm thử tích hợp đồng thời (concurrency test) trên PostgreSQL thật cho phân hệ Sản lượng
/// (TASK-98, PB-39, UC-33, UC-34, UC-36, UC-37, UC-46):
/// - Hai hoặc nhiều yêu cầu đồng thời khóa cùng một Kỳ sản lượng.
/// - Vừa khóa Kỳ sản lượng vừa ghi nhận sản lượng mới hoặc sửa dòng sản lượng của chính kỳ đó qua API thật.
/// - Vừa điều chỉnh sản lượng sau khóa kỳ (UC-46) vừa lập Bảng thanh toán (UC-38) trên cùng kỳ đó.
/// - Nhiều yêu cầu xác nhận bản kê sản lượng đồng thời trên Cổng khách hàng với cùng <c>Idempotency-Key</c>.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProductionConcurrencyTests(ApiFactory api)
{
    private const string PortalPassword = "KhachHang@123";
    private static long _taxSeq = (DateTimeOffset.UtcNow.Ticks + 410_000) % 1_000_000_000;

    private sealed record SeededPeriodFixture(
        Guid CustomerId,
        string CustomerTaxCode,
        Guid ContractId,
        string ContractCode,
        Guid ServiceId,
        Guid PeriodId,
        Guid VolumeId,
        string DocumentNumber);

    private sealed record PortalRegisterResponse(Guid Id, string Status, bool EmailSent, string? ActivationUrl);

    [Fact]
    public async Task Concurrent_lock_requests_on_same_period_allow_exactly_one_winner_and_reject_others_with_conflict()
    {
        var fx = await SeedPeriodAsync("Kỳ 04/2027 Khóa đồng thời", isLocked: false);
        var clients = Enumerable.Range(0, 5)
            .Select(i => api.CreateClientAs(i % 2 == 0 ? IdentitySeed.Users.QuangHuy.Id : IdentitySeed.Users.Admin.Id))
            .ToArray();

        try
        {
            var statuses = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/production-periods/{fx.PeriodId}/lock");
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            });

            Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
            Assert.Equal(4, statuses.Count(s => s == HttpStatusCode.Conflict));
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var period = await db.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == fx.PeriodId);
        Assert.True(period.IsLocked);
        Assert.NotNull(period.LockedAt);
        Assert.NotNull(period.LockedBy);

        var auditCount = await db.Set<SystemAuditLog>().AsNoTracking()
            .CountAsync(a => a.EntityId == fx.PeriodId && a.Action == "LockProductionPeriod");
        Assert.Equal(1, auditCount);

        var outboxCount = await db.Set<OutboxEvent>().AsNoTracking()
            .CountAsync(o => o.RelatedEntityId == fx.PeriodId && o.EventType == "ProductionPeriodLocked");
        Assert.Equal(1, outboxCount);
    }

    [Fact]
    public async Task Concurrent_lock_requests_with_same_idempotency_key_replay_cleanly_without_duplicate_side_effects()
    {
        var fx = await SeedPeriodAsync("Kỳ 04/2027 Idempotent Lock", isLocked: false);
        var sharedKey = Guid.NewGuid().ToString();
        var clients = Enumerable.Range(0, 4)
            .Select(_ => api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id))
            .ToArray();

        try
        {
            var statuses = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/production-periods/{fx.PeriodId}/lock");
                request.Headers.Add("Idempotency-Key", sharedKey);
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            });

            Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var auditCount = await db.Set<SystemAuditLog>().AsNoTracking()
            .CountAsync(a => a.EntityId == fx.PeriodId && a.Action == "LockProductionPeriod");
        Assert.Equal(1, auditCount);
    }

    [Fact]
    public async Task Concurrent_lock_period_and_record_new_volume_serialize_cleanly_without_inconsistent_state()
    {
        for (var round = 0; round < 3; round++)
        {
            var fx = await SeedPeriodAsync($"Kỳ 05/2027 Đua khóa và thêm dòng #{round}", isLocked: false);

            using var managerClient = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
            using var staffClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

            using var lockMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/production-periods/{fx.PeriodId}/lock");
            lockMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

            using var recordForm = new MultipartFormDataContent
            {
                { new StringContent(fx.ContractId.ToString()), "contractId" },
                { new StringContent("2027-03-01"), "periodStart" },
                { new StringContent("2027-03-31"), "periodEnd" },
                { new StringContent(fx.ServiceId.ToString()), "serviceId" },
                { new StringContent("2027-03-20"), "occurrenceDate" },
                { new StringContent("12.5"), "quantity" },
                { new StringContent($"BL-RACE-{round}"), "documentNumber" },
                { new StringContent("2027-03-20"), "documentDate" },
            };
            using var recordMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/production-volumes")
            {
                Content = recordForm,
            };
            recordMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

            var (lockStatus, recordStatus) = await ConcurrencyTestBarrier.RunPairAsync(
                async () =>
                {
                    using var res = await managerClient.SendAsync(lockMsg);
                    return res.StatusCode;
                },
                async () =>
                {
                    using var res = await staffClient.SendAsync(recordMsg);
                    return res.StatusCode;
                });

            await using var scope = api.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var period = await db.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == fx.PeriodId);
            var volumeCount = await db.Set<ProductionVolume>().AsNoTracking().CountAsync(v => v.PeriodId == fx.PeriodId);

            if (lockStatus == HttpStatusCode.OK)
            {
                Assert.Equal(HttpStatusCode.Conflict, recordStatus);
                Assert.True(period.IsLocked);
                Assert.Equal(ReconciliationStatuses.Agreed, period.ReconciliationStatus);
                Assert.Equal(1, volumeCount);
            }
            else
            {
                Assert.Equal(HttpStatusCode.Created, recordStatus);
                Assert.Equal(HttpStatusCode.Conflict, lockStatus);
                Assert.False(period.IsLocked);
                Assert.Equal(ReconciliationStatuses.PendingReReconciliation, period.ReconciliationStatus);
                Assert.Equal(2, volumeCount);
            }
        }
    }

    [Fact]
    public async Task Concurrent_lock_period_and_adjust_existing_volume_via_http_serialize_cleanly_without_lost_update()
    {
        for (var round = 0; round < 3; round++)
        {
            var fx = await SeedPeriodAsync($"Kỳ 06/2027 Đua khóa và sửa dòng #{round}", isLocked: false);

            using var managerClient = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
            using var staffClient = api.CreateClientAs(IdentitySeed.Users.MinhHoang.Id);

            using var lockMsg = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/production-periods/{fx.PeriodId}/lock");
            lockMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

            using var adjustForm = new MultipartFormDataContent
            {
                { new StringContent("40"), "quantity" },
                { new StringContent(fx.DocumentNumber), "documentNumber" },
                { new StringContent("2027-03-10"), "documentDate" },
                { new StringContent("Điều chỉnh sản lượng theo biên bản đối chiếu hiện trường."), "adjustmentReason" },
            };

            var (lockStatus, adjustStatus) = await ConcurrencyTestBarrier.RunPairAsync(
                async () =>
                {
                    using var res = await managerClient.SendAsync(lockMsg);
                    return res.StatusCode;
                },
                async () =>
                {
                    using var res = await staffClient.PutAsync($"/api/v1/production-volumes/{fx.VolumeId}", adjustForm);
                    return res.StatusCode;
                });

            await using var verifyScope = api.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var period = await verifyDb.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == fx.PeriodId);
            var volume = await verifyDb.Set<ProductionVolume>().AsNoTracking().SingleAsync(v => v.Id == fx.VolumeId);

            if (lockStatus == HttpStatusCode.OK)
            {
                // Khóa kỳ thắng trước -> PUT điều chỉnh sản lượng kỳ chưa khóa bắt buộc bị chặn 409 PeriodLocked.
                Assert.Equal(HttpStatusCode.Conflict, adjustStatus);
                Assert.True(period.IsLocked);
                Assert.Equal(ReconciliationStatuses.Agreed, period.ReconciliationStatus);
                Assert.Equal(15.5m, volume.Quantity);
                Assert.Null(volume.PreviousQuantity);
            }
            else
            {
                // PUT điều chỉnh thắng trước -> kỳ chuyển PendingReReconciliation -> Khóa kỳ bắt buộc bị chặn 409.
                Assert.Equal(HttpStatusCode.OK, adjustStatus);
                Assert.Equal(HttpStatusCode.Conflict, lockStatus);
                Assert.False(period.IsLocked);
                Assert.Equal(ReconciliationStatuses.PendingReReconciliation, period.ReconciliationStatus);
                Assert.Equal(40m, volume.Quantity);
                Assert.Equal(15.5m, volume.PreviousQuantity);
            }
        }
    }

    [Fact]
    public async Task Concurrent_adjust_locked_volume_and_create_payment_sheet_serialize_cleanly()
    {
        for (var round = 0; round < 3; round++)
        {
            var fx = await SeedPeriodAsync($"Kỳ 07/2027 Đua sửa kỳ đã khóa và lập bảng thanh toán #{round}", isLocked: true);

            using var managerClient = api.CreateClientAs(IdentitySeed.Users.QuangHuy.Id);
            using var accountantClient = api.CreateClientAs(IdentitySeed.Users.ThuHuong.Id);

            var adjustPayload = new AdjustLockedVolumeRequest(
                NewQuantity: 30m,
                Reason: "Điều chỉnh sản lượng sau khóa kỳ do kiểm đếm lại container.",
                ExpectedQuantity: 15.5m,
                AcknowledgePaymentSheets: false);

            var createSheetPayload = new PaymentSheetCalculationRequest(fx.CustomerId, fx.ContractId, fx.PeriodId);
            using var createSheetMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payment-sheets")
            {
                Content = JsonContent.Create(createSheetPayload),
            };
            createSheetMsg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

            var (adjustStatus, createSheetStatus) = await ConcurrencyTestBarrier.RunPairAsync(
                async () =>
                {
                    using var res = await managerClient.PutAsJsonAsync($"/api/v1/production-volumes/{fx.VolumeId}/adjust-locked", adjustPayload);
                    return res.StatusCode;
                },
                async () =>
                {
                    using var res = await accountantClient.SendAsync(createSheetMsg);
                    return res.StatusCode;
                });

            await using var verifyScope = api.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var period = await verifyDb.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == fx.PeriodId);
            var sheetCount = await verifyDb.Set<PaymentSheet>().AsNoTracking().CountAsync(ps => ps.PeriodId == fx.PeriodId);

            if (createSheetStatus == HttpStatusCode.Created)
            {
                // Lập Bảng thanh toán thắng trước -> UC-46 chưa xác nhận cảnh báo (AcknowledgePaymentSheets = false) phải nhận 409 PaymentSheetsAffected.
                Assert.Equal(HttpStatusCode.Conflict, adjustStatus);
                Assert.Equal(1, sheetCount);
                Assert.Equal(ReconciliationStatuses.Agreed, period.ReconciliationStatus);
            }
            else
            {
                // UC-46 điều chỉnh thắng trước -> kỳ chuyển PendingReReconciliation -> Lập Bảng thanh toán phải bị chặn 400 PAY-02.
                Assert.Equal(HttpStatusCode.OK, adjustStatus);
                Assert.Equal(HttpStatusCode.BadRequest, createSheetStatus);
                Assert.Equal(0, sheetCount);
                Assert.Equal(ReconciliationStatuses.PendingReReconciliation, period.ReconciliationStatus);
            }
        }
    }

    [Fact]
    public async Task Concurrent_customer_portal_period_confirmations_with_same_idempotency_key_replay_without_conflict()
    {
        var fx = await SeedPeriodAsync(
            "Kỳ 08/2027 Cổng KH xác nhận đồng thời",
            isLocked: false,
            reconciliationStatus: ReconciliationStatuses.PendingCustomerReconciliation);

        var accessToken = await CreateAndLoginPortalAccountAsync(fx.CustomerTaxCode);
        var sharedKey = Guid.NewGuid().ToString();
        var confirmInput = new ConfirmPortalDocumentRequest(
            ExpectedVersion: 1,
            ContentVersion: 1,
            Note: "Khách hàng đồng ý bảng kê sản lượng tháng 03/2027.");

        var clients = Enumerable.Range(0, 4).Select(_ =>
        {
            var client = api.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return client;
        }).ToArray();

        try
        {
            var outcomes = await ConcurrencyTestBarrier.RunSynchronizedAsync(clients, async client =>
            {
                using var msg = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"/api/v1/customer-portal/pending-documents/ProductionPeriod/{fx.PeriodId}/confirm")
                {
                    Content = JsonContent.Create(confirmInput),
                };
                msg.Headers.Add("Idempotency-Key", sharedKey);
                using var response = await client.SendAsync(msg);
                var body = await response.Content.ReadFromJsonAsync<ConfirmDocumentResponse>();
                return (response.StatusCode, Body: body);
            });

            Assert.All(outcomes, o =>
            {
                Assert.Equal(HttpStatusCode.OK, o.StatusCode);
                Assert.NotNull(o.Body);
                Assert.Equal(fx.PeriodId, o.Body!.DocumentId);
                Assert.Equal("Confirmed", o.Body.Result);
            });
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }

        await using var verifyScope = api.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var period = await verifyDb.Set<ProductionPeriod>().AsNoTracking().SingleAsync(p => p.Id == fx.PeriodId);
        Assert.Equal(ReconciliationStatuses.Agreed, period.ReconciliationStatus);

        var auditCount = await verifyDb.Set<SystemAuditLog>().AsNoTracking()
            .CountAsync(a => a.EntityId == fx.PeriodId && a.Action == "ConfirmDocument");
        Assert.Equal(1, auditCount);
    }

    private async Task<string> CreateAndLoginPortalAccountAsync(string taxCode)
    {
        using var client = api.CreateClient();
        var email = $"portal-conc-{Guid.NewGuid():N}@customer.example.com";
        using var registerRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts",
            new RegisterCustomerAccountInput(
                Email: email,
                Password: PortalPassword,
                ConfirmPassword: PortalPassword,
                CompanyName: "Công ty Khách hàng Kiểm thử Đồng Thời",
                TaxCode: taxCode,
                Phone: "0901234567",
                ContactName: "Nguyễn Văn Khách"));
        registerRes.EnsureSuccessStatusCode();
        var registered = (await registerRes.Content.ReadFromJsonAsync<PortalRegisterResponse>())!;

        const string marker = "token=";
        var idx = registered.ActivationUrl!.IndexOf(marker, StringComparison.Ordinal);
        var token = Uri.UnescapeDataString(registered.ActivationUrl[(idx + marker.Length)..]);

        using var activateRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/accounts/activate",
            new ActivateCustomerAccountRequest(token));
        activateRes.EnsureSuccessStatusCode();

        using var loginRes = await client.PostAsJsonAsync(
            "/api/v1/customer-portal/auth/login",
            new CustomerLoginRequest(email, PortalPassword));
        loginRes.EnsureSuccessStatusCode();
        var login = (await loginRes.Content.ReadFromJsonAsync<CustomerLoginResponse>())!;
        return login.AccessToken;
    }

    private async Task<SeededPeriodFixture> SeedPeriodAsync(
        string periodName,
        bool isLocked,
        string reconciliationStatus = ReconciliationStatuses.Agreed)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var taxCode = NextTaxCode();
        var token = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var unit = await db.Set<UnitOfMeasure>().FirstAsync();

        var tax = new TaxRate
        {
            Id = Guid.NewGuid(),
            Name = $"VAT8-CONC-{token}",
            Rate = 0.08m,
        };

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{token}",
            Name = $"Công ty Kiểm thử Đồng Thời {taxCode}",
            TaxCode = taxCode,
            Address = "Cảng Cát Lái, TP.HCM",
            Representative = "Nguyễn Văn Đại Diện",
            ContactPerson = "Trần Thị Liên Hệ",
            Phone = "0901234567",
            Email = $"conc-{token.ToLowerInvariant()}@customer.example.com",
            Status = CustomerStatus.Active,
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var service = new Service
        {
            Id = Guid.NewGuid(),
            Code = $"DV-CONC-{token}",
            Name = "Bốc xếp container 20 feet",
            ServiceGroupId = CatalogSeed.Groups[0].Id,
            UnitOfMeasureId = unit.Id,
            TaxRateId = tax.Id,
            Status = "Active",
        };

        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = $"HD-{token}",
            CustomerId = customer.Id,
            Name = $"Hợp đồng logistics {token}",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            Status = ContractStatus.Active,
            EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ExpiryDate = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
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
            EffectiveFrom = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            EffectiveTo = new DateTimeOffset(2027, 12, 31, 0, 0, 0, TimeSpan.Zero),
            Status = "Active",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };

        var priceLine = new PriceListLine
        {
            Id = Guid.NewGuid(),
            PriceListId = priceList.Id,
            ServiceId = service.Id,
            Unit = unit.Name,
            UnitPrice = 1_200_000m,
        };

        var period = new ProductionPeriod
        {
            Id = Guid.NewGuid(),
            ContractId = contract.Id,
            PeriodName = periodName,
            PeriodStart = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero),
            PeriodEnd = new DateTimeOffset(2027, 3, 31, 0, 0, 0, TimeSpan.Zero),
            IsLocked = isLocked,
            LockedBy = isLocked ? IdentitySeed.Users.QuangHuy.Id : null,
            LockedAt = isLocked ? DateTimeOffset.UtcNow : null,
            ReconciliationStatus = reconciliationStatus,
            ReconciliationSentAt = reconciliationStatus == ReconciliationStatuses.PendingCustomerReconciliation
                ? DateTimeOffset.UtcNow.AddHours(-1)
                : null,
            ReconciliationDueAt = reconciliationStatus == ReconciliationStatuses.PendingCustomerReconciliation
                ? DateTimeOffset.UtcNow.AddDays(5)
                : null,
            StatementVersion = 1,
        };

        var docNumber = $"BL-{token}";
        var volume = new ProductionVolume
        {
            Id = Guid.NewGuid(),
            PeriodId = period.Id,
            ServiceId = service.Id,
            OccurrenceDate = new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero),
            Quantity = 15.5m,
            Unit = unit.Name,
            DocumentNumber = docNumber,
            DocumentDate = new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero),
            CreatedBy = IdentitySeed.Users.MinhHoang.Id,
        };

        db.AddRange(tax, customer, service, contract, priceList, priceLine, period, volume);
        await db.SaveChangesAsync();

        return new SeededPeriodFixture(
            customer.Id,
            customer.TaxCode,
            contract.Id,
            contract.Code,
            service.Id,
            period.Id,
            volume.Id,
            docNumber);
    }

    private static string NextTaxCode()
    {
        var next = Interlocked.Increment(ref _taxSeq);
        return $"0{(next % 900_000_000L) + 100_000_000L:D9}";
    }
}
