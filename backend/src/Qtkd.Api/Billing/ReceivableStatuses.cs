namespace Qtkd.Api.Billing;

/// <summary>
/// Trạng thái Công nợ (UC-44). Cột <see cref="Receivable.Status"/> chỉ ghi Outstanding, PartiallyPaid, Settled;
/// Quá hạn tính lúc đọc từ số còn nợ và hạn thanh toán.
/// </summary>
public static class ReceivableStatuses
{
    public const string Outstanding = "Outstanding";
    public const string PartiallyPaid = "PartiallyPaid";
    public const string Settled = "Settled";
    public const string Overdue = "Overdue";

    public static readonly IReadOnlyList<string> All = [Outstanding, PartiallyPaid, Settled, Overdue];

    private static readonly TimeSpan VnOffset = TimeSpan.FromHours(7);

    /// <summary>Lấy điều kiện đúng đầu tiên: hết nợ, quá hạn, đã trả một phần, chưa trả. Đúng ngày hạn thì chưa quá hạn.</summary>
    public static string Resolve(decimal remaining, decimal paid, DateTimeOffset dueDate, DateTimeOffset now) =>
        remaining <= 0 ? Settled
        : ToDueDay(dueDate) < TodayInVietnam(now) ? Overdue
        : paid > 0 ? PartiallyPaid
        : Outstanding;

    public static DateOnly TodayInVietnam(DateTimeOffset now) => DateOnly.FromDateTime(now.ToOffset(VnOffset).DateTime);

    /// <summary>Hạn thanh toán là một ngày, lưu 00:00 UTC của đúng ngày đó.</summary>
    public static DateTimeOffset ToStoredDueDate(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    public static DateOnly ToDueDay(DateTimeOffset dueDate) => DateOnly.FromDateTime(dueDate.UtcDateTime);
}
