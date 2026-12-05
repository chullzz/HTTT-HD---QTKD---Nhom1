namespace Qtkd.Api.Pricing;

/// <summary>Chuyển Bảng giá đã duyệt sang Đang áp dụng khi tới ngày bắt đầu (PB-34) và sang Hết hiệu lực khi qua ngày kết thúc (ADR 0013). Chạy khi khởi động rồi mỗi giờ.</summary>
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
                var operations = scope.ServiceProvider.GetRequiredService<PriceListOperations>();
                var now = clock.GetUtcNow();
                var count = await operations.ActivateDuePriceListsAsync(now, stoppingToken);
                if (count > 0) logger.LogInformation("Đã kích hoạt {Count} Bảng giá tới ngày hiệu lực.", count);
                // Kích hoạt trước: Bảng giá đã duyệt muộn, đã qua ngày kết thúc thì chuyển tiếp sang Hết hiệu lực.
                var expired = await operations.ExpireDuePriceListsAsync(now, stoppingToken);
                if (expired > 0) logger.LogInformation("Đã chuyển {Count} Bảng giá sang Hết hiệu lực.", expired);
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
