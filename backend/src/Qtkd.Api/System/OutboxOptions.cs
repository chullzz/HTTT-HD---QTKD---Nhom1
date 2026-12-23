namespace Qtkd.Api.System;

/// <summary>
/// Hằng số trạng thái chuẩn cho <see cref="OutboxEvent"/> (APR-07, ADR 0005, TASK-62).
/// </summary>
public static class OutboxEventStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Processed = "Processed";
    public const string Failed = "Failed";
}

/// <summary>
/// Hằng số loại sự kiện Outbox dùng cho luồng ký điện tử (ADR 0015, sơ đồ Outbox Background Worker).
/// </summary>
public static class EsignOutboxEventTypes
{
    public const string CreateTransaction = "EsignSession.CreateTransaction";
    public const string CancelTransaction = "EsignSession.CancelTransaction";
    public const string SendNotification = "EsignSession.SendNotification";

    public static readonly string[] All =
    [
        CreateTransaction,
        CancelTransaction,
        SendNotification,
    ];
}

/// <summary>
/// Cấu hình cơ chế thử lại và quét cho Outbox Event (TASK-62, APR-07, ADR 0005).
/// Đọc từ mục <c>Outbox</c> trong <c>appsettings.json</c> / biến môi trường <c>Outbox__*</c>.
/// </summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Số lần thử lại tối đa trước khi đánh dấu sự kiện thất bại (mặc định 3).</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Khoảng chờ ban đầu tính bằng giây cho lần thử lại đầu tiên (mặc định 10 giây).</summary>
    public int InitialRetryDelaySeconds { get; set; } = 10;

    /// <summary>Hệ số giãn cách lũy thừa giữa các lần thử lại liên tiếp (mặc định 2.0).</summary>
    public double BackoffMultiplier { get; set; } = 2.0;

    /// <summary>Giới hạn trên của khoảng chờ giữa các lần thử lại tính bằng giây (mặc định 300 giây).</summary>
    public int MaxRetryDelaySeconds { get; set; } = 300;

    /// <summary>Chu kỳ quét bảng <c>outbox_events</c> của tác vụ nền tính bằng giây (mặc định 5 giây).</summary>
    public int PollingIntervalSeconds { get; set; } = 5;

    /// <summary>Số sự kiện tối đa lấy ra trong một đợt quét (mặc định 20).</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Thời gian giữ khóa xử lý (lease) cho mỗi sự kiện Outbox tính bằng giây (mặc định 60 giây).</summary>
    public int LeaseDurationSeconds { get; set; } = 60;

    /// <summary>Cho phép bật/tắt tác vụ nền Outbox (mặc định tắt ở Production, bật ở Development).</summary>
    public bool WorkerEnabled { get; set; }

    /// <summary>
    /// Kiểm tra sự kiện còn lượt thử lại hay không dựa trên số lần đã thử hiện tại.
    /// </summary>
    public bool CanRetry(int currentRetryCount)
    {
        if (currentRetryCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(currentRetryCount), "Số lần thử không được âm.");
        }

        return currentRetryCount < MaxRetries;
    }

    /// <summary>
    /// Tính khoảng chờ giãn cách (exponential backoff) cho lần thử lại thứ <paramref name="retryAttempt"/> (bắt đầu từ 1).
    /// </summary>
    public TimeSpan GetRetryDelay(int retryAttempt)
    {
        if (retryAttempt < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retryAttempt), "Thứ tự lần thử lại phải bắt đầu từ 1.");
        }

        var rawSeconds = InitialRetryDelaySeconds * Math.Pow(BackoffMultiplier, retryAttempt - 1);
        var cappedSeconds = Math.Min(rawSeconds, MaxRetryDelaySeconds);
        return TimeSpan.FromSeconds(cappedSeconds);
    }

    /// <summary>
    /// Xác thực các giá trị cấu hình Outbox khi khởi động ứng dụng.
    /// </summary>
    public void Validate()
    {
        if (MaxRetries < 0)
        {
            throw new InvalidOperationException("Outbox:MaxRetries phải lớn hơn hoặc bằng 0.");
        }

        if (InitialRetryDelaySeconds <= 0)
        {
            throw new InvalidOperationException("Outbox:InitialRetryDelaySeconds phải lớn hơn 0.");
        }

        if (!double.IsFinite(BackoffMultiplier) || BackoffMultiplier < 1.0)
        {
            throw new InvalidOperationException("Outbox:BackoffMultiplier phải là số hữu hạn lớn hơn hoặc bằng 1.0.");
        }

        if (MaxRetryDelaySeconds < InitialRetryDelaySeconds)
        {
            throw new InvalidOperationException("Outbox:MaxRetryDelaySeconds phải lớn hơn hoặc bằng InitialRetryDelaySeconds.");
        }

        if (PollingIntervalSeconds <= 0)
        {
            throw new InvalidOperationException("Outbox:PollingIntervalSeconds phải lớn hơn 0.");
        }

        if (BatchSize <= 0)
        {
            throw new InvalidOperationException("Outbox:BatchSize phải lớn hơn 0.");
        }

        if (LeaseDurationSeconds <= 0)
        {
            throw new InvalidOperationException("Outbox:LeaseDurationSeconds phải lớn hơn 0.");
        }
    }
}
