namespace Qtkd.Api.Pricing;

public static class CatalogSeed
{
    public static readonly ServiceGroup[] Groups =
    [
        new() { Id = Guid.Parse("30000000-0000-0000-0000-000000000001"), CreatedAt = DateTimeOffset.UnixEpoch, Code = "TRANSPORT", Name = "Vận chuyển" },
        new() { Id = Guid.Parse("30000000-0000-0000-0000-000000000002"), CreatedAt = DateTimeOffset.UnixEpoch, Code = "STORAGE", Name = "Lưu kho" },
        new() { Id = Guid.Parse("30000000-0000-0000-0000-000000000003"), CreatedAt = DateTimeOffset.UnixEpoch, Code = "HANDLING", Name = "Bốc xếp" },
        new() { Id = Guid.Parse("30000000-0000-0000-0000-000000000004"), CreatedAt = DateTimeOffset.UnixEpoch, Code = "EQUIPMENT", Name = "Vận hành thiết bị" }
    ];
}
