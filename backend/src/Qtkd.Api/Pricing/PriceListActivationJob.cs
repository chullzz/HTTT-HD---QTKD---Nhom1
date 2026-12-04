namespace Qtkd.Api.Pricing;

/// <summary>Chuyển Bảng giá đã duyệt sang Đang áp dụng khi tới ngày bắt đầu (PB-34). Chạy khi khởi động rồi mỗi giờ.</summary>
public sealed class PriceListActivationJob(IServiceScopeFactory scopes, IConfiguration config, ILogger<PriceListActivationJob> logger,
    TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Pricing:ActivationJobEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<PriceListOperations>()
                    .ActivateDuePriceListsAsync(clock.GetUtcNow(), stoppingToken);
                if (count > 0) logger.LogInformation("Đã kích hoạt {Count} Bảng giá tới ngày hiệu lực.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Lần chạy sau thử lại; không để lỗi làm dừng host.
                logger.LogError(ex, "Kích hoạt Bảng giá tới ngày hiệu lực thất bại.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
