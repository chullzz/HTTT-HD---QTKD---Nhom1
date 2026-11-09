namespace AbcLogistics.Domain.Entities;

// ============================================================
// 1. PHÂN HỆ QUẢN TRỊ HỆ THỐNG, TÀI KHOẢN & PHIÊN ĐĂNG NHẬP
// ============================================================

public class Department
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<ApprovalWorkflowStep> ApprovalWorkflowSteps { get; set; } = new List<ApprovalWorkflowStep>();
}

public class Role
{
    public long Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string Permissions { get; set; } = "{}"; // JSONB module:actions
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ICollection<User> Users { get; set; } = new List<User>();
}

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string FullName { get; set; } = null!;
    public string? Phone { get; set; }
    public long DepartmentId { get; set; }
    public string JobTitle { get; set; } = null!;
    public long RoleId { get; set; }
    public string Status { get; set; } = "Active";
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Department Department { get; set; } = null!;
    public Role Role { get; set; } = null!;
    public ICollection<UserSession> UserSessions { get; set; } = new List<UserSession>();
    public ICollection<Customer> CreatedCustomers { get; set; } = new List<Customer>();
    public ICollection<Contract> CreatedContracts { get; set; } = new List<Contract>();
    public ICollection<Contract> AssignedAccountantContracts { get; set; } = new List<Contract>();
    public ICollection<PriceList> CreatedPriceLists { get; set; } = new List<PriceList>();
    public ICollection<ProductionVolume> CreatedProductionVolumes { get; set; } = new List<ProductionVolume>();
    public ICollection<PaymentSheet> CreatedPaymentSheets { get; set; } = new List<PaymentSheet>();
    public ICollection<PaymentSheet> AssignedPaymentSheets { get; set; } = new List<PaymentSheet>();
    public ICollection<ApprovalProcess> SubmittedApprovalProcesses { get; set; } = new List<ApprovalProcess>();
    public ICollection<ApprovalProcess> AssignedApprovalProcesses { get; set; } = new List<ApprovalProcess>();
    public ICollection<CustomerRequest> AssignedCustomerRequests { get; set; } = new List<CustomerRequest>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
}

public class UserSession
{
    public long Id { get; set; }
    public string UserType { get; set; } = null!; // InternalUser | CustomerPortal
    public long? UserId { get; set; }
    public long? CustomerAccountId { get; set; }
    public string AccessTokenHash { get; set; } = null!;
    public string RefreshTokenHash { get; set; } = null!;
    public string? IpAddress { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public User? User { get; set; }
    public CustomerAccount? CustomerAccount { get; set; }
}

// ============================================================
// 2. PHÂN HỆ KHÁCH HÀNG & CỔNG PORTAL
// ============================================================

public class Customer
{
    public long Id { get; set; }
    public string CustomerCode { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string TaxCode { get; set; } = null!;
    public string Address { get; set; } = null!;
    public string Representative { get; set; } = null!;
    public string ContactInfo { get; set; } = null!;
    public string Status { get; set; } = "Active"; // Active | Suspended
    public string? SuspensionReason { get; set; }
    public int Version { get; set; } = 1;
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public User Creator { get; set; } = null!;
    public CustomerAccount? CustomerAccount { get; set; } // 1:1
    public ICollection<Contract> Contracts { get; set; } = new List<Contract>();
    public ICollection<PriceList> PriceLists { get; set; } = new List<PriceList>();
    public ICollection<PaymentSheet> PaymentSheets { get; set; } = new List<PaymentSheet>();
    public ICollection<Receivable> Receivables { get; set; } = new List<Receivable>();
    public ICollection<CustomerRequest> CustomerRequests { get; set; } = new List<CustomerRequest>();
}

public class CustomerAccount
{
    public long Id { get; set; }
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string CompanyName { get; set; } = null!;
    public string TaxCode { get; set; } = null!;
    public string? Phone { get; set; }
    public string ContactName { get; set; } = null!;
    public long? CustomerId { get; set; } // Nullable, 1:1
    public string Status { get; set; } = "PendingVerification"; // PendingVerification | Active | Locked
    public string? ActivationTokenHash { get; set; }
    public DateTime? ActivationExpiresAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public Customer? Customer { get; set; }
    public ICollection<UserSession> UserSessions { get; set; } = new List<UserSession>();
    public ICollection<CustomerRequest> CustomerRequests { get; set; } = new List<CustomerRequest>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
    public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
}

public class CustomerRequest
{
    public long Id { get; set; }
    public string RequestCode { get; set; } = null!;
    public string RequestType { get; set; } = null!; // Registration | ContractChange | Feedback | DebtRecon
    public long? CustomerAccountId { get; set; }
    public long? CustomerId { get; set; }
    public string? CompanyName { get; set; }
    public string? TaxCode { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? RelatedEntityType { get; set; } // Contract | Addendum | PaymentSheet | Receivable
    public long? RelatedEntityId { get; set; }
    public string Content { get; set; } = null!;
    public string? Reason { get; set; }
    public string Status { get; set; } = "Submitted"; // Submitted | Processing | Resolved | Rejected | Closed
    public long? AssignedTo { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array of attachments
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public CustomerAccount? CustomerAccount { get; set; }
    public Customer? Customer { get; set; }
    public User? Assignee { get; set; }
}
