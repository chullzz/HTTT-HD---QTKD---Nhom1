using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Billing;
using Qtkd.Api.Contracts;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Pricing;

public sealed class CatalogOperations(AppDbContext db, ICurrentUser user, ILogger<CatalogOperations> logger)
{
    public IQueryable<Guid> OperationalServiceIds => db.Set<PriceListLine>().Select(x => x.ServiceId)
        .Union(db.Set<ProductionVolume>().Select(x => x.ServiceId))
        .Union(db.Set<PaymentSheetLine>().Select(x => x.ServiceId));

    public IQueryable<Guid> UsedServiceIds => OperationalServiceIds.Union(db.Set<ContractService>().Select(x => x.ServiceId));

    public IQueryable<ServiceDetails> Services =>
        from s in db.Set<Service>().AsNoTracking()
        join g in db.Set<ServiceGroup>() on s.ServiceGroupId equals g.Id
        join u in db.Set<UnitOfMeasure>() on s.UnitOfMeasureId equals u.Id
        join t in db.Set<TaxRate>() on s.TaxRateId equals t.Id
        select new ServiceDetails
        {
            Id = s.Id,
            Code = s.Code,
            Name = s.Name,
            ServiceGroupId = g.Id,
            GroupName = g.Name,
            UnitOfMeasureId = u.Id,
            Unit = u.Name,
            TaxRateId = t.Id,
            DefaultTaxRate = t.Rate,
            IsMandatoryOnPayment = s.IsMandatoryOnPayment,
            Description = s.Description,
            Status = s.Status,
            IsInUse = UsedServiceIds.Contains(s.Id),
            IsIdentityLocked = OperationalServiceIds.Contains(s.Id)
        };

    public IQueryable<UnitDetails> Units => db.Set<UnitOfMeasure>().AsNoTracking()
        .Select(u => new UnitDetails
        {
            Id = u.Id,
            Name = u.Name,
            Description = u.Description,
            IsNameLocked = db.Set<Service>().Any(s => s.UnitOfMeasureId == u.Id && OperationalServiceIds.Contains(s.Id))
        });

    public static object Snapshot<T>(T value) => JsonSerializer.SerializeToElement(value);

    public void Audit(string action, string entityType, Guid id, object? before, object? after)
        => db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = action,
            EntityType = entityType,
            EntityId = id,
            ChangesJson = JsonSerializer.Serialize(new { before, after })
        });

    // Các chỉnh sửa danh mục được tuần tự hóa để việc chọn thuế và khóa tỷ lệ không chạy đua.
    // Ghi dữ liệu và nhật ký bằng một SaveChanges trong cùng transaction.
    public async Task<IActionResult> Mutate(Func<Task<IActionResult>> action, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(300030)", ct);
            var result = await action();
            if (result is ObjectResult { StatusCode: >= 400 } || result is StatusCodeResult { StatusCode: >= 400 })
                return result;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Error(409, "catalog.duplicate", "Mã hoặc tên đã tồn tại trong danh mục.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return Error(409, "catalog.in_use", "Dữ liệu đã được sử dụng hoặc mục được chọn không còn tồn tại. Dịch vụ đã dùng chỉ được ngừng sử dụng.");
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException)
        {
            logger.LogError(ex, "Catalog mutation failed");
            return Error(500, "catalog.save_failed", "Không thể lưu danh mục. Vui lòng thử lại.");
        }
    }

    public static ObjectResult Error(int status, string code, string title) => new(new { status, code, title }) { StatusCode = status };
}
