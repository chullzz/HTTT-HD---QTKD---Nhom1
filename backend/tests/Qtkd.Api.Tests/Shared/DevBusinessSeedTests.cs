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
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;
using CustomerAuditLog = Qtkd.Api.Customers.AuditLog;

namespace Qtkd.Api.Tests.Shared;

/// <summary>
/// Kiểm thử tích hợp cho bộ seed dữ liệu nghiệp vụ dùng chung (TASK-102, ADR 0017).
/// Dùng database PostgreSQL tạm riêng (tách khỏi <c>qtkd_test</c> của <see cref="ApiCollection"/>)
/// để kiểm tra luồng khởi động thật của <c>Program.cs</c> mà không ảnh hưởng các test chạy song song.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DevBusinessSeedTests(ApiFactory sharedTestApi) : IAsyncLifetime
{
    private readonly string _devSeedConnectionString = BuildIsolatedConnectionString("_dev_seed");
    private readonly string _nonDevConnectionString = BuildIsolatedConnectionString("_nondev_seed");
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "qtkd-dev-seed-tests-" + Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        await DropDatabaseIfExistsAsync(_devSeedConnectionString);
        await DropDatabaseIfExistsAsync(_nonDevConnectionString);
    }

    public async Task DisposeAsync()
    {
        await DropDatabaseIfExistsAsync(_devSeedConnectionString);
        await DropDatabaseIfExistsAsync(_nonDevConnectionString);
        if (Directory.Exists(_storageRoot))
        {
            try { Directory.Delete(_storageRoot, recursive: true); } catch { /* ignore best-effort cleanup */ }
        }
    }

    [Fact]
    public async Task Development_startup_seeds_customers_all_contract_statuses_and_approved_price_lists_idempotently()
    {
        await using var factory = CreateAppFactory("Development", _devSeedConnectionString);
        using var client = factory.CreateClient();

        TableCounts firstCounts;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();

            // 0. Loại hồ sơ và Quy trình phê duyệt chuẩn: Hợp đồng, Bảng giá và Phụ lục hợp đồng (ADR 0014, TASK-52)
            var documentTypes = await db.Set<DocumentType>().AsNoTracking().ToListAsync();
            Assert.Contains(documentTypes, d => d.Id == DocumentTypeSeed.Contract.Id && d.Code == ApprovalSeed.ContractDocumentType);
            Assert.Contains(documentTypes, d => d.Id == DocumentTypeSeed.PriceList.Id && d.Code == ApprovalSeed.PriceListDocumentType);
            var addendumDocType = Assert.Single(documentTypes, d => d.Id == DocumentTypeSeed.Addendum.Id);
            Assert.Equal(ApprovalSeed.AddendumDocumentType, addendumDocType.Code);
            Assert.Equal("Phụ lục hợp đồng", addendumDocType.Name);
            Assert.Equal("PL", addendumDocType.NumberPrefix);
            Assert.Equal(RejectionBehavior.Terminate, addendumDocType.RejectionBehavior);

            var addendumWorkflow = await db.Set<WorkflowDefinition>().AsNoTracking()
                .Include(w => w.Steps)
                .SingleAsync(w => w.Id == ApprovalSeed.AddendumDefinitionId);
            Assert.Equal(ApprovalSeed.AddendumDocumentType, addendumWorkflow.DocumentType);
            Assert.Equal(WorkflowDefinitionStatus.Active, addendumWorkflow.Status);
            Assert.Equal(
                new[] { IdentitySeed.Roles.NhanVienPhapChe.Code, IdentitySeed.Roles.GiamDoc.Code },
                addendumWorkflow.Steps.OrderBy(s => s.OrderNo).Select(s => s.ApproverRoleCode));

            // 1. Khách hàng: đủ Đang hoạt động và Tạm ngưng, dữ liệu qua kiểm tra định dạng chuẩn và có nhật ký tạo
            var customers = await db.Set<Customer>().AsNoTracking().ToListAsync();
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.TanCangId && c.Status == CustomerStatus.Active);
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.HaiAnId && c.Status == CustomerStatus.Active);
            Assert.Contains(customers, c => c.Id == CustomerDevSeed.MeKongSuspendedId && c.Status == CustomerStatus.Suspended);
            Assert.All(customers, c =>
            {
                var errors = CustomerInputRules.Validate(new CreateCustomerInput(
                    c.Name, c.TaxCode, c.Address, c.Representative, c.Position, c.ContactPerson, c.Phone, c.Email));
                Assert.Empty(errors);
            });
            Assert.Equal(3, await db.Set<CustomerAuditLog>().CountAsync(a =>
                a.CustomerId == CustomerDevSeed.TanCangId
                || a.CustomerId == CustomerDevSeed.HaiAnId
                || a.CustomerId == CustomerDevSeed.MeKongSuspendedId));

            // 2. Hợp đồng: phủ đủ cả 8 trạng thái theo ADR 0003 (có Đang hiệu lực / Active)
            var contracts = await db.Set<Contract>().AsNoTracking()
                .Where(c => ContractDevSeed.AllIds.Contains(c.Id))
                .ToListAsync();
            Assert.Equal(8, contracts.Count);
            Assert.Equal(
                Enum.GetValues<ContractStatus>().OrderBy(s => s),
                contracts.Select(c => c.Status).Distinct().OrderBy(s => s));

            var activeContract = Assert.Single(contracts, c => c.Id == ContractDevSeed.ActiveContractId);
            Assert.Equal(ContractStatus.Active, activeContract.Status);
            Assert.True(activeContract.EffectiveDate <= DateTimeOffset.UtcNow);
            Assert.True(activeContract.ExpiryDate >= DateTimeOffset.UtcNow);

            var approvedContract = Assert.Single(contracts, c => c.Id == ContractDevSeed.ApprovedContractId);
            Assert.Equal(ContractStatus.Approved, approvedContract.Status);
            Assert.True(approvedContract.EffectiveDate > DateTimeOffset.UtcNow);

            // Mọi Hợp đồng mẫu đều có tệp PDF đính kèm tồn tại thật trên đĩa
            Assert.All(contracts, c =>
            {
                var file = Assert.Single(StoredAttachments.FromJson(c.Attachments));
                using var stream = storage.OpenRead(file.StoragePath);
                Assert.NotNull(stream);
            });

            // 3. Bảng giá đã duyệt: có bản Active (đang áp dụng trên Hợp đồng Hiệu lực) và bản Approved (chờ ngày hiệu lực)
            var activePriceList = await db.Set<PriceList>().AsNoTracking()
                .SingleAsync(p => p.Id == PricingDevSeed.ActivePriceListId);
            Assert.Equal("Active", activePriceList.Status);
            Assert.Equal(ContractDevSeed.ActiveContractId, activePriceList.ContractId);
            Assert.Equal(3, await db.Set<PriceListLine>().CountAsync(l => l.PriceListId == activePriceList.Id));

            var approvedPriceList = await db.Set<PriceList>().AsNoTracking()
                .SingleAsync(p => p.Id == PricingDevSeed.ApprovedPriceListId);
            Assert.Equal("Approved", approvedPriceList.Status);
            Assert.Equal(ContractDevSeed.ApprovedContractId, approvedPriceList.ContractId);
            Assert.Equal(2, await db.Set<PriceListLine>().CountAsync(l => l.PriceListId == approvedPriceList.Id));

            // 4. Phiên ký điện tử (TASK-62, ADR 0015): phủ đủ 5 trạng thái, luồng Ban Giám đốc -> Khách hàng,
            // tối đa 1 phiên đang hoạt động mỗi Hồ sơ, PDF tồn tại thật trên đĩa và có OutboxEvent mẫu tương ứng
            var esignSessions = await db.Set<EsignSession>().AsNoTracking()
                .Where(s => EsignDevSeed.AllSessionIds.Contains(s.Id))
                .ToListAsync();
            Assert.Equal(5, esignSessions.Count);
            Assert.Equal(
                EsignSessionStatuses.All.OrderBy(s => s),
                esignSessions.Select(s => s.Status).Distinct().OrderBy(s => s));

            var activeSessionGroups = esignSessions
                .Where(s => EsignSessionStatuses.ActiveStatuses.Contains(s.Status))
                .GroupBy(s => (s.DocumentType, s.DocumentId));
            Assert.All(activeSessionGroups, g => Assert.Single(g));

            var signingSession = Assert.Single(esignSessions, s => s.Id == EsignDevSeed.SigningSessionId);
            Assert.Equal(EsignSessionStatuses.Signing, signingSession.Status);
            Assert.Equal(EsignDevSeed.FailedSessionId, signingSession.PreviousSessionId);
            Assert.False(string.IsNullOrWhiteSpace(signingSession.ExternalTransactionId));

            var signedSession = Assert.Single(esignSessions, s => s.Id == EsignDevSeed.SignedSessionId);
            Assert.Equal(EsignSessionStatuses.Signed, signedSession.Status);
            Assert.Equal(EsignDevSeed.CancelledSessionId, signedSession.PreviousSessionId);

            var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            Assert.All(esignSessions, s =>
            {
                using var pdfStream = storage.OpenRead(s.PdfFilePath);
                Assert.NotNull(pdfStream);
                Assert.Equal(64, s.PdfHash.Length);

                var rounds = JsonSerializer.Deserialize<List<EsignSignRoundItem>>(s.SignRounds, jsonOptions);
                Assert.NotNull(rounds);
                Assert.Equal(2, rounds.Count);
                Assert.Equal(EsignSignerParties.Director, rounds[0].Party);
                Assert.Equal(EsignSignerParties.Customer, rounds[1].Party);
            });

            var outboxEvents = await db.Set<OutboxEvent>().AsNoTracking()
                .Where(e => EsignDevSeed.AllOutboxEventIds.Contains(e.Id))
                .ToListAsync();
            Assert.Equal(3, outboxEvents.Count);
            Assert.Contains(outboxEvents, e => e.Id == EsignDevSeed.PendingCreateOutboxEventId && e.Status == OutboxEventStatuses.Pending);
            Assert.Contains(outboxEvents, e => e.Id == EsignDevSeed.FailedCreateOutboxEventId && e.Status == OutboxEventStatuses.Failed && e.RetryCount == 3);
            Assert.Contains(outboxEvents, e => e.Id == EsignDevSeed.ProcessedCreateOutboxEventId && e.Status == OutboxEventStatuses.Processed);

            // 5. Tác vụ nền chuyển trạng thái theo ngày chạy tại thời điểm hiện tại không làm lệch các trạng thái đã seed
            var now = DateTimeOffset.UtcNow;
            var contractLifecycle = scope.ServiceProvider.GetRequiredService<ContractLifecycle>();
            var priceListOps = scope.ServiceProvider.GetRequiredService<PriceListOperations>();
            Assert.Equal(0, await contractLifecycle.RunAsync(now, default));
            Assert.Equal(0, await priceListOps.ActivateDuePriceListsAsync(now, default));
            Assert.Equal(0, await priceListOps.ExpireDuePriceListsAsync(now, default));

            firstCounts = await SnapshotCountsAsync(db);
        }

        // 5. Nghiệm thu luồng API thực tế trên dữ liệu seed:
        // - Pháp chế thấy ngay Hợp đồng Chờ duyệt trong hộp thư
        // - Xuất PDF Bảng giá Đang áp dụng thành công
        // - Tạo mới Khách hàng không đụng mã với dữ liệu seed
        using (var legalClient = factory.CreateClientAs(IdentitySeed.Users.QuocMinh.Id))
        {
            var pendingResp = await legalClient.GetAsync("/api/v1/approvals/pending");
            Assert.Equal(HttpStatusCode.OK, pendingResp.StatusCode);
            var pendingItems = await pendingResp.Content.ReadFromJsonAsync<List<PendingApprovalItem>>();
            Assert.NotNull(pendingItems);
            Assert.Contains(pendingItems, i => i.DocumentId == ContractDevSeed.PendingApprovalContractId);
        }

        using var salesClient = factory.CreateClientAs(IdentitySeed.Users.MinhAnh.Id);
        var pdfResp = await salesClient.GetAsync($"/api/v1/pricelists/{PricingDevSeed.ActivePriceListId}/export-pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);

        // 6. Chạy lại bộ seed (cả gọi trực tiếp runner lẫn khởi động lại ứng dụng lần 2) không sinh thêm bất kỳ bản ghi trùng nào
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
            // Ngoại trừ 1 dòng ExportPriceListPdf từ bước kiểm tra API ở trên, toàn bộ bảng nghiệp vụ giữ nguyên số lượng
            Assert.Equal(firstCounts with { SystemAuditLogs = countsAfterRestart.SystemAuditLogs }, countsAfterRestart);
        }

        // Tạo mới Khách hàng qua API sau khi seed không bị trùng mã KH-YYYY-NNNN
        var createResp = await salesClient.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "Công ty TNHH Tiếp vận Á Châu",
            taxCode = "0319988776",
            address = "Số 10 Trường Sơn, Quận Tân Bình, TP. Hồ Chí Minh",
            representative = "Lê Văn Kiên",
            contactPerson = "Nguyễn Thảo Vy",
            phone = "0909887766",
            email = "vy.nguyen@achau-demo.vn",
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
    }

    [Fact]
    public async Task Seed_does_not_run_in_test_or_production_environments()
    {
        // 1. Bộ test tích hợp mặc định (ApiFactory) không chứa dữ liệu nghiệp vụ seed
        using (var testScope = sharedTestApi.Services.CreateScope())
        {
            var testDb = testScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await testDb.Set<Customer>().AnyAsync(c => c.Id == CustomerDevSeed.TanCangId));
            Assert.False(await testDb.Set<Contract>().AnyAsync(c => ContractDevSeed.AllIds.Contains(c.Id)));
            Assert.False(await testDb.Set<PriceList>().AnyAsync(p =>
                p.Id == PricingDevSeed.ActivePriceListId || p.Id == PricingDevSeed.ApprovedPriceListId));
            Assert.False(await testDb.Set<EsignSession>().AnyAsync(s => EsignDevSeed.AllSessionIds.Contains(s.Id)));
            Assert.False(await testDb.Set<OutboxEvent>().AnyAsync(e => EsignDevSeed.AllOutboxEventIds.Contains(e.Id)));
        }

        // Chuẩn bị sẵn schema trắng (chỉ áp migration, không chạy seed) để thử môi trường Testing và Production
        var migrateOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_nonDevConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var setupDb = new AppDbContext(migrateOptions))
        {
            await setupDb.Database.MigrateAsync();
        }

        // 2. Môi trường Testing (không đặt cờ tắt thủ công): cả khởi động lẫn gọi trực tiếp runner đều bỏ qua
        await using (var testingFactory = CreateAppFactory("Testing", _nonDevConnectionString))
        {
            _ = testingFactory.CreateClient();
            using var scope = testingFactory.Services.CreateScope();
            var runner = scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>();
            Assert.False(await runner.RunAsync());

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Set<Customer>().CountAsync());
            Assert.Equal(0, await db.Set<Contract>().CountAsync());
            Assert.Equal(0, await db.Set<PriceList>().CountAsync());
            Assert.Equal(0, await db.Set<EsignSession>().CountAsync());
            Assert.Equal(0, await db.Set<OutboxEvent>().CountAsync());
        }

        // 3. Môi trường Production (không đặt cờ tắt thủ công): cả khởi động lẫn gọi trực tiếp runner đều bỏ qua
        await using (var prodFactory = CreateAppFactory("Production", _nonDevConnectionString))
        {
            _ = prodFactory.CreateClient();
            using var scope = prodFactory.Services.CreateScope();
            var runner = scope.ServiceProvider.GetRequiredService<DevBusinessSeedRunner>();
            Assert.False(await runner.RunAsync());

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Set<Customer>().CountAsync());
            Assert.Equal(0, await db.Set<Contract>().CountAsync());
            Assert.Equal(0, await db.Set<PriceList>().CountAsync());
            Assert.Equal(0, await db.Set<EsignSession>().CountAsync());
            Assert.Equal(0, await db.Set<OutboxEvent>().CountAsync());
        }
    }

    private WebApplicationFactory<Program> CreateAppFactory(string environmentName, string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environmentName);
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Jwt:Key", TestAuth.JwtKey);
            builder.UseSetting("Storage:RootPath", _storageRoot);
            builder.UseSetting("Pricing:ActivationJobEnabled", "false");
            builder.UseSetting("Contracts:LifecycleJobEnabled", "false");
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
        EsignSessions: await db.Set<EsignSession>().CountAsync(),
        OutboxEvents: await db.Set<OutboxEvent>().CountAsync(),
        SystemAuditLogs: await db.Set<SystemAuditLog>().CountAsync());

    private sealed record TableCounts(
        int DocumentTypes,
        int WorkflowDefinitions,
        int WorkflowSteps,
        int Customers,
        int CustomerAuditLogs,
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
        int EsignSessions,
        int OutboxEvents,
        int SystemAuditLogs);
}
