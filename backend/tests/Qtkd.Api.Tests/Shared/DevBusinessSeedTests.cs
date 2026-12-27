using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.CustomerPortal;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;
using CustomerAuditLog = Qtkd.Api.Customers.AuditLog;

namespace Qtkd.Api.Tests.Shared;

/// <summary>
/// Kiểm thử tích hợp cho bộ seed dữ liệu nghiệp vụ toàn database ở môi trường Development (TASK-102, TASK-82, ADR 0017).
/// Dùng database PostgreSQL tạm riêng (tách khỏi <c>qtkd_test</c> của <see cref="ApiCollection"/>)
/// để kiểm tra luồng khởi động thật của <c>Program.cs</c> mà không ảnh hưởng các test chạy song song.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DevBusinessSeedTests(ApiFactory sharedTestApi) : IAsyncLifetime
{
    private readonly string _devSeedConnectionString = BuildIsolatedConnectionString("_dev_seed");
    private readonly string _partialSeedConnectionString = BuildIsolatedConnectionString("_partial_seed");
    private readonly string _nonDevConnectionString = BuildIsolatedConnectionString("_nondev_seed");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-dev-seed-tests-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await DropDatabaseIfExistsAsync(_devSeedConnectionString);
        await DropDatabaseIfExistsAsync(_partialSeedConnectionString);
        await DropDatabaseIfExistsAsync(_nonDevConnectionString);
    }

    public async Task DisposeAsync()
    {
        await DropDatabaseIfExistsAsync(_devSeedConnectionString);
        await DropDatabaseIfExistsAsync(_partialSeedConnectionString);
        await DropDatabaseIfExistsAsync(_nonDevConnectionString);
        if (Directory.Exists(_storageRoot))
        {
            try { Directory.Delete(_storageRoot, recursive: true); } catch { /* ignore best-effort cleanup */ }
        }
    }

    [Fact]
    public async Task Development_startup_seeds_full_database_consistently_and_idempotently()
    {
        await using var factory = CreateAppFactory("Development", _devSeedConnectionString);
        using var client = factory.CreateClient();

        TableCounts firstCounts;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

            // 0. Các bảng nền từ migration giữ nguyên
            Assert.True(await db.Set<DocumentType>().CountAsync() >= 4);
            Assert.True(await db.Set<WorkflowDefinition>().CountAsync() >= 4);
            Assert.True(await db.Set<WorkflowStep>().CountAsync() >= 5);

            // 1. Danh mục & Khách hàng
            Assert.Equal(10, await db.Set<UnitOfMeasure>().CountAsync());
            Assert.Equal(6, await db.Set<TaxRate>().CountAsync());
            var services = await db.Set<Service>().AsNoTracking().ToListAsync();
            Assert.Equal(14, services.Count);
            Assert.Equal(4, services.Select(s => s.ServiceGroupId).Distinct().Count());
            Assert.Contains(services, s => s.Status == "Active");
            Assert.Contains(services, s => s.Status == "Inactive");

            var customers = await db.Set<Customer>().AsNoTracking().ToListAsync();
            Assert.Equal(12, customers.Count);
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.TanCangId && c.Status == CustomerStatus.Active);
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.HaiAnId && c.Status == CustomerStatus.Active);
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.MeKongSuspendedId && c.Status == CustomerStatus.Suspended);
            Assert.All(customers, c =>
            {
                var errors = CustomerInputRules.Validate(new CreateCustomerInput(
                    c.Name, c.TaxCode, c.Address, c.Representative, c.Position, c.ContactPerson, c.Phone, c.Email));
                Assert.Empty(errors);
            });
            Assert.Equal(12, await db.Set<CustomerAuditLog>().CountAsync());

            var customerAccounts = await db.Set<CustomerAccount>().AsNoTracking().ToListAsync();
            Assert.Equal(10, customerAccounts.Count);
            Assert.Contains(customerAccounts, a => a.Status == CustomerAccountStatuses.Active);
            Assert.Contains(customerAccounts, a => a.Status == CustomerAccountStatuses.PendingVerification);
            Assert.Contains(customerAccounts, a => a.Status == CustomerAccountStatuses.Locked);

            var customerRequests = await db.Set<CustomerRequest>().AsNoTracking().ToListAsync();
            Assert.Equal(12, customerRequests.Count);
            Assert.Contains(customerRequests, r => r.RequestType == "ServiceRegistration");
            Assert.Contains(customerRequests, r => r.RequestType == "DocumentFeedback");
            Assert.Contains(customerRequests, r => r.RequestType == "ContractChange");

            // 2. Hợp đồng & Phụ lục: 22 bản ghi, đủ 8 trạng thái Hợp đồng + 4 Phụ lục + tệp PDF thật trên đĩa
            var contracts = await db.Set<Contract>().AsNoTracking().ToListAsync();
            Assert.Equal(22, contracts.Count);
            Assert.Equal(
                Enum.GetValues<ContractStatus>().OrderBy(s => s),
                contracts.Where(c => !c.IsAddendum).Select(c => c.Status).Distinct().OrderBy(s => s));
            Assert.Equal(4, contracts.Count(c => c.IsAddendum));
            Assert.All(contracts.Where(c => c.IsAddendum), c =>
            {
                var changeTypes = AddendumRules.ParseChangeTypes(c.ChangeTypes);
                Assert.NotEmpty(changeTypes);
                Assert.All(changeTypes, t => Assert.Contains(t, ContractRules.AddendumChangeTypes));
            });
            Assert.All(contracts, c =>
            {
                var file = Assert.Single(StoredAttachments.FromJson(c.Attachments));
                using var stream = storage.OpenRead(file.StoragePath);
                Assert.NotNull(stream);
            });
            Assert.Equal(34, await db.Set<ContractService>().CountAsync());

            // 3. Bảng giá: 16 bản ghi phủ đủ 8/8 trạng thái theo ADR 0012
            var priceLists = await db.Set<PriceList>().AsNoTracking().ToListAsync();
            Assert.Equal(16, priceLists.Count);
            var expectedPriceStatuses = new[] { "Active", "Approved", "Draft", "PendingApproval", "RevisionRequested", "Rejected", "Superseded", "Expired" };
            foreach (var status in expectedPriceStatuses)
            {
                Assert.Contains(priceLists, p => p.Status == status);
            }
            Assert.All(priceLists, p => Assert.NotNull(p.ContractId));
            Assert.True(await db.Set<PriceListLine>().CountAsync() >= 40);

            // 4. Phê duyệt: 33 lượt duyệt khớp Hợp đồng, Phụ lục, Bảng giá, Bảng thanh toán
            Assert.Equal(33, await db.Set<ApprovalInstance>().CountAsync());
            Assert.True(await db.Set<ApprovalInstanceStep>().CountAsync() >= 48);
            Assert.True(await db.Set<ApprovalStepApprover>().CountAsync() >= 55);

            // 5. Sản lượng, Thanh toán, Công nợ & Hạ tầng
            var periods = await db.Set<ProductionPeriod>().AsNoTracking().ToListAsync();
            Assert.Equal(12, periods.Count);
            Assert.All(periods, p => Assert.DoesNotContain(periods, other =>
                other.Id != p.Id && other.ContractId == p.ContractId
                && other.PeriodStart <= p.PeriodEnd && other.PeriodEnd >= p.PeriodStart));
            Assert.Equal(42, await db.Set<ProductionVolume>().CountAsync());
            Assert.DoesNotContain(periods, p => p.ReconciliationStatus == "Reconciled");

            var sheets = await db.Set<PaymentSheet>().AsNoTracking().ToListAsync();
            var sheetLines = await db.Set<PaymentSheetLine>().AsNoTracking().ToListAsync();
            Assert.Equal(11, sheets.Count);
            Assert.Contains(sheets, s => s.Status == "CustomerAgreed");
            Assert.Equal(33, sheetLines.Count);
            var usedPeriodIds = sheets.Where(s => !s.IsAdjustment).Select(s => s.PeriodId).ToHashSet();
            Assert.Contains(periods, p => p.IsLocked && p.ReconciliationStatus == "Agreed" && !usedPeriodIds.Contains(p.Id));
            Assert.All(sheets, s =>
            {
                var lines = sheetLines.Where(l => l.PaymentSheetId == s.Id).ToList();
                Assert.NotEmpty(lines);
                Assert.Equal(lines.Sum(l => l.LineTotal), s.Subtotal);
                Assert.Equal(lines.Sum(l => l.TaxAmount), s.TotalTax);
                Assert.Equal(s.Subtotal + s.TotalTax, s.GrandTotal);
            });

            var receivables = await db.Set<Receivable>().AsNoTracking().ToListAsync();
            Assert.Equal(7, receivables.Count);
            foreach (var status in new[] { "Settled", "PartiallyPaid", "Outstanding", "Overdue" })
            {
                Assert.Contains(receivables, r => r.Status == status);
            }
            var sheetById = sheets.ToDictionary(s => s.Id);
            Assert.All(receivables, r =>
            {
                Assert.Equal(r.TotalAmount, r.PaidAmount + r.RemainingAmount);
                Assert.Equal("Published", sheetById[r.PaymentSheetId].Status);
            });

            var esignSessions = await db.Set<EsignSession>().AsNoTracking().ToListAsync();
            Assert.Equal(10, esignSessions.Count);
            Assert.Equal(
                EsignSessionStatuses.All.OrderBy(s => s),
                esignSessions.Select(s => s.Status).Distinct().OrderBy(s => s));
            var activeSessionGroups = esignSessions
                .Where(s => EsignSessionStatuses.ActiveStatuses.Contains(s.Status))
                .GroupBy(s => (s.DocumentType, s.DocumentId));
            Assert.All(activeSessionGroups, g => Assert.Single(g));

            // Lượt ký Khách hàng phải khớp email CustomerAccount (portal@...) để Cổng khách hàng hiển thị hồ sơ chờ ký
            var jsonOpts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var tanCangSigning = Assert.Single(esignSessions, s => s.Id == EsignDevSeed.SigningSessionId);
            var tanCangRounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(tanCangSigning.SignRounds, jsonOpts);
            Assert.Equal("portal@tancang-demo.vn", tanCangRounds![1].SignerEmail);
            var transimexSigning = Assert.Single(esignSessions, s => s.Id == EsignDevSeed.SigningContract3ApprovedSessionId);
            var transimexRounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(transimexSigning.SignRounds, jsonOpts);
            Assert.Equal("portal@transimex-demo.vn", transimexRounds![1].SignerEmail);

            Assert.Equal(24, await db.Set<Notification>().CountAsync());
            Assert.Equal(10, await db.Set<OutboxEvent>().CountAsync());
            Assert.Equal(0, await db.Set<UserSession>().CountAsync());
            Assert.True(await db.Set<SystemAuditLog>().CountAsync() > 0);

            // 6. Tác vụ nền chuyển trạng thái theo ngày chạy không làm lệch trạng thái đã seed
            var now = DateTimeOffset.UtcNow;
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ContractLifecycle>().RunAsync(now, default));
            var priceListOps = scope.ServiceProvider.GetRequiredService<PriceListOperations>();
            Assert.Equal(0, await priceListOps.ActivateDuePriceListsAsync(now, default));
            Assert.Equal(0, await priceListOps.ExpireDuePriceListsAsync(now, default));

            firstCounts = await SnapshotCountsAsync(db);
        }

        // 7. Kiểm tra luồng API thực tế trên dữ liệu seed:
        // - Pháp chế và Ban Giám đốc đều thấy hồ sơ chờ duyệt trong hộp thư
        using (var legalClient = factory.CreateClientAs(IdentitySeed.Users.QuocMinh.Id))
        {
            var pendingResp = await legalClient.GetAsync("/api/v1/approvals/pending");
            Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
            var pendingItems = await pendingResp.Content.ReadFromJsonAsync<List<PendingApprovalItem>>();
            Assert.NotNull(pendingItems);
            Assert.Contains(pendingItems, i => i.DocumentId == ContractDevSeed.PendingApprovalContractId);
            Assert.Contains(pendingItems, i => i.DocumentId == ContractDevSeed.PendingLegalContract2Id);

            // - Phụ lục HD-2025-0006-PL02 đánh dấu đúng phần thay đổi so với Hợp đồng gốc (UC-27)
            var addendumItem = Assert.Single(pendingItems, i => i.DocumentId == ContractDevSeed.PendingAddendumId);
            var addendumDetail = await legalClient.GetFromJsonAsync<ApprovalInstanceDetail>($"/api/v1/approvals/{addendumItem.InstanceId}");
            Assert.NotNull(addendumDetail?.Comparison);
            Assert.Equal(
                ["Thời hạn", "Điều khoản thanh toán"],
                addendumDetail.Comparison.Rows.Where(r => r.IsChanged).Select(r => r.Label));
            var activeAddendum = Assert.Single(addendumDetail.Comparison.RelatedItems);
            Assert.Equal("HD-2025-0006-PL01", activeAddendum.Label);
            Assert.EndsWith("Đơn giá, Bổ sung dịch vụ", activeAddendum.Value);
        }

        using (var directorClient = factory.CreateClientAs(IdentitySeed.Users.DucHung.Id))
        {
            var pendingResp = await directorClient.GetAsync("/api/v1/approvals/pending");
            Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
            var pendingItems = await pendingResp.Content.ReadFromJsonAsync<List<PendingApprovalItem>>();
            Assert.NotNull(pendingItems);
            Assert.Contains(pendingItems, i => i.DocumentId == ContractDevSeed.PendingDirectorContractId);
            Assert.Contains(pendingItems, i => i.DocumentId == PricingDevSeed.PendingPriceList1Id);
        }

        // - Đăng nhập Cổng khách hàng bằng mật khẩu chung Khachhang@123
        var portalLoginResp = await client.PostAsJsonAsync("/api/v1/customer-portal/auth/login", new
        {
            email = "portal@tancang-demo.vn",
            password = CustomerPortalDevSeed.DefaultPassword,
        });
        Assert.Equal(HttpStatusCode.OK, portalLoginResp.StatusCode);

        // - Xuất PDF Bảng giá Active thành công
        using var salesClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var pdfResp = await salesClient.GetAsync($"/api/v1/pricelists/{PricingDevSeed.ActivePriceListId}/export-pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);

        // 8. Idempotent: chạy lại runner lẫn khởi động lại ứng dụng không sinh thêm bản ghi trùng
        using (var scope = factory.Services.CreateScope())
        {
            var dbBefore = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var countsBeforeRerun = await SnapshotCountsAsync(dbBefore);

            var ran = await scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>().RunAsync();
            Assert.True(ran);

            var countsAfterDirectRerun = await SnapshotCountsAsync(dbBefore);
            Assert.Equal(countsBeforeRerun, countsAfterDirectRerun);
        }

        await using (var secondStartup = CreateAppFactory("Development", _devSeedConnectionString))
        {
            _ = secondStartup.CreateClient();
            using var scope = secondStartup.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var countsAfterRestart = await SnapshotCountsAsync(db);
            // Bỏ qua UserSessions (vừa login portal ở trên) và SystemAuditLogs (ExportPriceListPdf + Login)
            Assert.Equal(
                firstCounts with { SystemAuditLogs = countsAfterRestart.SystemAuditLogs, UserSessions = countsAfterRestart.UserSessions },
                countsAfterRestart);
        }

        // 9. Tạo mới Khách hàng và Yêu cầu công khai sau khi seed không bị trùng mã
        var createCustomerResp = await salesClient.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Công ty TNHH Tiếp vận Á Châu",
            taxCode = "0319988776",
            address = "Số 10 Trường Sơn, Quận Tân Bình, TP. Hồ Chí Minh",
            representative = "Lê Văn Kiên",
            contactPerson = "Nguyễn Thảo Vy",
            phone = "0909887766",
            email = "vy.nguyen@achau-demo.vn",
        });
        Assert.Equal(HttpStatusCode.Created, createCustomerResp.StatusCode);

        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var registerReqResp = await client.PostAsJsonAsync("/api/v1/service-registrations", new
        {
            companyName = "Công ty TNHH Logistics Bình Minh",
            taxCode = "0319977665",
            address = "Số 25 Điện Biên Phủ, Quận Bình Thạnh, TP. Hồ Chí Minh",
            representative = "Nguyễn Minh Đức",
            contactName = "Trần Bảo Châu",
            contactPhone = "0909776655",
            contactEmail = "chau.tran@binhminh-demo.vn",
            serviceNeeds = "Đăng ký dịch vụ lưu bãi container 20ft và vận chuyển ICD.",
        });
        Assert.Equal(HttpStatusCode.Created, registerReqResp.StatusCode);
    }

    [Fact]
    public async Task Seed_skips_tables_that_already_have_data_and_prevents_fk_errors_on_partial_db()
    {
        // Chuẩn bị DB chỉ áp migration, sau đó chèn sẵn 1 Khách hàng tự tạo và 1 Đơn vị tính tự tạo (không thuộc bộ seed)
        var setupOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_partialSeedConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        var manualCustomerId = Guid.NewGuid();
        var manualUnitId = Guid.NewGuid();
        await using (var setupDb = new AppDbContext(setupOptions))
        {
            await setupDb.Database.MigrateAsync();
            setupDb.Add(new Customer
            {
                Id = manualCustomerId,
                Code = "KH-2026-9999",
                Name = "Công ty Tự Nhập Demo",
                TaxCode = "0319000999",
                Address = "Số 1 Đồng Khởi, Quận 1, TP. Hồ Chí Minh",
                Representative = "Nguyễn Tự Tạo",
                ContactPerson = "Lê Liên Hệ",
                Phone = "0909000999",
                Email = "manual@demo.vn",
                Status = CustomerStatus.Active,
                CreatedBy = IdentitySeed.Users.MinhAnh.Id,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            setupDb.Add(new UnitOfMeasure
            {
                Id = manualUnitId,
                Name = "Đơn vị tự tạo",
                Description = "Kiểm tra bỏ qua bảng đã có dữ liệu",
            });
            await setupDb.SaveChangesAsync();
        }

        // Khởi động app ở Development: không ném lỗi FK, bỏ qua bảng đã có dữ liệu và bỏ qua an toàn bảng con thiếu cha
        await using var factory = CreateAppFactory("Development", _partialSeedConnectionString);
        using var client = factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // 1. Hai bảng đã có dữ liệu tự tạo giữ nguyên đúng 1 bản ghi, không bị chèn thêm dữ liệu seed
        var customer = Assert.Single(await db.Set<Customer>().AsNoTracking().ToListAsync());
        Assert.Equal(manualCustomerId, customer.Id);

        var unit = Assert.Single(await db.Set<UnitOfMeasure>().AsNoTracking().ToListAsync());
        Assert.Equal(manualUnitId, unit.Id);

        // 2. Các bảng con phụ thuộc vào Id seed của customers/units_of_measure bị bỏ qua an toàn, không lỗi FK
        Assert.Equal(0, await db.Set<CustomerAuditLog>().CountAsync());
        Assert.Equal(0, await db.Set<Service>().CountAsync());
        Assert.Equal(0, await db.Set<Contract>().CountAsync());
        Assert.Equal(0, await db.Set<ContractService>().CountAsync());
        Assert.Equal(0, await db.Set<PriceList>().CountAsync());
        Assert.Equal(0, await db.Set<PriceListLine>().CountAsync());
        Assert.Equal(0, await db.Set<ApprovalInstance>().CountAsync());
        Assert.Equal(0, await db.Set<ProductionPeriod>().CountAsync());
        Assert.Equal(0, await db.Set<ProductionVolume>().CountAsync());
        Assert.Equal(0, await db.Set<PaymentSheet>().CountAsync());
        Assert.Equal(0, await db.Set<PaymentSheetLine>().CountAsync());
        Assert.Equal(0, await db.Set<Receivable>().CountAsync());
        Assert.Equal(0, await db.Set<EsignSession>().CountAsync());

        // 3. Các bảng độc lập hoặc bản ghi không cần cha bị thiếu vẫn được seed bình thường
        Assert.Equal(6, await db.Set<TaxRate>().CountAsync());
        Assert.Equal(2, await db.Set<CustomerAccount>().CountAsync()); // 2 tài khoản PendingVerification (CustomerId = null)
        Assert.Equal(4, await db.Set<CustomerRequest>().CountAsync()); // 4 yêu cầu ServiceRegistration công khai
        Assert.Equal(16, await db.Set<Notification>().CountAsync());   // 16 thông báo nội bộ (RecipientCustomerAccountId = null)
    }

    [Fact]
    public async Task Seed_does_not_run_in_test_production_or_when_disabled_in_development()
    {
        // 1. Bộ test tích hợp mặc định (ApiFactory) không chứa dữ liệu nghiệp vụ seed
        using (var testScope = sharedTestApi.Services.CreateScope())
        {
            var testDb = testScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await testDb.Set<Customer>().AnyAsync(c => c.Id == CustomerDevSeed.TanCangId));
            Assert.False(await testDb.Set<Contract>().AnyAsync(c => ContractDevSeed.AllIds.Contains(c.Id)));
            Assert.False(await testDb.Set<PriceList>().AnyAsync(p => PricingDevSeed.AllPriceListIds.Contains(p.Id)));
            Assert.False(await testDb.Set<ProductionPeriod>().AnyAsync(p => OperationsDevSeed.AllPeriodIds.Contains(p.Id)));
            Assert.False(await testDb.Set<PaymentSheet>().AnyAsync(p => BillingDevSeed.AllSheetIds.Contains(p.Id)));
            Assert.False(await testDb.Set<EsignSession>().AnyAsync(s => EsignDevSeed.AllSessionIds.Contains(s.Id)));
        }

        // Chuẩn bị sẵn schema trắng (chỉ áp migration, không chạy seed)
        var migrateOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_nonDevConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var setupDb = new AppDbContext(migrateOptions))
        {
            await setupDb.Database.MigrateAsync();
        }

        // 2. Môi trường Testing: bỏ qua
        await using (var testingFactory = CreateAppFactory("Testing", _nonDevConnectionString))
        {
            _ = testingFactory.CreateClient();
            using var scope = testingFactory.Services.CreateScope();
            Assert.False(await scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>().RunAsync());
            await AssertBusinessTablesEmptyAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }

        // 3. Môi trường Production: bỏ qua
        await using (var prodFactory = CreateAppFactory("Production", _nonDevConnectionString))
        {
            _ = prodFactory.CreateClient();
            using var scope = prodFactory.Services.CreateScope();
            Assert.False(await scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>().RunAsync());
            await AssertBusinessTablesEmptyAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }

        // 4. Môi trường Development nhưng tắt cờ Seed:BusinessDataEnabled=false: bỏ qua
        await using (var disabledDevFactory = CreateAppFactory("Development", _nonDevConnectionString, seedEnabled: false))
        {
            _ = disabledDevFactory.CreateClient();
            using var scope = disabledDevFactory.Services.CreateScope();
            Assert.False(await scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>().RunAsync());
            await AssertBusinessTablesEmptyAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }
    }

    private static async Task AssertBusinessTablesEmptyAsync(AppDbContext db)
    {
        Assert.Equal(0, await db.Set<Customer>().CountAsync());
        Assert.Equal(0, await db.Set<CustomerAccount>().CountAsync());
        Assert.Equal(0, await db.Set<CustomerRequest>().CountAsync());
        Assert.Equal(0, await db.Set<Contract>().CountAsync());
        Assert.Equal(0, await db.Set<PriceList>().CountAsync());
        Assert.Equal(0, await db.Set<ProductionPeriod>().CountAsync());
        Assert.Equal(0, await db.Set<PaymentSheet>().CountAsync());
        Assert.Equal(0, await db.Set<Receivable>().CountAsync());
        Assert.Equal(0, await db.Set<EsignSession>().CountAsync());
        Assert.Equal(0, await db.Set<Notification>().CountAsync());
        Assert.Equal(0, await db.Set<OutboxEvent>().CountAsync());
    }

    private WebApplicationFactory<Program> CreateAppFactory(
        string environmentName,
        string connectionString,
        bool? seedEnabled = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environmentName);
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Jwt:Key", TestAuth.JwtKey);
            builder.UseSetting("Storage:RootPath", _storageRoot);
            builder.UseSetting("Pricing:ActivationJobEnabled", "false");
            builder.UseSetting("Contracts:LifecycleJobEnabled", "false");
            builder.UseSetting("Outbox:WorkerEnabled", "false");
            if (seedEnabled is not null)
            {
                builder.UseSetting(DevBusinessSeedRunner.EnabledConfigKey, seedEnabled.Value.ToString());
            }
        });

    private static string BuildIsolatedConnectionString(string suffix)
    {
        DotNetEnv.Env.NoClobber().TraversePath().Load();
        var baseConnection = Environment.GetEnvironmentVariable("ConnectionStrings__Test")
            ?? throw new InvalidOperationException("Thiếu biến môi trường ConnectionStrings__Test.");
        var csb = new NpgsqlConnectionStringBuilder(baseConnection);
        csb.Database = (csb.Database ?? "qtkd_test") + suffix;
        return csb.ConnectionString;
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString)
    {
        await using (var poolConn = new NpgsqlConnection(connectionString))
        {
            NpgsqlConnection.ClearPool(poolConn);
        }

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
        await using var db = new AppDbContext(options);
        try
        {
            await db.Database.EnsureDeletedAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InvalidCatalogName)
        {
        }
    }

    private static async Task<TableCounts> SnapshotCountsAsync(AppDbContext db) => new(
        DocumentTypes: await db.Set<DocumentType>().CountAsync(),
        WorkflowDefinitions: await db.Set<WorkflowDefinition>().CountAsync(),
        WorkflowSteps: await db.Set<WorkflowStep>().CountAsync(),
        Customers: await db.Set<Customer>().CountAsync(),
        CustomerAuditLogs: await db.Set<CustomerAuditLog>().CountAsync(),
        CustomerAccounts: await db.Set<CustomerAccount>().CountAsync(),
        CustomerRequests: await db.Set<CustomerRequest>().CountAsync(),
        Units: await db.Set<UnitOfMeasure>().CountAsync(),
        TaxRates: await db.Set<TaxRate>().CountAsync(),
        Services: await db.Set<Service>().CountAsync(),
        Contracts: await db.Set<Contract>().CountAsync(),
        ContractServices: await db.Set<ContractService>().CountAsync(),
        PriceLists: await db.Set<PriceList>().CountAsync(),
        PriceListLines: await db.Set<PriceListLine>().CountAsync(),
        ApprovalInstances: await db.Set<ApprovalInstance>().CountAsync(),
        ApprovalSteps: await db.Set<ApprovalInstanceStep>().CountAsync(),
        ApprovalApprovers: await db.Set<ApprovalStepApprover>().CountAsync(),
        ProductionPeriods: await db.Set<ProductionPeriod>().CountAsync(),
        ProductionVolumes: await db.Set<ProductionVolume>().CountAsync(),
        PaymentSheets: await db.Set<PaymentSheet>().CountAsync(),
        PaymentSheetLines: await db.Set<PaymentSheetLine>().CountAsync(),
        Receivables: await db.Set<Receivable>().CountAsync(),
        EsignSessions: await db.Set<EsignSession>().CountAsync(),
        Notifications: await db.Set<Notification>().CountAsync(),
        OutboxEvents: await db.Set<OutboxEvent>().CountAsync(),
        UserSessions: await db.Set<UserSession>().CountAsync(),
        SystemAuditLogs: await db.Set<SystemAuditLog>().CountAsync());

    private sealed record TableCounts(
        int DocumentTypes,
        int WorkflowDefinitions,
        int WorkflowSteps,
        int Customers,
        int CustomerAuditLogs,
        int CustomerAccounts,
        int CustomerRequests,
        int Units,
        int TaxRates,
        int Services,
        int Contracts,
        int ContractServices,
        int PriceLists,
        int PriceListLines,
        int ApprovalInstances,
        int ApprovalSteps,
        int ApprovalApprovers,
        int ProductionPeriods,
        int ProductionVolumes,
        int PaymentSheets,
        int PaymentSheetLines,
        int Receivables,
        int EsignSessions,
        int Notifications,
        int OutboxEvents,
        int UserSessions,
        int SystemAuditLogs);
}
