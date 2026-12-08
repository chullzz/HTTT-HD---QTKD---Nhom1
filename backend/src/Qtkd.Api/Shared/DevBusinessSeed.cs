namespace Qtkd.Api.Shared;

/// <summary>
/// Thành phần nạp dữ liệu nghiệp vụ mẫu của từng module ở môi trường Development (TASK-102, ADR 0001).
/// Các module mở rộng sau (Phụ lục, Ký điện tử, Sản lượng, Bảng thanh toán) đăng ký thêm triển khai riêng
/// với <see cref="Order"/> lớn hơn để không xung đột vào chung một file.
/// </summary>
public interface IDevBusinessSeeder
{
    int Order { get; }

    Task SeedAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Điều phối nạp dữ liệu nghiệp vụ dùng chung khi khởi động ở môi trường Development.
/// Không chạy ở môi trường Test hoặc Production, và có thể tắt qua cấu hình <c>Seed:BusinessDataEnabled=false</c>.
/// </summary>
public sealed class DevBusinessSeedRunner(
    IHostEnvironment environment,
    IConfiguration configuration,
    IEnumerable<IDevBusinessSeeder> seeders,
    ILogger<DevBusinessSeedRunner> logger)
{
    public const string EnabledConfigKey = "Seed:BusinessDataEnabled";

    public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!environment.IsDevelopment() || !configuration.GetValue(EnabledConfigKey, true))
        {
            return false;
        }

        foreach (var seeder in seeders.OrderBy(s => s.Order))
        {
            await seeder.SeedAsync(cancellationToken);
        }

        logger.LogInformation("Đã kiểm tra và nạp bộ dữ liệu nghiệp vụ mẫu cho môi trường Development.");
        return true;
    }
}
