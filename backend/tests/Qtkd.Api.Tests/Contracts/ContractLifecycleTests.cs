using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Qtkd.Api.Approvals;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Tests.Contracts;

// TASK-103 (CTR-05, PRC-04, ADR 0013): chuyển trạng thái theo ngày. Tác vụ quét toàn bộ database dùng chung,
// nên dữ liệu ở đây dùng năm 2019 để không chạm Hợp đồng/Bảng giá của các test khác (đều từ 2020 trở đi).
[Collection(ApiCollection.Name)]
public class ContractLifecycleTests(ApiFactory api)
{
    private static DateTimeOffset Day(string date) => DateTimeOffset.Parse(date + "T00:00:00Z");

    [Fact]
    public async Task Approved_contract_becomes_active_on_its_effective_date_and_expires_after_its_last_day()
    {
        var id = await AddContract(ContractStatus.Approved, "2019-03-01", "2019-06-30");

        await Run("2019-02-28");
        Assert.Equal(ContractStatus.Approved, await Status(id));
        await Run("2019-03-01");
        await Run("2019-03-01");
        Assert.Equal(ContractStatus.Active, await Status(id));
        await Run("2019-06-30");
        Assert.Equal(ContractStatus.Active, await Status(id));
        await Run("2019-07-01");
        Assert.Equal(ContractStatus.Expired, await Status(id));

        // Chạy lại không đổi thêm và không ghi trùng nhật ký.
        await Run("2019-07-02");
        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .Where(l => l.EntityId == id && (l.Action == "ActivateContract" || l.Action == "ExpireContract")).OrderBy(l => l.CreatedAt)
            .Select(l => new { l.Action, l.StatusBefore, l.StatusAfter, l.UserId, l.CreatedAt }).ToListAsync();
        Assert.Equal([("ActivateContract", "Approved", "Active", Day("2019-03-01")), ("ExpireContract", "Active", "Expired", Day("2019-07-01"))],
            logs.Select(l => (l.Action, l.StatusBefore, l.StatusAfter, l.CreatedAt)));
        Assert.All(logs, l => Assert.Null(l.UserId));
        Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().Where(c => c.Id == id).Select(c => c.Version).SingleAsync());
    }

    [Fact]
    public async Task Approved_contract_past_its_end_date_ends_expired_and_other_statuses_are_untouched()
    {
        var late = await AddContract(ContractStatus.Approved, "2019-01-01", "2019-01-31");
        var draft = await AddContract(ContractStatus.Draft, "2019-01-01", "2019-01-31");
        var cancelled = await AddContract(ContractStatus.Cancelled, "2019-01-01", "2019-01-31");

        await Run("2019-02-15");

        Assert.Equal(ContractStatus.Expired, await Status(late));
        Assert.Equal(ContractStatus.Draft, await Status(draft));
        Assert.Equal(ContractStatus.Cancelled, await Status(cancelled));
    }

    [Fact]
    public async Task Addendum_becomes_active_on_its_date_and_expires_with_its_parent()
    {
        var parent = await AddContract(ContractStatus.Active, "2019-01-01", "2019-08-31");
        var addendum = await AddContract(ContractStatus.Approved, "2019-05-01", null, parent);

        await Run("2019-05-01");
        Assert.Equal(ContractStatus.Active, await Status(addendum));
        await Run("2019-09-01");
        Assert.Equal(ContractStatus.Expired, await Status(parent));
        Assert.Equal(ContractStatus.Expired, await Status(addendum));
    }

    [Fact]
    public async Task Addendum_expires_when_its_parent_is_cancelled()
    {
        var parent = await AddContract(ContractStatus.Cancelled, "2019-01-01", "2019-12-31");
        var addendum = await AddContract(ContractStatus.Active, "2019-02-01", null, parent);

        await Run("2019-03-01");

        Assert.Equal(ContractStatus.Expired, await Status(addendum));
        Assert.Equal(ContractStatus.Cancelled, await Status(parent));
    }

    [Fact]
    public async Task Activating_term_and_payment_addendum_applies_changes_to_parent_and_writes_apply_addendum_audit_log()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày", serviceTerms: "Vận chuyển container");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày",
            serviceTerms: "Gia hạn thời hạn và đổi điều khoản thanh toán");

        await Run("2019-02-28");
        var parentBefore = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Approved, await Status(addendumId));
        Assert.Equal(Day("2019-06-30"), parentBefore.ExpiryDate);
        Assert.Equal("Thanh toán trong 30 ngày", parentBefore.PaymentTerms);
        Assert.Equal(1, parentBefore.ContentVersion);
        Assert.Equal(1, parentBefore.Version);

        await Run("2019-03-01");
        // Chạy lại cùng ngày không áp trùng hay ghi trùng nhật ký.
        await Run("2019-03-01");

        var addendum = await LoadContract(addendumId);
        var parentAfter = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, addendum.Status);
        Assert.Equal(ContractStatus.Active, parentAfter.Status);
        Assert.Equal(Day("2019-12-31"), parentAfter.ExpiryDate);
        Assert.Equal("Thanh toán trong 45 ngày", parentAfter.PaymentTerms);
        Assert.Equal("Vận chuyển container", parentAfter.ServiceTerms);
        Assert.Equal(2, parentAfter.ContentVersion);
        Assert.Equal(2, parentAfter.Version);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var parentLogs = await db.Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == parentId && l.Action != "CreateContract")
            .ToListAsync();
        var applyLog = Assert.Single(parentLogs);
        Assert.Equal("ApplyAddendum", applyLog.Action);
        Assert.Null(applyLog.UserId);
        Assert.Equal("Active", applyLog.StatusBefore);
        Assert.Equal("Active", applyLog.StatusAfter);
        Assert.Equal(Day("2019-03-01"), applyLog.CreatedAt);
        Assert.Contains(addendum.Code, applyLog.Note);
        using var diff = JsonDocument.Parse(applyLog.ChangesJson!);
        Assert.Equal("Thanh toán trong 30 ngày", diff.RootElement.GetProperty("before").GetProperty("paymentTerms").GetString());
        Assert.Equal("Thanh toán trong 45 ngày", diff.RootElement.GetProperty("after").GetProperty("paymentTerms").GetString());
        Assert.Equal(Day("2019-06-30"), diff.RootElement.GetProperty("before").GetProperty("expiryDate").GetDateTimeOffset());
        Assert.Equal(Day("2019-12-31"), diff.RootElement.GetProperty("after").GetProperty("expiryDate").GetDateTimeOffset());
    }

    [Fact]
    public async Task Multiple_addenda_due_on_same_run_apply_in_effective_date_order()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        // Tạo Phụ lục ngày hiệu lực muộn trước để chứng minh thứ tự áp theo EffectiveDate, không theo thứ tự tạo.
        var laterId = await AddContract(
            ContractStatus.Approved,
            "2019-04-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 60 ngày");
        var earlierId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-09-30",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày");

        await Run("2019-05-01");

        Assert.Equal(ContractStatus.Active, await Status(earlierId));
        Assert.Equal(ContractStatus.Active, await Status(laterId));
        var parent = await LoadContract(parentId);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal("Thanh toán trong 60 ngày", parent.PaymentTerms);
        Assert.Equal(3, parent.ContentVersion);
        Assert.Equal(3, parent.Version);

        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == parentId && l.Action == "ApplyAddendum")
            .ToListAsync();
        Assert.Equal(2, logs.Count);
        var paymentTransitions = logs.Select(l =>
        {
            using var doc = JsonDocument.Parse(l.ChangesJson!);
            return (
                doc.RootElement.GetProperty("before").GetProperty("paymentTerms").GetString(),
                doc.RootElement.GetProperty("after").GetProperty("paymentTerms").GetString());
        }).ToList();
        Assert.Contains(("Thanh toán trong 30 ngày", "Thanh toán trong 45 ngày"), paymentTransitions);
        Assert.Contains(("Thanh toán trong 45 ngày", "Thanh toán trong 60 ngày"), paymentTransitions);
    }

    [Fact]
    public async Task Unit_price_and_add_service_addendum_activates_without_mutating_parent()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-12-31", paymentTerms: "Thanh toán trong 30 ngày", serviceTerms: "Vận chuyển container");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-04-01",
            null,
            parentId,
            changeTypes: ["UnitPrice", "AddService"],
            serviceTerms: "Điều chỉnh đơn giá và bổ sung dịch vụ lưu bãi");

        await Run("2019-04-01");

        Assert.Equal(ContractStatus.Active, await Status(addendumId));
        var parent = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, parent.Status);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal("Thanh toán trong 30 ngày", parent.PaymentTerms);
        Assert.Equal("Vận chuyển container", parent.ServiceTerms);
        Assert.Equal(1, parent.ContentVersion);
        Assert.Equal(1, parent.Version);

        using var scope = api.Services.CreateScope();
        var hasApplyLog = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .AnyAsync(l => l.EntityId == parentId && l.Action == "ApplyAddendum");
        Assert.False(hasApplyLog);
    }

    [Theory]
    [InlineData(ContractStatus.Cancelled)]
    [InlineData(ContractStatus.Expired)]
    public async Task Approved_addendum_for_cancelled_or_expired_parent_expires_without_applying_changes(ContractStatus parentStatus)
    {
        var parentId = await AddContract(parentStatus, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày");

        await Run("2019-03-01");

        Assert.Equal(ContractStatus.Expired, await Status(addendumId));
        var parent = await LoadContract(parentId);
        Assert.Equal(parentStatus, parent.Status);
        Assert.Equal(Day("2019-06-30"), parent.ExpiryDate);
        Assert.Equal("Thanh toán trong 30 ngày", parent.PaymentTerms);
        Assert.Equal(1, parent.ContentVersion);
        Assert.Equal(1, parent.Version);
    }

    [Fact]
    public async Task Term_extension_addendum_prevents_parent_from_expiring_in_the_same_run()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-06-15",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange]);

        await Run("2019-07-01");

        Assert.Equal(ContractStatus.Active, await Status(addendumId));
        var parent = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, parent.Status);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal(2, parent.ContentVersion);
    }

    [Fact]
    public async Task Later_term_addendum_with_shorter_end_date_does_not_shorten_parent_expiry()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        var earlierId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange]);
        var laterShorterId = await AddContract(
            ContractStatus.Approved,
            "2019-04-01",
            "2019-09-30",
            parentId,
            changeTypes: [AddendumRules.TermChange]);

        await Run("2019-05-01");

        Assert.Equal(ContractStatus.Active, await Status(earlierId));
        Assert.Equal(ContractStatus.Active, await Status(laterShorterId));
        var parent = await LoadContract(parentId);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal(2, parent.ContentVersion);

        using var scope = api.Services.CreateScope();
        var skipLog = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == parentId && l.Action == "SkipAddendumChange");
        Assert.Contains("30/09/2019", skipLog.Note);
        Assert.Contains("31/12/2019", skipLog.Note);
    }

    [Fact]
    public async Task Addenda_with_same_effective_date_apply_in_created_at_then_code_order()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-12-31", paymentTerms: "Thanh toán trong 30 ngày");
        // CreatedAt sớm hơn (dù Code lớn hơn) phải được áp trước.
        await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày",
            createdAt: Day("2019-02-01"),
            code: "PL-TIE-Z-" + Guid.NewGuid().ToString("N")[..6]);
        await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 60 ngày",
            createdAt: Day("2019-02-02"),
            code: "PL-TIE-A-" + Guid.NewGuid().ToString("N")[..6]);

        // Cùng EffectiveDate và cùng CreatedAt: phá hòa theo Code tăng dần.
        var suffix = Guid.NewGuid().ToString("N")[..6];
        await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 75 ngày",
            createdAt: Day("2019-02-03"),
            code: $"PL-CODE-{suffix}-01");
        await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 90 ngày",
            createdAt: Day("2019-02-03"),
            code: $"PL-CODE-{suffix}-02");

        await Run("2019-03-01");

        var parent = await LoadContract(parentId);
        Assert.Equal("Thanh toán trong 90 ngày", parent.PaymentTerms);
        Assert.Equal(5, parent.ContentVersion);

        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == parentId && l.Action == "ApplyAddendum")
            .ToListAsync();
        Assert.Equal(4, logs.Count);
    }

    [Fact]
    public async Task Approved_parent_and_due_addendum_activate_parent_first_then_apply_addendum()
    {
        var parentId = await AddContract(ContractStatus.Approved, "2019-03-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày");

        await Run("2019-03-01");

        Assert.Equal(ContractStatus.Active, await Status(addendumId));
        var parent = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, parent.Status);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal("Thanh toán trong 45 ngày", parent.PaymentTerms);
        Assert.Equal(2, parent.ContentVersion);
    }

    [Fact]
    public async Task Term_and_payment_addendum_with_shorter_end_date_applies_payment_terms_without_shortening_expiry()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-12-31", paymentTerms: "Thanh toán trong 30 ngày");
        var addendumId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            "2019-09-30",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 60 ngày");

        await Run("2019-03-01");

        Assert.Equal(ContractStatus.Active, await Status(addendumId));
        var parent = await LoadContract(parentId);
        Assert.Equal(Day("2019-12-31"), parent.ExpiryDate);
        Assert.Equal("Thanh toán trong 60 ngày", parent.PaymentTerms);
        Assert.Equal(2, parent.ContentVersion);

        using var scope = api.Services.CreateScope();
        var log = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == parentId && l.Action == "ApplyAddendum");
        using var json = JsonDocument.Parse(log.ChangesJson!);
        Assert.False(json.RootElement.GetProperty("after").TryGetProperty("expiryDate", out _));
        Assert.Equal("Thanh toán trong 60 ngày", json.RootElement.GetProperty("after").GetProperty("paymentTerms").GetString());

        var skipLog = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == parentId && l.Action == "SkipAddendumChange");
        Assert.Contains("30/09/2019", skipLog.Note);
        Assert.Contains("31/12/2019", skipLog.Note);
    }

    [Fact]
    public async Task Late_approved_addendum_with_earlier_effective_date_does_not_overwrite_newer_payment_terms()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-12-31", paymentTerms: "Thanh toán trong 30 ngày");
        var newerId = await AddContract(
            ContractStatus.Approved,
            "2019-04-01",
            null,
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 60 ngày",
            code: "HD-PT-PL02");

        await Run("2019-04-01");
        Assert.Equal(ContractStatus.Active, await Status(newerId));
        Assert.Equal("Thanh toán trong 60 ngày", (await LoadContract(parentId)).PaymentTerms);

        var olderLateId = await AddContract(
            ContractStatus.Approved,
            "2019-03-01",
            null,
            parentId,
            changeTypes: [AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày",
            code: "HD-PT-PL01");

        await Run("2019-04-02");

        Assert.Equal(ContractStatus.Active, await Status(olderLateId));
        var parent = await LoadContract(parentId);
        Assert.Equal("Thanh toán trong 60 ngày", parent.PaymentTerms);
        Assert.Equal(2, parent.ContentVersion);

        using var scope = api.Services.CreateScope();
        var applyLogs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .Where(l => l.EntityId == parentId && l.Action == "ApplyAddendum")
            .ToListAsync();
        Assert.Single(applyLogs);

        var skipLog = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>().AsNoTracking()
            .SingleAsync(l => l.EntityId == parentId && l.Action == "SkipAddendumChange");
        Assert.Contains("HD-PT-PL01", skipLog.Note);
        Assert.Contains("HD-PT-PL02", skipLog.Note);
    }

    [Fact]
    public async Task Concurrency_failure_on_earlier_addendum_skips_later_addendum_and_defers_parent_expiry()
    {
        var parentId = await AddContract(ContractStatus.Active, "2019-01-01", "2019-06-30", paymentTerms: "Thanh toán trong 30 ngày");
        var earlierId = await AddContract(
            ContractStatus.Approved,
            "2019-06-10",
            "2019-12-31",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 45 ngày");
        var laterId = await AddContract(
            ContractStatus.Approved,
            "2019-06-20",
            "2020-06-30",
            parentId,
            changeTypes: [AddendumRules.TermChange, AddendumRules.PaymentTermsChange],
            paymentTerms: "Thanh toán trong 60 ngày");

        string connectionString;
        using (var scope = api.Services.CreateScope())
        {
            connectionString = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString()!;
        }

        var conflictInterceptor = new BumpParentVersionOnceInterceptor(connectionString, parentId);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(conflictInterceptor)
            .Options;

        await using (var conflictingDb = new AppDbContext(options))
        {
            await new ContractLifecycle(conflictingDb, NullLogger<ContractLifecycle>.Instance).RunAsync(Day("2019-07-01"), default);
        }

        // Xung đột ở phụ lục sớm: cả phụ lục muộn lẫn bước hết hạn Hợp đồng gốc phải được hoãn sang lần chạy sau.
        Assert.True(conflictInterceptor.Triggered);
        Assert.Equal(ContractStatus.Approved, await Status(earlierId));
        Assert.Equal(ContractStatus.Approved, await Status(laterId));
        var parentAfterConflict = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, parentAfterConflict.Status);
        Assert.Equal(Day("2019-06-30"), parentAfterConflict.ExpiryDate);

        // Lần chạy kế tiếp không còn xung đột: áp đúng thứ tự và Hợp đồng gốc tiếp tục Hiệu lực.
        await Run("2019-07-01");
        Assert.Equal(ContractStatus.Active, await Status(earlierId));
        Assert.Equal(ContractStatus.Active, await Status(laterId));
        var parentAfterRetry = await LoadContract(parentId);
        Assert.Equal(ContractStatus.Active, parentAfterRetry.Status);
        Assert.Equal(Day("2020-06-30"), parentAfterRetry.ExpiryDate);
        Assert.Equal("Thanh toán trong 60 ngày", parentAfterRetry.PaymentTerms);
    }

    private sealed class BumpParentVersionOnceInterceptor(string connectionString, Guid parentId) : SaveChangesInterceptor
    {
        public bool Triggered { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!Triggered && eventData.Context is not null
                && eventData.Context.ChangeTracker.Entries<Contract>().Any(e => e.Entity.Id == parentId && e.State == EntityState.Modified))
            {
                Triggered = true;
                var otherOptions = new DbContextOptionsBuilder<AppDbContext>()
                    .UseNpgsql(connectionString)
                    .UseSnakeCaseNamingConvention()
                    .Options;
                await using var otherDb = new AppDbContext(otherOptions);
                await otherDb.Set<Contract>()
                    .Where(c => c.Id == parentId)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Version, c => c.Version + 1), cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task Price_list_expires_the_day_after_its_end_date_even_when_approved_late()
    {
        var contract = await AddContract(ContractStatus.Active, "2019-01-01", "2019-12-31");
        var active = await AddPriceList(contract, "Active", "2019-01-01", "2019-03-31");
        var late = await AddPriceList(contract, "Approved", "2019-02-01", "2019-02-28");

        using (var scope = api.Services.CreateScope())
        {
            var operations = scope.ServiceProvider.GetRequiredService<PriceListOperations>();
            await operations.ExpireDuePriceListsAsync(Day("2019-03-31"), default);
            Assert.Equal("Active", await PriceListStatus(active));
            Assert.Equal("Expired", await PriceListStatus(late));
            await operations.ExpireDuePriceListsAsync(Day("2019-04-01"), default);
            await operations.ExpireDuePriceListsAsync(Day("2019-04-01"), default);
        }
        Assert.Equal("Expired", await PriceListStatus(active));
        using var check = api.Services.CreateScope();
        var log = await check.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .SingleAsync(l => l.EntityId == active && l.Action == "ExpirePriceList");
        Assert.Equal(("Active", "Expired", (Guid?)null, Day("2019-04-01")), (log.StatusBefore, log.StatusAfter, log.UserId, log.CreatedAt));
    }

    [Fact]
    public async Task Hosted_jobs_move_due_records_with_the_system_as_actor()
    {
        var contract = await AddContract(ContractStatus.Approved, "2019-10-01", "2019-12-31");
        var late = await AddPriceList(contract, "Approved", "2019-10-01", "2019-10-31");
        var asOf = Day("2019-11-05");
        var scopes = api.Services.GetRequiredService<IServiceScopeFactory>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Contracts:LifecycleJobEnabled"] = "true",
            ["Pricing:ActivationJobEnabled"] = "true",
        }).Build();

        using (var contractJob = new ContractLifecycleJob(scopes, config, NullLogger<ContractLifecycleJob>.Instance, new FixedClock(asOf)))
        using (var priceJob = new PriceListActivationJob(scopes, config, NullLogger<PriceListActivationJob>.Instance, new FixedClock(asOf)))
        {
            await contractJob.StartAsync(default);
            await priceJob.StartAsync(default);
            await Task.Delay(500);
            await contractJob.StopAsync(default);
            await priceJob.StopAsync(default);
        }

        Assert.Equal(ContractStatus.Active, await Status(contract));
        Assert.Equal("Expired", await PriceListStatus(late));
        using var scope = api.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<SystemAuditLog>()
            .Where(l => (l.EntityId == contract || l.EntityId == late) && l.Action != "CreateContract" && l.Action != "CreatePriceList")
            .OrderBy(l => l.Action).Select(l => new { l.Action, l.UserId }).ToListAsync();
        Assert.Equal(["ActivateContract", "ActivatePriceList", "ExpirePriceList"], logs.Select(l => l.Action));
        Assert.All(logs, l => Assert.Null(l.UserId));
    }

    [Fact]
    public async Task Contract_job_interval_is_configurable_and_picks_up_contracts_approved_after_startup()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Contracts:LifecycleJobIntervalSeconds"] = "1",
        }).Build();
        var scopes = api.Services.GetRequiredService<IServiceScopeFactory>();
        using var job = new ContractLifecycleJob(scopes, config, NullLogger<ContractLifecycleJob>.Instance, new FixedClock(Day("2019-11-05")));
        await job.StartAsync(default);
        await Task.Delay(500);

        var contract = await AddContract(ContractStatus.Approved, "2019-10-01", "2019-12-31");
        for (var i = 0; i < 40 && await Status(contract) != ContractStatus.Active; i++) await Task.Delay(250);
        await job.StopAsync(default);

        Assert.Equal(ContractStatus.Active, await Status(contract));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task Run(string date)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ContractLifecycle>().RunAsync(Day(date), default);
    }

    private async Task<Guid> AddContract(
        ContractStatus status,
        string start,
        string? end,
        Guid? parentId = null,
        string[]? changeTypes = null,
        string? paymentTerms = null,
        string? serviceTerms = null,
        DateTimeOffset? createdAt = null,
        string? code = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customerId = parentId is { } p
            ? await db.Set<Contract>().Where(c => c.Id == p).Select(c => c.CustomerId).SingleAsync()
            : await AddCustomer(db);
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = code ?? "HD-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = customerId,
            Name = "Lifecycle contract",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = parentId is not null,
            ParentContractId = parentId,
            Status = status,
            EffectiveDate = Day(start),
            ExpiryDate = end is null ? null : Day(end),
            PaymentTerms = paymentTerms,
            ServiceTerms = serviceTerms,
            ChangeTypes = changeTypes is null ? null : JsonSerializer.Serialize(changeTypes),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
            CreatedAt = createdAt ?? DateTimeOffset.UtcNow,
        };
        db.Add(contract);
        await db.SaveChangesAsync();
        return contract.Id;
    }

    private async Task<Contract> LoadContract(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().AsNoTracking()
            .SingleAsync(c => c.Id == id);
    }

    private static async Task<Guid> AddCustomer(AppDbContext db)
    {
        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = "KH-" + Guid.NewGuid().ToString("N")[..9],
            Name = "Lifecycle customer",
            TaxCode = Random.Shared.NextInt64(1000000000, 9999999999).ToString(),
            Address = "Địa chỉ",
            Representative = "Người đại diện",
            ContactPerson = "Người liên hệ",
            Phone = "0901234567",
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    private async Task<Guid> AddPriceList(Guid contractId, string status, string from, string to)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var price = new PriceList
        {
            Id = Guid.NewGuid(),
            Code = "BG-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = await db.Set<Contract>().Where(c => c.Id == contractId).Select(c => c.CustomerId).SingleAsync(),
            ContractId = contractId,
            DocumentTypeId = DocumentTypeSeed.PriceList.Id,
            Status = status,
            EffectiveFrom = Day(from),
            EffectiveTo = Day(to),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(price);
        await db.SaveChangesAsync();
        return price.Id;
    }

    private async Task<ContractStatus> Status(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Contract>().Where(c => c.Id == id).Select(c => c.Status).SingleAsync();
    }

    private async Task<string> PriceListStatus(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<PriceList>().Where(p => p.Id == id).Select(p => p.Status).SingleAsync();
    }
}
