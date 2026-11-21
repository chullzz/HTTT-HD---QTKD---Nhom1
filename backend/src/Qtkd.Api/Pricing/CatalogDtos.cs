using System.ComponentModel.DataAnnotations;

namespace Qtkd.Api.Pricing;

public record ServiceInput(
    [Required, StringLength(30), RegularExpression(@"[A-Za-z0-9][A-Za-z0-9_-]*")] string Code,
    [Required, StringLength(150)] string Name,
    Guid ServiceGroupId, Guid UnitOfMeasureId, Guid TaxRateId,
    bool IsMandatoryOnPayment, [StringLength(2000)] string? Description);
public record UnitInput([Required, StringLength(30)] string Name, [StringLength(2000)] string? Description);
public record TaxInput([Required, StringLength(150)] string Name,
    [Required, Range(typeof(decimal), "0", "1")] decimal? Rate, [StringLength(2000)] string? Description);
public record ServiceDetails
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public Guid ServiceGroupId { get; init; }
    public string GroupName { get; init; } = "";
    public Guid UnitOfMeasureId { get; init; }
    public string Unit { get; init; } = "";
    public Guid TaxRateId { get; init; }
    public decimal DefaultTaxRate { get; init; }
    public bool IsMandatoryOnPayment { get; init; }
    public string? Description { get; init; }
    public string Status { get; init; } = "";
    public bool IsInUse { get; init; }
    public bool IsIdentityLocked { get; init; }
}
public record UnitDetails
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string? Description { get; init; }
    public bool IsNameLocked { get; init; }
}
