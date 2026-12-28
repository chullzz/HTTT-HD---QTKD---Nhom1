namespace Qtkd.Api.Contracts;

/// <summary>
/// Chạy <see cref="ContractLifecycle"/> khi khởi động rồi mỗi giờ (ADR 0013). Tắt bằng <c>Contracts:LifecycleJobEnabled=false</c>.
/// Đổi chu kỳ bằng <c>Contracts:LifecycleJobIntervalSeconds</c>, ví dụ khi demo hoặc chạy E2E để không phải chờ một giờ.
/// </summary>
public sealed class ContractLifecycleJob(IServiceScopeFactory scopes, IConfiguration config, ILogger<ContractLifecycleJob> logger,
    TimeProvider clock) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Contracts:LifecycleJobEnabled", true)) return;
        var intervalSeconds = Math.Max(1, config.GetValue("Contracts:LifecycleJobIntervalSeconds", 3600));
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var count = await scope.ServiceProvider.GetRequiredService<ContractLifecycle>().RunAsync(clock.GetUtcNow(), stoppingToken);
                if (count > 0) logger.LogInformation("Đã chuyển trạng thái {Count} Hợp đồng theo ngày.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Lần chạy sau thử lại; không để lỗi làm dừng host.
                logger.LogError(ex, "Chuyển trạng thái Hợp đồng theo ngày thất bại.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
