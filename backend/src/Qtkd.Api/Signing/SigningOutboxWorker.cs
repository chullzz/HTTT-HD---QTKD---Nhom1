using Microsoft.Extensions.Options;
using Qtkd.Api.System;

namespace Qtkd.Api.Signing;

/// <summary>
/// Tác vụ nền xử lý bảng <see cref="OutboxEvent"/> cho module Ký điện tử theo chu kỳ cấu hình (APR-07, PAY-07).
/// Tắt bằng <c>Outbox:WorkerEnabled=false</c>.
/// </summary>
public sealed class SigningOutboxWorker(
    IServiceScopeFactory scopes,
    IOptions<OutboxOptions> outboxOptions,
    TimeProvider clock,
    ILogger<SigningOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = outboxOptions.Value;
        if (!options.WorkerEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.PollingIntervalSeconds), clock);
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var processor = scope.ServiceProvider.GetRequiredService<SigningOutboxProcessor>();
                    var result = await processor.ProcessDueBatchAsync(stoppingToken);
                    if (result.Claimed > 0)
                    {
                        logger.LogInformation(
                            "Đã xử lý {Claimed} sự kiện Outbox ký điện tử (thành công: {Succeeded}, lên lịch thử lại: {Rescheduled}, thất bại: {Failed}, bỏ qua cũ: {SkippedStale}).",
                            result.Claimed, result.Succeeded, result.Rescheduled, result.Failed, result.SkippedStale);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Xử lý đợt sự kiện Outbox ký điện tử thất bại; sẽ thử lại ở chu kỳ sau.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
