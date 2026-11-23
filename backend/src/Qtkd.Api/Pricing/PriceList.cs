namespace Qtkd.Api.Pricing;

public class PriceList
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? ContractId { get; set; }
    public Guid? ServiceGroupId { get; set; }
    public Guid DocumentTypeId { get; set; }
    public int VersionNumber { get; set; } = 1;
    public Guid? PreviousVersionId { get; set; }
    public Guid? AddendumId { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | PendingApproval | Approved | Active | Rejected | Superseded | Expired
    public string? Note { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public int Version { get; set; } = 1;
    public Guid? CreateKey { get; set; }
    public string? CreateRequestHash { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
