namespace Qtkd.Api.Billing;

public class PaymentSheetLine
{
    public Guid Id { get; set; }
    public Guid PaymentSheetId { get; set; }
    public Guid ServiceId { get; set; }
    public Guid PriceListId { get; set; }
    public required string Unit { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal? PreviousQuantity { get; set; }
    public decimal? PreviousUnitPrice { get; set; }
}
