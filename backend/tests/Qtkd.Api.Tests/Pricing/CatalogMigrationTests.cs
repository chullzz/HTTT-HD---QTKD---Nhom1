using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Tests.Pricing;

[Collection(ApiCollection.Name)]
public class CatalogMigrationTests(ApiFactory api)
{
    [Fact]
    public async Task Upgrade_downgrade_and_reapply_preserve_legacy_units_tax_rates_and_service_ids()
    {
        using var scope = api.Services.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new NpgsqlConnectionStringBuilder(source.Database.GetConnectionString())
        {
            Database = $"task30_migration_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection.ConnectionString).UseSnakeCaseNamingConvention().Options;
        await using var db = new AppDbContext(options);
        const string previous = "20261109064142_AddContractCurrencyAndDocumentType";
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previous);
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO service_groups (id, code, name, created_at)
                VALUES ('aaaaaaaa-0000-0000-0000-000000000001', 'TRANSPORT', 'Nhóm cũ', now());
                INSERT INTO services (id, code, name, service_group_id, unit, default_tax_rate, is_mandatory_on_payment, status, created_at)
                VALUES ('aaaaaaaa-0000-0000-0000-000000000002', 'LEGACY1', 'Service 1', 'aaaaaaaa-0000-0000-0000-000000000001', 'tấn', 0.08, false, 'Active', now()),
                       ('aaaaaaaa-0000-0000-0000-000000000003', 'LEGACY2', 'Service 2', 'aaaaaaaa-0000-0000-0000-000000000001', 'tấn', 0.08, true, 'Inactive', now()),
                       ('aaaaaaaa-0000-0000-0000-000000000004', 'LEGACY3', 'Service 3', 'aaaaaaaa-0000-0000-0000-000000000001', 'chuyến', 0.1, false, 'Active', now());
                """);
            await migrator.MigrateAsync();
            await AssertPreserved(db);
            await migrator.MigrateAsync(previous);
            // SQL đọc schema cũ, chưa có các entity danh mục mới.
            var legacy = await db.Database.SqlQueryRaw<decimal>("SELECT default_tax_rate AS \"Value\" FROM services WHERE code = 'LEGACY1'").SingleAsync();
            Assert.Equal(0.08m, legacy);
            var unit = await db.Database.SqlQueryRaw<string>("SELECT unit AS \"Value\" FROM services WHERE code = 'LEGACY1'").SingleAsync();
            Assert.Equal("tấn", unit);
            await migrator.MigrateAsync();
            db.ChangeTracker.Clear();
            await AssertPreserved(db);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static async Task AssertPreserved(AppDbContext db)
    {
        Assert.Equal(3, await db.Set<Service>().CountAsync());
        Assert.Equal(2, await db.Set<UnitOfMeasure>().CountAsync());
        Assert.Equal(2, await db.Set<TaxRate>().CountAsync());
        Assert.All(await db.Set<TaxRate>().ToListAsync(), tax => Assert.True(tax.HasBeenUsed));
        var service = await db.Set<Service>().SingleAsync(s => s.Code == "LEGACY1");
        Assert.Equal(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"), service.Id);
        Assert.Equal("tấn", (await db.Set<UnitOfMeasure>().SingleAsync(u => u.Id == service.UnitOfMeasureId)).Name);
        Assert.Equal(0.08m, (await db.Set<TaxRate>().SingleAsync(t => t.Id == service.TaxRateId)).Rate);
        Assert.Equal("Nhóm cũ", (await db.Set<ServiceGroup>().SingleAsync(g => g.Id == service.ServiceGroupId)).Name);
        Assert.Equal("Inactive", (await db.Set<Service>().SingleAsync(s => s.Code == "LEGACY2")).Status);
    }
}
