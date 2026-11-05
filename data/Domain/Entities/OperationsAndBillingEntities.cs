namespace AbcLogistics.Domain.Entities;

// ============================================================
// 6. PHÂN HỆ SẢN LƯỢNG THỰC TẾ
// ============================================================

public class ProductionPeriod
{
    public long Id { get; set; }
    public long ContractId { get; set; }
    public string PeriodName { get; set; } = null!;
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public bool IsLocked { get; set; }
    public long? LockedBy { get; set; }
    public DateTime? LockedAt { get; set; }
    public string ReconciliationStatus { get; set; } = "PendingReconciliation"; // PendingReconciliation | WaitingCustomer | CustomerAgreed | CustomerDisputed | PendingReReconciliation
    public string ReconciliationLog { get; set; } = "[]"; // JSONB array of reconciliation history
    public string Warnings { get; set; } = "[]"; // JSONB array of warnings
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Contract Contract { get; set; } = null!;
    public User? LockedByUser { get; set; }
    public ICollection<ProductionVolume> ProductionVolumes { get; set; } = new List<ProductionVolume>();
    public ICollection<PaymentSheet> PaymentSheets { get; set; } = new List<PaymentSheet>();
}

public class ProductionVolume
{
    public long Id { get; set; }
    public long PeriodId { get; set; }
    public long ServiceId { get; set; }
    public DateTime OccurrenceDate { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = null!;
    public string? DocumentNumber { get; set; }
    public DateTime? DocumentDate { get; set; }
    public string? AdjustmentReason { get; set; }
    public decimal? PreviousQuantity { get; set; }
    public long? AdjustedBy { get; set; }
    public DateTime? AdjustedAt { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ProductionPeriod Period { get; set; } = null!;
    public Service Service { get; set; } = null!;
    public User? Adjuster { get; set; }
    public User Creator { get; set; } = null!;
}

// ============================================================
// 7. PHÂN HỆ BẢNG THANH TOÁN (HỢP NHẤT ĐIỀU CHỈNH)
// ============================================================

public class PaymentSheet
{
    public long Id { get; set; }
    public string PaymentSheetNumber { get; set; } = null!;
    public long CustomerId { get; set; }
    public long ContractId { get; set; }
    public long PeriodId { get; set; }
    public long PriceListId { get; set; }
    public long DocumentTypeId { get; set; }
    public bool IsAdjustment { get; set; }
    public long? OriginalPaymentSheetId { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TotalTax { get; set; }
    public decimal GrandTotal { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | WaitingCustomer | CustomerAgreed | CustomerDisputed | Reconciled | UnderReview | RequestEdit | Approved | SigningComplete | Published | Expired
    public string? ReconciliationStatus { get; set; }
    public string? EditReason { get; set; }
    public long? AssignedTo { get; set; } // Kế toán được giao lập (UC-50, UC-65)
    public string Attachments { get; set; } = "[]"; // JSONB array (bao gồm PDF đã ký)
    public int Version { get; set; } = 1;
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Customer Customer { get; set; } = null!;
    public Contract Contract { get; set; } = null!;
    public ProductionPeriod Period { get; set; } = null!;
    public PriceList PriceList { get; set; } = null!;
    public DocumentType DocumentType { get; set; } = null!;
    public PaymentSheet? OriginalPaymentSheet { get; set; }
    public ICollection<PaymentSheet> AdjustmentSheets { get; set; } = new List<PaymentSheet>();
    public User? Assignee { get; set; }
    public User Creator { get; set; } = null!;
    public ICollection<PaymentSheetLine> Lines { get; set; } = new List<PaymentSheetLine>();
    public Receivable? Receivable { get; set; } // 1:1
}

public class PaymentSheetLine
{
    public long Id { get; set; }
    public long PaymentSheetId { get; set; }
    public long ServiceId { get; set; }
    public string Unit { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; } // Snapshot tại thời điểm tính (PAY-03)
    public decimal LineTotal { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal? PreviousQuantity { get; set; }
    public decimal? PreviousUnitPrice { get; set; }

    // Navigation properties
    public PaymentSheet PaymentSheet { get; set; } = null!;
    public Service Service { get; set; } = null!;
}

// ============================================================
// 8. PHÂN HỆ CÔNG NỢ KHÁCH HÀNG
// ============================================================

public class Receivable
{
    public long Id { get; set; }
    public long PaymentSheetId { get; set; } // 1:1
    public long CustomerId { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public DateTime DueDate { get; set; }
    public string Status { get; set; } = "Outstanding"; // Outstanding | PartiallyPaid | Settled | Overdue
    public string PaymentRecords { get; set; } = "[]"; // JSONB array of payments (UC-45)
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public PaymentSheet PaymentSheet { get; set; } = null!;
    public Customer Customer { get; set; } = null!;
}
