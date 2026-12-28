namespace Qtkd.Api.Tests;

/// <summary>
/// Rào đồng bộ cho các test kiểm thử đồng thời (concurrency test):
/// đợi toàn bộ worker vào vị trí sẵn sàng trên ThreadPool rồi mở <see cref="TaskCompletionSource"/> cùng một thời điểm,
/// tránh độ trễ khởi tạo <see cref="HttpClient"/> làm lệch thời điểm xuất phát của các request.
/// </summary>
internal static class ConcurrencyTestBarrier
{
    public static async Task<TResult[]> RunSynchronizedAsync<TInput, TResult>(
        IReadOnlyList<TInput> items,
        Func<TInput, Task<TResult>> action)
    {
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var remaining = items.Count;

        var workers = items.Select(item => Task.Run(async () =>
        {
            if (Interlocked.Decrement(ref remaining) == 0)
            {
                allReady.TrySetResult();
            }

            await startGate.Task;
            return await action(item);
        })).ToArray();

        await allReady.Task;
        startGate.SetResult();

        return await Task.WhenAll(workers);
    }

    public static async Task<(TFirst First, TSecond Second)> RunPairAsync<TFirst, TSecond>(
        Func<Task<TFirst>> first,
        Func<Task<TSecond>> second)
    {
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var remaining = 2;

        var firstWorker = Task.Run(async () =>
        {
            if (Interlocked.Decrement(ref remaining) == 0)
            {
                allReady.TrySetResult();
            }

            await startGate.Task;
            return await first();
        });

        var secondWorker = Task.Run(async () =>
        {
            if (Interlocked.Decrement(ref remaining) == 0)
            {
                allReady.TrySetResult();
            }

            await startGate.Task;
            return await second();
        });

        await allReady.Task;
        startGate.SetResult();

        await Task.WhenAll(firstWorker, secondWorker);
        return (await firstWorker, await secondWorker);
    }
}
