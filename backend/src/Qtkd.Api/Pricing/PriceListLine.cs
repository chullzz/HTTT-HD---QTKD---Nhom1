namespace Qtkd.Api.Pricing;

public class PriceListLine
{
    public Guid Id { get; set; }
    public Guid PriceListId { get; set; }
    public Guid ServiceId { get; set; }
    public required string Unit { get; set; }
    public decimal UnitPrice { get; set; }
    public string? Note { get; set; }
}
