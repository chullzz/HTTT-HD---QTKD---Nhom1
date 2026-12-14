using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

/// <summary>
/// Bộ Tài khoản khách hàng mẫu cho Cổng khách hàng ở môi trường Development (TASK-82, ADR 0010).
/// Toàn bộ tài khoản dùng chung mật khẩu <see cref="DefaultPassword"/> (<c>Khachhang@123</c>),
/// phủ đủ 3 trạng thái: <c>Active</c> (6), <c>PendingVerification</c> (2) và <c>Locked</c> (2).
/// </summary>
public sealed class CustomerPortalDevSeed(
    AppDbContext db,
    IPasswordHasher passwordHasher,
    TimeProvider clock,
    ILogger<CustomerPortalDevSeed> logger) : IDevBusinessSeeder
{
    public const string DefaultPassword = "Khachhang@123";

    public static readonly Guid TanCangAccountId = Guid.Parse("15000000-0000-0000-0000-000000000001");
    public static readonly Guid HaiAnAccountId = Guid.Parse("15000000-0000-0000-0000-000000000002");
    public static readonly Guid GemadeptAccountId = Guid.Parse("15000000-0000-0000-0000-000000000003");
    public static readonly Guid SotransAccountId = Guid.Parse("15000000-0000-0000-0000-000000000004");
    public static readonly Guid ViconshipAccountId = Guid.Parse("15000000-0000-0000-0000-000000000005");
    public static readonly Guid TransimexAccountId = Guid.Parse("15000000-0000-0000-0000-000000000006");
    public static readonly Guid VinafcoPendingAccountId = Guid.Parse("15000000-0000-0000-0000-000000000007");
    public static readonly Guid NamHaiPendingAccountId = Guid.Parse("15000000-0000-0000-0000-000000000008");
    public static readonly Guid MeKongLockedAccountId = Guid.Parse("15000000-0000-0000-0000-000000000009");
    public static readonly Guid PhuMyLockedAccountId = Guid.Parse("15000000-0000-0000-0000-000000000010");

    public static readonly Guid[] AllIds =
    [
        TanCangAccountId,
        HaiAnAccountId,
        GemadeptAccountId,
        SotransAccountId,
        ViconshipAccountId,
        TransimexAccountId,
        VinafcoPendingAccountId,
        NamHaiPendingAccountId,
        MeKongLockedAccountId,
        PhuMyLockedAccountId,
    ];

    public int Order => 15;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (await db.Set<CustomerAccount>().AnyAsync(cancellationToken))
        {
            logger.LogInformation("Bỏ qua seed bảng customer_accounts vì đã có dữ liệu.");
            return;
        }

        var now = clock.GetUtcNow();
        var passwordHash = passwordHasher.HashPassword(DefaultPassword);

        var existingCustomerIds = await db.Set<Customer>().AsNoTracking()
            .Where(c => CustomerDevSeed.AllIds.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSetAsync(cancellationToken);

        var specs = new (
            Guid Id,
            string Email,
            string CompanyName,
            string TaxCode,
            string Phone,
            string ContactName,
            Guid? RequiredCustomerId,
            string Status,
            DateTimeOffset CreatedAt,
            DateTimeOffset? ActivationExpiresAt)[]
        {
            (TanCangAccountId, "portal@tancang-demo.vn", "Công ty Cổ phần Tiếp vận Tân Cảng Sài Gòn", CustomerDevSeed.TanCangTaxCode, "0908110101", "Lê Hoàng Nam", CustomerDevSeed.TanCangId, CustomerAccountStatuses.Active, now.AddDays(-170), null),
            (HaiAnAccountId, "portal@haian-demo.vn", "Công ty TNHH Vận tải Biển Hải An", CustomerDevSeed.HaiAnTaxCode, "0908110202", "Phạm Thu Thủy", CustomerDevSeed.HaiAnId, CustomerAccountStatuses.Active, now.AddDays(-165), null),
            (GemadeptAccountId, "portal@gemadept-demo.vn", "Công ty Cổ phần Gemadept Logistics", CustomerDevSeed.GemadeptTaxCode, "0908110404", "Vũ Ngọc Lan", CustomerDevSeed.GemadeptId, CustomerAccountStatuses.Active, now.AddDays(-155), null),
            (SotransAccountId, "portal@sotrans-demo.vn", "Công ty Cổ phần Kho vận Miền Nam (Sotrans)", CustomerDevSeed.SotransTaxCode, "0908110808", "Lý Hoàng Yến", CustomerDevSeed.SotransId, CustomerAccountStatuses.Active, now.AddDays(-140), null),
            (ViconshipAccountId, "portal@viconship-demo.vn", "Công ty Cổ phần Container Việt Nam (Viconship)", CustomerDevSeed.ViconshipTaxCode, "0908111010", "Đoàn Thanh Tùng", CustomerDevSeed.ViconshipId, CustomerAccountStatuses.Active, now.AddDays(-130), null),
            (TransimexAccountId, "portal@transimex-demo.vn", "Công ty Cổ phần Transimex", CustomerDevSeed.TransimexTaxCode, "0908111111", "Phan Thị Bích Ngọc", CustomerDevSeed.TransimexId, CustomerAccountStatuses.Active, now.AddDays(-120), null),
            (VinafcoPendingAccountId, "portal@vinafco-demo.vn", "Công ty Cổ phần Vinafco", CustomerDevSeed.VinafcoTaxCode, "0908110505", "Bùi Thị Mai", null, CustomerAccountStatuses.PendingVerification, now.AddHours(-6), now.AddHours(18)),
            (NamHaiPendingAccountId, "portal@namhai-demo.vn", "Công ty Cổ phần Cảng và Tiếp vận Nam Hải", CustomerDevSeed.NamHaiTaxCode, "0908110707", "Ngô Thị Hạnh", null, CustomerAccountStatuses.PendingVerification, now.AddHours(-3), now.AddHours(21)),
            (MeKongLockedAccountId, "portal@mekong-demo.vn", "Công ty Cổ phần Kho vận Mê Kông", CustomerDevSeed.MeKongTaxCode, "0908110303", "Đặng Quốc Việt", CustomerDevSeed.MeKongSuspendedId, CustomerAccountStatuses.Locked, now.AddDays(-160), null),
            (PhuMyLockedAccountId, "portal@phumy-demo.vn", "Công ty TNHH Kho bãi Cảng Phú Mỹ", CustomerDevSeed.PhuMyTaxCode, "0908111212", "Nguyễn Thị Cẩm Tú", CustomerDevSeed.PhuMySuspendedId, CustomerAccountStatuses.Locked, now.AddDays(-115), null),
        };

        var accounts = new List<CustomerAccount>();
        var skipped = 0;
        foreach (var spec in specs)
        {
            if (spec.RequiredCustomerId is { } customerId && !existingCustomerIds.Contains(customerId))
            {
                skipped++;
                continue;
            }

            accounts.Add(new CustomerAccount
            {
                Id = spec.Id,
                Email = spec.Email,
                PasswordHash = passwordHash,
                CompanyName = spec.CompanyName,
                TaxCode = spec.TaxCode,
                Phone = spec.Phone,
                ContactName = spec.ContactName,
                CustomerId = spec.RequiredCustomerId,
                Status = spec.Status,
                ActivationExpiresAt = spec.ActivationExpiresAt,
                MustChangePassword = false,
                FailedLoginCount = 0,
                CreatedAt = spec.CreatedAt,
                UpdatedAt = spec.Status == CustomerAccountStatuses.PendingVerification ? null : spec.CreatedAt.AddHours(1),
            });
        }

        if (skipped > 0)
        {
            logger.LogWarning(
                "Bỏ qua {SkippedCount} bản ghi customer_accounts vì bảng customers không chứa đủ Khách hàng mẫu tương ứng.",
                skipped);
        }

        if (accounts.Count > 0)
        {
            db.AddRange(accounts);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
