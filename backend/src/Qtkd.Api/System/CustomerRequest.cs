namespace Qtkd.Api.System;

public class CustomerRequest
{
    public Guid Id { get; set; }
    public required string RequestCode { get; set; }
    public required string RequestType { get; set; }
    public Guid? CustomerAccountId { get; set; }
    public Guid? CustomerId { get; set; }
    public string? CompanyName { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string? Representative { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public string? PaymentRecordReference { get; set; }
    public required string Content { get; set; }
    public string? Reason { get; set; }
    public string Status { get; set; } = "Submitted";
    public Guid? AssignedTo { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public string Exchanges { get; set; } = "[]"; // JSONB array of customer/accountant exchanges
    public string? ResolutionResult { get; set; }
    public Guid? ResolvedBy { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? CreateKey { get; set; } // Idempotency-Key khi gửi Yêu cầu đăng ký sử dụng dịch vụ (UC-51 bước 4)
    public string? CreateRequestHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
