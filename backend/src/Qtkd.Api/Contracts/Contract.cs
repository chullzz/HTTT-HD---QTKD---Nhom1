namespace Qtkd.Api.Contracts;

public class Contract
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public Guid CustomerId { get; set; }
    public Guid DocumentTypeId { get; set; }
    public bool IsAddendum { get; set; }
    public Guid? ParentContractId { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset? EffectiveDate { get; set; }
    public DateTimeOffset? ExpiryDate { get; set; }
    public decimal? ContractValue { get; set; }
    public string Currency { get; set; } = "VND"; // Mã tiền tệ, hiện hỗ trợ VND và USD
    public string? PaymentTerms { get; set; }
    public string? ServiceTerms { get; set; }
    public string? ChangeTypes { get; set; } // JSONB mảng loại thay đổi nếu là phụ lục
    public ContractStatus Status { get; set; } = ContractStatus.Draft;
    public CustomerConfirmationStatus CustomerConfirmationStatus { get; set; } = CustomerConfirmationStatus.None;
    public DateTimeOffset? ConfirmationSentAt { get; set; }
    public DateTimeOffset? ConfirmationDueAt { get; set; }
    public Guid? ConfirmedBy { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public int? ConfirmedVersion { get; set; }
    public int ContentVersion { get; set; } = 1;
    public string Attachments { get; set; } = "[]"; // JSONB array
    public int Version { get; set; } = 1;
    public Guid? AssignedAccountantId { get; set; }
    public Guid? CreateKey { get; set; } // Idempotency-Key khi tạo Hợp đồng (UC-02 A4.3) hoặc Phụ lục (UC-25 A4.2)
    public string? CreateRequestHash { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>
/// 8 trạng thái hợp đồng chốt theo ADR 0003 và CONTEXT.md:
/// Nháp (Draft), Chờ duyệt (PendingApproval), Yêu cầu sửa (RevisionRequested),
/// Từ chối (Rejected), Đã duyệt (Approved), Hiệu lực (Active), Hết hạn (Expired), Đã hủy (Cancelled).
/// </summary>
public enum ContractStatus
{
    Draft,
    PendingApproval,
    RevisionRequested,
    Rejected,
    Approved,
    Active,
    Expired,
    Cancelled
}

/// <summary>
/// Trạng thái phối hợp xác nhận của Khách hàng trước khi ký điện tử (CONTEXT.md, UC-52, UC-53, UC-54),
/// tách biệt hoàn toàn khỏi trạng thái phê duyệt nội bộ <see cref="ContractStatus"/> (ADR 0003, ADR 0013).
/// </summary>
public enum CustomerConfirmationStatus
{
    None,
    PendingConfirmation,
    Confirmed,
    FeedbackSubmitted
}
