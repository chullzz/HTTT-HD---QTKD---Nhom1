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
    public required string Content { get; set; }
    public string? Reason { get; set; }
    public string Status { get; set; } = "Submitted";
    public Guid? AssignedTo { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
