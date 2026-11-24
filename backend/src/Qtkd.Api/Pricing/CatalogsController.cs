using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

[ApiController]
[Route("api/v1")]
public class CatalogsController(AppDbContext db, CatalogOperations catalog) : ControllerBase
{
    [HttpGet("service-groups")]
    [RequirePermission(Permissions.ServiceCatalogView)]
    public async Task<IActionResult> Groups(CancellationToken ct) => Ok(await db.Set<ServiceGroup>().AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct));

    [HttpGet("units-of-measure")]
    [RequirePermission(Permissions.ServiceCatalogView)]
    public async Task<IActionResult> Units(CancellationToken ct) => Ok(await catalog.Units.OrderBy(x => x.Name).ToListAsync(ct));

    [HttpPost("units-of-measure")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> CreateUnit(UnitInput input, CancellationToken ct) => SaveUnit(null, input, ct);

    [HttpPut("units-of-measure/{id:guid}")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> UpdateUnit(Guid id, UnitInput input, CancellationToken ct) => SaveUnit(id, input, ct);

    private Task<IActionResult> SaveUnit(Guid? id, UnitInput input, CancellationToken ct) => catalog.Mutate(async () =>
    {
        var unit = id.HasValue ? await db.Set<UnitOfMeasure>().SingleOrDefaultAsync(u => u.Id == id, ct) : null;
        if (id.HasValue && unit is null) return NotFound();
        var before = unit is null ? null : CatalogOperations.Snapshot(unit);
        var name = input.Name.Trim();
        if (unit is not null && unit.Name != name && await db.Set<Service>().AnyAsync(s => s.UnitOfMeasureId == unit.Id && catalog.OperationalServiceIds.Contains(s.Id), ct))
            return CatalogOperations.Error(409, "catalog.unit_name_locked", "Đơn vị tính đã phát sinh nghiệp vụ không được đổi tên.");
        if (await db.Set<UnitOfMeasure>().AnyAsync(u => u.Id != (id ?? Guid.Empty) && u.Name.ToLower() == name.ToLower(), ct))
            return CatalogOperations.Error(409, "catalog.duplicate", "Tên đơn vị tính đã tồn tại.");
        if (unit is null) { unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = name }; db.Add(unit); }
        unit.Name = name;
        unit.Description = input.Description?.Trim();
        catalog.Audit(id.HasValue ? "UpdateUnitOfMeasure" : "CreateUnitOfMeasure", "UnitOfMeasure", unit.Id, before, CatalogOperations.Snapshot(unit));
        return id.HasValue ? Ok(new { unit.Id }) : StatusCode(201, new { unit.Id });
    }, ct);

    [HttpGet("tax-rates")]
    [RequirePermission(Permissions.ServiceCatalogView)]
    public async Task<IActionResult> Taxes(CancellationToken ct) => Ok(await db.Set<TaxRate>().AsNoTracking().OrderBy(x => x.Rate).ThenBy(x => x.Name).ToListAsync(ct));

    [HttpPost("tax-rates")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> CreateTax(TaxInput input, CancellationToken ct) => SaveTax(null, input, ct);

    [HttpPut("tax-rates/{id:guid}")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> UpdateTax(Guid id, TaxInput input, CancellationToken ct) => SaveTax(id, input, ct);

    private Task<IActionResult> SaveTax(Guid? id, TaxInput input, CancellationToken ct) => catalog.Mutate(async () =>
    {
        var tax = id.HasValue ? await db.Set<TaxRate>().SingleOrDefaultAsync(t => t.Id == id, ct) : null;
        if (id.HasValue && tax is null) return NotFound();
        if (input.Rate != decimal.Round(input.Rate!.Value, 4))
            return BadRequest(new { title = "Thuế suất không hợp lệ.", errors = new { rate = new[] { "Thuế suất hỗ trợ tối đa hai chữ số thập phân khi hiển thị phần trăm." } } });
        if (tax is not null && tax.HasBeenUsed && tax.Rate != input.Rate)
            return CatalogOperations.Error(409, "catalog.tax_rate_locked", "Thuế suất đã dùng không được đổi tỷ lệ. Hãy tạo thuế suất mới.");
        var name = input.Name.Trim();
        if (await db.Set<TaxRate>().AnyAsync(t => t.Id != (id ?? Guid.Empty) && t.Name.ToLower() == name.ToLower(), ct))
            return CatalogOperations.Error(409, "catalog.duplicate", "Tên thuế suất đã tồn tại.");
        var before = tax is null ? null : CatalogOperations.Snapshot(tax);
        if (tax is null) { tax = new TaxRate { Id = Guid.NewGuid(), Name = name }; db.Add(tax); }
        tax.Name = name;
        tax.Rate = input.Rate.Value;
        tax.Description = input.Description?.Trim();
        catalog.Audit(id.HasValue ? "UpdateTaxRate" : "CreateTaxRate", "TaxRate", tax.Id, before, CatalogOperations.Snapshot(tax));
        return id.HasValue ? Ok(new { tax.Id }) : StatusCode(201, new { tax.Id });
    }, ct);
}
