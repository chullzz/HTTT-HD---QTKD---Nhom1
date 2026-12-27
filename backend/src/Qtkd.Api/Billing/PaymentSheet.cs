using Qtkd.Api.Operations;

namespace Qtkd.Api.Billing;

public class PaymentSheet
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public Guid CustomerId { get; set; }
    public Guid ContractId { get; set; }
    public Guid PeriodId { get; set; }
    public Guid DocumentTypeId { get; set; }
    public bool IsAdjustment { get; set; }
    public Guid? OriginalPaymentSheetId { get; set; }
    public string? AdjustmentKind { get; set; } // Adjustment | Cancellation
    public string? AdjustmentReason { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TotalTax { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | WaitingCustomer | CustomerAgreed | CustomerDisputed | Reconciled | PendingApproval | RevisionRequested | Rejected | Approved | Signing | SigningComplete | Published | Expired
    public string? ReconciliationStatus { get; set; }
    public string? EditReason { get; set; }
    public Guid? AssignedTo { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public int Version { get; set; } = 1;
    public Guid? CreateKey { get; set; }
    public string? CreateRequestHash { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Ghi kết quả đối soát của Khách hàng (UC-40): dùng chung cho Cổng khách hàng và Kế toán ghi nhận thủ công.
    /// Nơi gọi đã khóa dòng và kiểm tra bảng đang <c>WaitingCustomer</c>.
    /// </summary>
    public void RecordCustomerDecision(bool agreed, DateTimeOffset now)
    {
        Status = agreed ? PaymentSheetApprovalHandler.CustomerAgreedStatus : PaymentSheetApprovalHandler.CustomerDisputedStatus;
        ReconciliationStatus = agreed ? ReconciliationStatuses.Agreed : ReconciliationStatuses.Disputed;
        Version++;
        UpdatedAt = now;
    }
}
