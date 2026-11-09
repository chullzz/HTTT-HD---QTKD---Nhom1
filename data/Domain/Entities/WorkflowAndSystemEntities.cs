namespace AbcLogistics.Domain.Entities;

// ============================================================
// 9. PHÂN HỆ QUY TRÌNH PHÊ DUYỆT ĐỘNG (WORKFLOW ENGINE)
// ============================================================

public class ApprovalWorkflowVersion
{
    public long Id { get; set; }
    public long DocumentTypeId { get; set; }
    public int VersionNumber { get; set; }
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | Active | Inactive
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public DocumentType DocumentType { get; set; } = null!;
    public User Creator { get; set; } = null!;
    public ICollection<ApprovalWorkflowStep> Steps { get; set; } = new List<ApprovalWorkflowStep>();
    public ICollection<ApprovalProcess> ApprovalProcesses { get; set; } = new List<ApprovalProcess>();
}

public class ApprovalWorkflowStep
{
    public long Id { get; set; }
    public long WorkflowVersionId { get; set; }
    public int StepOrder { get; set; }
    public string Name { get; set; } = null!;
    public string AssigneeType { get; set; } = null!; // SpecificUser | DepartmentHead
    public long? AssigneeUserId { get; set; }
    public long? AssigneeDepartmentId { get; set; }
    public bool AllowApprove { get; set; } = true;
    public bool AllowReject { get; set; } = true;
    public bool AllowRequestEdit { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public ApprovalWorkflowVersion WorkflowVersion { get; set; } = null!;
    public User? AssigneeUser { get; set; }
    public Department? AssigneeDepartment { get; set; }
    public ICollection<ApprovalProcess> ActiveApprovalProcesses { get; set; } = new List<ApprovalProcess>();
}

public class ApprovalProcess
{
    public long Id { get; set; }
    public long WorkflowVersionId { get; set; }
    public string DocumentType { get; set; } = null!; // Contract | Addendum | PriceList | PaymentSheet | AdjustmentDossier
    public long DocumentId { get; set; }
    public long? CurrentStepId { get; set; }
    public long? CurrentAssigneeId { get; set; } // Phục vụ UC-04, APR-01
    public string Status { get; set; } = "InProgress"; // InProgress | Completed | Cancelled | Rejected
    public long SubmittedBy { get; set; }
    public string? SubmittedNote { get; set; }
    public string IdempotencyKey { get; set; } = null!;
    public string StepsHistory { get; set; } = "[]"; // JSONB array of step execution history
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    // Navigation properties
    public ApprovalWorkflowVersion WorkflowVersion { get; set; } = null!;
    public ApprovalWorkflowStep? CurrentStep { get; set; }
    public User? CurrentAssignee { get; set; }
    public User Submitter { get; set; } = null!;
}

// ============================================================
// 10. PHÂN HỆ KÝ ĐIỆN TỬ
// ============================================================

public class EsignSession
{
    public long Id { get; set; }
    public string DocumentType { get; set; } = null!; // Contract | Addendum | PaymentSheet
    public long DocumentId { get; set; }
    public string PdfFilePath { get; set; } = null!;
    public string PdfHash { get; set; } = null!;
    public string? ExternalTransactionId { get; set; }
    public string IdempotencyKey { get; set; } = null!;
    public string Status { get; set; } = "PendingSend"; // PendingSend | InProgress | Completed | Failed | Cancelled
    public string? FailureReason { get; set; }
    public int RetryCount { get; set; }
    public long? PreviousSessionId { get; set; }
    public string SignRounds { get; set; } = "[]"; // JSONB array of sign rounds
    public long CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Navigation properties
    public EsignSession? PreviousSession { get; set; }
    public ICollection<EsignSession> RetrySessions { get; set; } = new List<EsignSession>();
    public User Creator { get; set; } = null!;
}

// ============================================================
// 11. PHÂN HỆ HẠ TẦNG HỆ THỐNG (NOTIFICATIONS, OUTBOX, AUDIT)
// ============================================================

public class Notification
{
    public long Id { get; set; }
    public long? RecipientUserId { get; set; }
    public long? RecipientCustomerAccountId { get; set; }
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string NotificationType { get; set; } = null!; // ApprovalRequired | SigningRequired | Reconciliation | General
    public string? RelatedEntityType { get; set; } // Contract | Addendum | PriceList | PaymentSheet | ProductionPeriod
    public long? RelatedEntityId { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public User? RecipientUser { get; set; }
    public CustomerAccount? RecipientCustomerAccount { get; set; }
}

public class OutboxEvent
{
    public long Id { get; set; }
    public string EventType { get; set; } = null!;
    public string Payload { get; set; } = null!; // JSONB
    public string? RelatedEntityType { get; set; }
    public long? RelatedEntityId { get; set; }
    public string Status { get; set; } = "Pending"; // Pending | Sent | Failed
    public int RetryCount { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public long? CustomerAccountId { get; set; }
    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public long EntityId { get; set; }
    public string? EntityCode { get; set; }
    public string? StatusBefore { get; set; }
    public string? StatusAfter { get; set; }
    public string? ChangesJson { get; set; } // JSONB
    public string? Note { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation properties
    public User? User { get; set; }
    public CustomerAccount? CustomerAccount { get; set; }
}
