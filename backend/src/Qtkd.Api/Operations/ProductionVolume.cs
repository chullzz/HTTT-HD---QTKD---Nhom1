namespace Qtkd.Api.Operations;

public class ProductionVolume
{
    public Guid Id { get; set; }
    public Guid PeriodId { get; set; }
    public Guid ServiceId { get; set; }
    public DateTimeOffset OccurrenceDate { get; set; }
    public decimal Quantity { get; set; }
    public required string Unit { get; set; }
    public string? DocumentNumber { get; set; }
    public DateTimeOffset? DocumentDate { get; set; }
    public string? AdjustmentReason { get; set; }
    public decimal? PreviousQuantity { get; set; }
    public Guid? AdjustedBy { get; set; }
    public DateTimeOffset? AdjustedAt { get; set; }
    public string Attachments { get; set; } = "[]"; // JSONB array
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
