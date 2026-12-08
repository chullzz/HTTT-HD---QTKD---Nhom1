using Microsoft.EntityFrameworkCore;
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

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task Run(string date)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ContractLifecycle>().RunAsync(Day(date), default);
    }

    private async Task<Guid> AddContract(ContractStatus status, string start, string? end, Guid? parentId = null)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customerId = parentId is { } p
            ? await db.Set<Contract>().Where(c => c.Id == p).Select(c => c.CustomerId).SingleAsync()
            : await AddCustomer(db);
        var contract = new Contract
        {
            Id = Guid.NewGuid(),
            Code = "HD-" + Guid.NewGuid().ToString("N")[..10],
            CustomerId = customerId,
            Name = "Lifecycle contract",
            DocumentTypeId = DocumentTypeSeed.Contract.Id,
            IsAddendum = parentId is not null,
            ParentContractId = parentId,
            Status = status,
            EffectiveDate = Day(start),
            ExpiryDate = end is null ? null : Day(end),
            CreatedBy = IdentitySeed.Users.MinhAnh.Id,
        };
        db.Add(contract);
        await db.SaveChangesAsync();
        return contract.Id;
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
