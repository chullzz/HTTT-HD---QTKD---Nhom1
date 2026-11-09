namespace Qtkd.Api.Billing;

public class Receivable
{
    public Guid Id { get; set; }
    public Guid PaymentSheetId { get; set; }
    public Guid CustomerId { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public DateTimeOffset DueDate { get; set; }
    public string Status { get; set; } = "Outstanding"; // Outstanding | PartiallyPaid | Settled | Overdue
    public string PaymentRecords { get; set; } = "[]"; // JSONB array of payments
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}
