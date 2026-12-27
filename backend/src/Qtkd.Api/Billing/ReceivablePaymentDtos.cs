namespace Qtkd.Api.Billing;

/// <summary>
/// Biểu mẫu Ghi nhận thanh toán (UC-45). Số tiền và ngày nhận dạng chuỗi rồi tự kiểm tra
/// để lỗi trả về bằng tiếng Việt và nằm đúng ô.
/// </summary>
public sealed class RecordReceivablePaymentRequest
{
    /// <summary>Số thập phân dùng dấu chấm, không có dấu phân cách hàng nghìn, ví dụ <c>1500000.50</c>.</summary>
    public string? Amount { get; set; }

    /// <summary>Ngày thanh toán, dạng yyyy-MM-dd.</summary>
    public string? PaidAt { get; set; }

    public string? Method { get; set; }
    public string? DocumentNumber { get; set; }
    public string? Note { get; set; }
    public List<IFormFile>? Files { get; set; }
}

public static class ReceivablePaymentMethods
{
    public const string BankTransfer = "BankTransfer";
    public const string Cash = "Cash";

    public static readonly IReadOnlyList<string> All = [BankTransfer, Cash];
}

/// <param name="Receivable">Số đã thu, số còn nợ và trạng thái tại thời điểm trả lời.</param>
public sealed record RecordedReceivablePayment(ReceivablePaymentReceipt Payment, PaymentSheetReceivable Receivable);

/// <summary>Khoản thanh toán vừa ghi; không trả đường dẫn tệp và khóa chống gửi trùng.</summary>
public sealed record ReceivablePaymentReceipt(
    Guid? Id,
    DateOnly PaidOn,
    decimal Amount,
    string? Method,
    string? DocumentNumber,
    string? Note,
    IReadOnlyList<ReceivablePaymentFile> Attachments,
    DateTimeOffset? RecordedAt)
{
    public static ReceivablePaymentReceipt From(ReceivablePaymentRecord record) => new(
        record.Id,
        ReceivableStatuses.ToDueDay(record.PaidAt),
        record.Amount,
        record.Method,
        record.DocumentNumber,
        record.Note,
        ReceivablePaymentFile.ListFrom(record),
        record.RecordedAt);
}

public sealed record ReceivablePaymentFile(Guid Id, string FileName, long SizeBytes)
{
    public static IReadOnlyList<ReceivablePaymentFile> ListFrom(ReceivablePaymentRecord record) =>
        [.. (record.Attachments ?? []).Select(a => new ReceivablePaymentFile(a.Id, a.FileName, a.SizeBytes))];
}

public sealed record RecordReceivablePaymentResult(
    int StatusCode,
    RecordedReceivablePayment? Data = null,
    string? ErrorTitle = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    decimal? RemainingAmount = null);
