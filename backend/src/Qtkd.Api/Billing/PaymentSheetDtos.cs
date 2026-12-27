namespace Qtkd.Api.Billing;

public sealed record PaymentSheetCalculationRequest(Guid CustomerId, Guid ContractId, Guid PeriodId);

public sealed record MissingServicePriceItem(
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    string OccurrenceDate);

public sealed record PaymentSheetLineItem(
    Guid Id,
    Guid ServiceId,
    string ServiceCode,
    string ServiceName,
    Guid PriceListId,
    string PriceListCode,
    int PriceListVersionNumber,
    string Unit,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal TaxRate,
    decimal TaxAmount,
    decimal? PreviousQuantity = null,
    decimal? PreviousUnitPrice = null);

public sealed record PaymentSheetAdjustmentPreviewRequest(string? AdjustmentKind);

public sealed record PaymentSheetAdjustmentRequest(string? AdjustmentKind, string? Reason);

public sealed record PaymentSheetAdjustmentPreview(
    Guid OriginalPaymentSheetId,
    string OriginalPaymentSheetCode,
    string AdjustmentKind,
    decimal PreviousSubtotal,
    decimal PreviousTotalTax,
    decimal PreviousGrandTotal,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    IReadOnlyList<PaymentSheetLineItem> Lines);

public sealed record PaymentSheetRelatedAdjustment(
    Guid Id,
    string Code,
    string? AdjustmentKind,
    string? AdjustmentReason,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record PaymentSheetPreviewResponse(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    IReadOnlyList<PaymentSheetLineItem> Lines);

public sealed record PaymentSheetListItem(
    Guid Id,
    string Code,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid ContractId,
    string ContractCode,
    Guid PeriodId,
    string PeriodName,
    string Status,
    string? ReconciliationStatus,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    int LineCount,
    Guid CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt);

public sealed record PaymentSheetAttachmentItem(Guid Id, string FileName, long SizeBytes);

public sealed record EditPaymentSheetLineInput(Guid LineId, decimal Quantity, decimal UnitPrice);

public sealed record EditPaymentSheetRequest(int ExpectedVersion, string EditReason, IReadOnlyList<EditPaymentSheetLineInput> Lines);

public sealed record SendReconciliationRequest(string Format, string? Note, int ExpectedVersion);

public sealed record PaymentSheetDetail(
    Guid Id,
    string Code,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid ContractId,
    string ContractCode,
    string ContractName,
    Guid PeriodId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    string Status,
    string? ReconciliationStatus,
    bool IsAdjustment,
    decimal Subtotal,
    decimal TotalTax,
    decimal GrandTotal,
    int Version,
    Guid CreatedBy,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<PaymentSheetLineItem> Lines,
    Guid? ApprovalInstanceId,
    string? AdjustmentKind,
    string? AdjustmentReason,
    Guid? OriginalPaymentSheetId,
    string? OriginalPaymentSheetCode,
    IReadOnlyList<PaymentSheetRelatedAdjustment> Adjustments,
    string? PaymentTerms,
    PaymentSheetSigningOutcome? Signing,
    PaymentSheetReceivable? Receivable,
    string? EditReason = null,
    IReadOnlyList<PaymentSheetAttachmentItem>? Attachments = null,
    IReadOnlyList<PaymentSheetCustomerFeedback>? CustomerFeedbacks = null);

/// <summary>Phản hồi báo sai Khách hàng gửi từ Cổng khách hàng cho Bảng thanh toán (UC-54, UC-40 A9).</summary>
public sealed record PaymentSheetCustomerFeedback(
    Guid Id,
    string RequestCode,
    string FeedbackTypeLabel,
    string? TargetSection,
    string Content,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PaymentSheetAttachmentItem> Attachments);

/// <summary>Kết quả Phiên ký gần nhất của Bảng thanh toán (UC-42 bước 2).</summary>
public sealed record PaymentSheetSigningOutcome(Guid SessionId, string Status, IReadOnlyList<PaymentSheetSigningRound> Rounds);

public sealed record PaymentSheetSigningRound(int Order, string Party, string SignerName, string Status, DateTimeOffset? SignedAt);

/// <summary>Khoản Công nợ của Bảng thanh toán đã phát hành; <see cref="Status"/> đã tính Quá hạn tại thời điểm đọc.</summary>
public sealed record PaymentSheetReceivable(
    Guid Id,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateOnly DueDate,
    string Status)
{
    public static PaymentSheetReceivable From(Receivable receivable, DateTimeOffset now) => new(
        receivable.Id,
        receivable.TotalAmount,
        receivable.PaidAmount,
        receivable.RemainingAmount,
        ReceivableStatuses.ToDueDay(receivable.DueDate),
        ReceivableStatuses.Resolve(receivable.RemainingAmount, receivable.PaidAmount, receivable.DueDate, now));
}

/// <param name="DueDate">Hạn thanh toán, dạng yyyy-MM-dd.</param>
public sealed record PublishPaymentSheetRequest(string? DueDate);

public sealed record PaymentSheetLookupCustomer(Guid Id, string Code, string Name);

public sealed record PaymentSheetLookupContract(
    Guid Id,
    string Code,
    string Name,
    Guid CustomerId,
    string Status,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset? ExpiryDate);

public sealed record PaymentSheetLookupPeriod(
    Guid Id,
    Guid ContractId,
    string PeriodName,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    bool IsLocked,
    string ReconciliationStatus,
    Guid? ExistingPaymentSheetId,
    string? ExistingPaymentSheetCode);

public sealed record PaymentSheetLookupsResponse(
    IReadOnlyList<PaymentSheetLookupCustomer> Customers,
    IReadOnlyList<PaymentSheetLookupContract> Contracts,
    IReadOnlyList<PaymentSheetLookupPeriod> Periods);
