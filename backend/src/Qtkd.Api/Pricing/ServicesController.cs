using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Identity;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Pricing;

[ApiController]
[Route("api/v1/services")]
public class ServicesController(AppDbContext db, CatalogOperations catalog) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.ServiceCatalogView)]
    public async Task<IActionResult> List(string? q, Guid? group, string? status, CancellationToken ct)
    {
        if (status is not null && status != "Active" && status != "Inactive")
            return CatalogOperations.Error(400, "catalog.invalid_status", "Trạng thái không hợp lệ.");
        var query = catalog.Services;
        if (!string.IsNullOrWhiteSpace(q))
        {
            var text = q.Trim().ToLower();
            query = query.Where(s => s.Code.ToLower().Contains(text) || s.Name.ToLower().Contains(text));
        }
        if (group.HasValue) query = query.Where(s => s.ServiceGroupId == group.Value);
        if (status is not null) query = query.Where(s => s.Status == status);
        return Ok(await query.OrderBy(s => s.GroupName).ThenBy(s => s.Name).ToListAsync(ct));
    }

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.ServiceCatalogView)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await catalog.Services.SingleOrDefaultAsync(s => s.Id == id, ct) is { } row ? Ok(row) : NotFound();

    [HttpPost]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> Create(ServiceInput input, CancellationToken ct) => Save(null, input, ct);

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> Update(Guid id, ServiceInput input, CancellationToken ct) => Save(id, input, ct);

    private Task<IActionResult> Save(Guid? id, ServiceInput input, CancellationToken ct) => catalog.Mutate(async () =>
    {
        var service = id.HasValue ? await db.Set<Service>().SingleOrDefaultAsync(x => x.Id == id, ct) : null;
        if (id.HasValue && service is null) return NotFound();
        var before = service is null ? null : CatalogOperations.Snapshot(service);
        var code = input.Code.Trim().ToUpperInvariant();
        if (service is not null && (service.Code != code || service.UnitOfMeasureId != input.UnitOfMeasureId)
            && await catalog.OperationalServiceIds.ContainsAsync(service.Id, ct))
            return CatalogOperations.Error(409, "catalog.identity_locked", "Dịch vụ đã dùng không được đổi mã hoặc đơn vị tính.");
        var tax = await db.Set<TaxRate>().SingleOrDefaultAsync(t => t.Id == input.TaxRateId, ct);
        var errors = new Dictionary<string, string[]>();
        if (tax is null) errors["taxRateId"] = ["Hãy chọn thuế suất hợp lệ."];
        if (!await db.Set<UnitOfMeasure>().AnyAsync(u => u.Id == input.UnitOfMeasureId, ct))
            errors["unitOfMeasureId"] = ["Hãy chọn đơn vị tính hợp lệ."];
        if (!await db.Set<ServiceGroup>().AnyAsync(g => g.Id == input.ServiceGroupId, ct))
            errors["serviceGroupId"] = ["Hãy chọn nhóm dịch vụ hợp lệ."];
        if (await db.Set<Service>().AnyAsync(s => s.Code == code && s.Id != (id ?? Guid.Empty), ct))
            return Conflict(new { title = "Mã dịch vụ đã tồn tại.", code = "catalog.duplicate", errors = new { code = new[] { "Mã dịch vụ đã tồn tại." } } });
        if (errors.Count > 0) return BadRequest(new { title = "Thông tin dịch vụ không hợp lệ.", errors });
        if (service is null)
        {
            service = new Service { Id = Guid.NewGuid(), Code = code, Name = input.Name.Trim() };
            db.Add(service);
        }
        service.Code = code;
        service.Name = input.Name.Trim();
        service.ServiceGroupId = input.ServiceGroupId;
        service.UnitOfMeasureId = input.UnitOfMeasureId;
        service.TaxRateId = input.TaxRateId;
        service.IsMandatoryOnPayment = input.IsMandatoryOnPayment;
        service.Description = input.Description?.Trim();
        tax!.HasBeenUsed = true;
        catalog.Audit(id.HasValue ? "UpdateService" : "CreateService", "Service", service.Id, before, CatalogOperations.Snapshot(service));
        return id.HasValue ? Ok(new { service.Id }) : CreatedAtAction(nameof(Get), new { id = service.Id }, new { service.Id });
    }, ct);

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> Deactivate(Guid id, CancellationToken ct) => catalog.Mutate(async () =>
    {
        var service = await db.Set<Service>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (service is null) return NotFound();
        if (service.Status == "Inactive") return CatalogOperations.Error(409, "catalog.already_inactive", "Dịch vụ đã ngừng sử dụng.");
        var before = CatalogOperations.Snapshot(service);
        service.Status = "Inactive";
        catalog.Audit("DeactivateService", "Service", id, before, CatalogOperations.Snapshot(service));
        return Ok(new { service.Id, service.Status });
    }, ct);

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.ServiceCatalogManage)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) => catalog.Mutate(async () =>
    {
        var service = await db.Set<Service>().SingleOrDefaultAsync(s => s.Id == id, ct);
        if (service is null) return NotFound();
        if (await catalog.UsedServiceIds.ContainsAsync(id, ct))
            return CatalogOperations.Error(409, "catalog.in_use", "Dịch vụ đã được sử dụng. Hãy chọn Ngừng sử dụng.");
        catalog.Audit("DeleteService", "Service", id, CatalogOperations.Snapshot(service), null);
        db.Remove(service);
        return NoContent();
    }, ct);
}
