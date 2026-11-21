namespace Qtkd.Api.Pricing;

public class TaxRate
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public decimal Rate { get; set; }
    public string? Description { get; set; }
    // Không mở khóa tỷ lệ khi Dịch vụ chuyển sang thuế khác hoặc bị xóa.
    public bool HasBeenUsed { get; set; }
}
