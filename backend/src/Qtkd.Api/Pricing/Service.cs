namespace Qtkd.Api.Pricing;

public class Service
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid ServiceGroupId { get; set; }
    public required string Unit { get; set; }
    public decimal DefaultTaxRate { get; set; }
    public bool IsMandatoryOnPayment { get; set; }
    public string? Description { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
