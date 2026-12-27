namespace Qtkd.Api.Billing;

/// <summary>Bộ lọc Công nợ đã kiểm tra; khoảng hạn thanh toán gồm cả hai đầu.</summary>
public sealed record ReceivableFilter(Guid? CustomerId, string? Status, DateOnly? DueFrom, DateOnly? DueTo);

/// <param name="Totals">Tổng của các khoản khớp bộ lọc.</param>
/// <param name="CustomerOptions">Mọi Khách hàng có Công nợ, không phụ thuộc bộ lọc; rỗng nghĩa là chưa có Công nợ nào.</param>
public sealed record ReceivableListResponse(
    ReceivableTotals Totals,
    IReadOnlyList<ReceivableCustomerSummary> Customers,
    IReadOnlyList<ReceivableListItem> Items,
    IReadOnlyList<ReceivableCustomerOption> CustomerOptions);

public sealed record ReceivableTotals(decimal TotalAmount, decimal PaidAmount, decimal RemainingAmount, decimal OverdueAmount);

/// <param name="NearestDueDate">Hạn sớm nhất trong các khoản còn nợ; <c>null</c> nếu không còn nợ.</param>
public sealed record ReceivableCustomerSummary(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    decimal OverdueAmount,
    DateOnly? NearestDueDate);

public sealed record ReceivableListItem(
    Guid Id,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateOnly DueDate,
    string Status);

public sealed record ReceivableCustomerOption(Guid Id, string Code, string Name);

public sealed record ReceivableDetail(
    Guid Id,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid PaymentSheetId,
    string PaymentSheetCode,
    string PeriodName,
    string ContractCode,
    string ContractName,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateOnly DueDate,
    string Status,
    IReadOnlyList<ReceivablePayment> Payments);

/// <summary>Một lần thanh toán để hiển thị; không trả đường dẫn tệp và khóa chống gửi trùng.</summary>
public sealed record ReceivablePayment(
    DateOnly PaidOn,
    decimal Amount,
    string? Method,
    string? DocumentNumber,
    string? Note,
    IReadOnlyList<ReceivablePaymentFile> Attachments,
    string? RecordedByName,
    DateTimeOffset? RecordedAt);
