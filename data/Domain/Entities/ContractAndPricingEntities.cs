namespace AbcLogistics.Domain.Entities;

// ============================================================
// 3. PHÂN HỆ CẤU HÌNH LOẠI HỒ SƠ & DANH MỤC DỊCH VỤ
// ============================================================

public class DocumentType
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string NumberPrefix { get; set; } = null!;
    public string? RequiredItems { get; set; } // JSONB
    public bool RequiresEsign { get; set; }
    public string? SignRounds { get; set; } // JSONB
    public string Status { get; set; } = "Active";
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ICollection<ApprovalWorkflowVersion> ApprovalWorkflowVersions { get; set; } = new List<ApprovalWorkflowVersion>();
    public ICollection<Contract> Contracts { get; set; } = new List<Contract>();
    public ICollection<PriceList> PriceLists { get; set; } = new List<PriceList>();
    public ICollection<PaymentSheet> PaymentSheets { get; set; } = new List<PaymentSheet>();
}

public class ServiceGroup
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ICollection<Service> Services { get; set; } = new List<Service>();
    public ICollection<PriceList> PriceLists { get; set; } = new List<PriceList>();
}

public class Service
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public long ServiceGroupId { get; set; }
    public string Unit { get; set; } = null!;
    public decimal DefaultTaxRate { get; set; }
    public bool IsMandatoryOnPayment { get; set; }
    public string? Description { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ServiceGroup ServiceGroup { get; set; } = null!;
    public ICollection<ContractService> ContractServices { get; set; } = new List<ContractService>();
    public ICollection<PriceListLine> PriceListLines { get; set; } = new List<PriceListLine>();
    public ICollection<ProductionVolume> ProductionVolumes { get; set; } = new List<ProductionVolume>();
    public ICollection<PaymentSheetLine> PaymentSheetLines { get; set; } = new List<PaymentSheetLine>();
}

// ============================================================
// 4. PHÂN HỆ HỢP ĐỒNG & PHỤ LỤC (HỢP NHẤT)
// ============================================================

public class Contract
{
    public long Id { get; set; }
    public string ContractNumber { get; set; } = null!;
    public long CustomerId { get; set; }
    public long DocumentTypeId { get; set; }
    public bool IsAddendum { get; set; }
    public long? ParentContractId { get; set; }
    public string Name { get; set; } = null!;
    public DateTime? EffectiveDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal? ContractValue { get; set; }
    public string? PaymentTerms { get; set; }
    public string? ServiceTerms { get; set; }
    public string? ChangeTypes { get; set; } // JSONB mảng loại thay đổi nếu là phụ lục
    public string Status { get; set; } = "Draft"; // Draft | UnderReview | RequestEdit | Approved | Active | Rejected | Cancelled | Expired
    public int ContentVersion { get; set; } = 1;
    public string Attachments { get; set; } = "[]"; // JSONB array
    public int Version { get; set; } = 1;
    public long? AssignedAccountantId { get; set; } // Kế toán phụ trách hợp đồng (UC-65)
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Customer Customer { get; set; } = null!;
    public DocumentType DocumentType { get; set; } = null!;
    public Contract? ParentContract { get; set; }
    public ICollection<Contract> ChildAddendumsOrRevisions { get; set; } = new List<Contract>();
    public User? AssignedAccountant { get; set; }
    public User Creator { get; set; } = null!;
    public ICollection<ContractService> ContractServices { get; set; } = new List<ContractService>();
    public ICollection<PriceList> PriceLists { get; set; } = new List<PriceList>();
    public ICollection<PriceList> AddendumPriceLists { get; set; } = new List<PriceList>();
    public ICollection<ProductionPeriod> ProductionPeriods { get; set; } = new List<ProductionPeriod>();
    public ICollection<PaymentSheet> PaymentSheets { get; set; } = new List<PaymentSheet>();
}

public class ContractService
{
    public long Id { get; set; }
    public long ContractId { get; set; }
    public long ServiceId { get; set; }

    // Navigation properties
    public Contract Contract { get; set; } = null!;
    public Service Service { get; set; } = null!;
}

// ============================================================
// 5. PHÂN HỆ BẢNG GIÁ DỊCH VỤ
// ============================================================

public class PriceList
{
    public long Id { get; set; }
    public string PriceListCode { get; set; } = null!;
    public long? CustomerId { get; set; }
    public long? ContractId { get; set; }
    public long? ServiceGroupId { get; set; }
    public long DocumentTypeId { get; set; }
    public int VersionNumber { get; set; } = 1;
    public long? PreviousVersionId { get; set; }
    public long? AddendumId { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | UnderReview | Approved | Active | Rejected | Superseded | Expired
    public string? Note { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public int Version { get; set; } = 1;
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Customer? Customer { get; set; }
    public Contract? Contract { get; set; }
    public ServiceGroup? ServiceGroup { get; set; }
    public DocumentType DocumentType { get; set; } = null!;
    public PriceList? PreviousVersion { get; set; }
    public ICollection<PriceList> SubsequentVersions { get; set; } = new List<PriceList>();
    public Contract? Addendum { get; set; }
    public User Creator { get; set; } = null!;
    public ICollection<PriceListLine> PriceListLines { get; set; } = new List<PriceListLine>();
    public ICollection<PaymentSheet> PaymentSheets { get; set; } = new List<PaymentSheet>();
}

public class PriceListLine
{
    public long Id { get; set; }
    public long PriceListId { get; set; }
    public long ServiceId { get; set; }
    public string Unit { get; set; } = null!;
    public decimal UnitPrice { get; set; }
    public string? Note { get; set; }

    // Navigation properties
    public PriceList PriceList { get; set; } = null!;
    public Service Service { get; set; } = null!;
}
