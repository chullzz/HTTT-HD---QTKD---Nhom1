using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Customers;

public record UpdateCustomerInput(string? Name, string? TaxCode, string? Address, string? Representative,
    string? Position, string? ContactPerson, string? Phone, string? Email, int Version);
public record ChangeCustomerStatusInput(string? Reason, int Version);
public record CustomerMutationResult(int Status = 200, string? Code = null, string? Title = null,
    Dictionary<string, string[]>? Errors = null, ExistingCustomer? ExistingCustomer = null);

public sealed class CustomerOperations(AppDbContext db, ICurrentUser user, ILogger<CustomerOperations> logger)
{
    public Task<CustomerMutationResult> Update(Guid id, UpdateCustomerInput request, CancellationToken ct)
    {
        var input = CustomerInputRules.Normalize(new(request.Name, request.TaxCode, request.Address,
            request.Representative, request.Position, request.ContactPerson, request.Phone, request.Email));
        var errors = CustomerInputRules.Validate(input);
        ValidateVersion(request.Version, errors);
        if (errors.Count > 0)
            return Task.FromResult(Invalid(errors));

        return Mutate(async () =>
        {
            var customer = await db.Set<Customer>().SingleOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return NotFound();

            var before = Fields(customer);
            var after = new Dictionary<string, string?>
            {
                ["name"] = input.Name,
                ["taxCode"] = input.TaxCode,
                ["address"] = input.Address,
                ["representative"] = input.Representative,
                ["position"] = input.Position,
                ["contactPerson"] = input.ContactPerson,
                ["phone"] = input.Phone,
                ["email"] = input.Email
            };
            var changed = before.Keys.Where(key => before[key] != after[key]).ToArray();
            if (changed.Length == 0) return new();
            if (customer.Version != request.Version) return VersionConflict();

            var existing = await FindExisting(input.TaxCode!, id, ct);
            if (existing is not null) return Duplicate(existing);

            customer.Name = input.Name!;
            customer.TaxCode = input.TaxCode!;
            customer.Address = input.Address!;
            customer.Representative = input.Representative!;
            customer.Position = input.Position;
            customer.ContactPerson = input.ContactPerson!;
            customer.Phone = input.Phone!;
            customer.Email = input.Email;
            Touch(customer);
            Audit(customer, "UpdateCustomer", changes: JsonSerializer.Serialize(new
            {
                before = changed.ToDictionary(key => key, key => before[key]),
                after = changed.ToDictionary(key => key, key => after[key])
            }));
            return new();
        }, ct, input.TaxCode, id);
    }

    public Task<CustomerMutationResult> ChangeStatus(Guid id, ChangeCustomerStatusInput input,
        CustomerStatus target, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        ValidateVersion(input.Version, errors);
        if (string.IsNullOrWhiteSpace(input.Reason))
            errors["reason"] = ["Vui lòng nhập lý do."];
        if (errors.Count > 0) return Task.FromResult(Invalid(errors));

        return Mutate(async () =>
        {
            var customer = await db.Set<Customer>().SingleOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return NotFound();
            if (customer.Status == target)
                return new(409, "customer.status_changed", "Trạng thái khách hàng đã thay đổi. Vui lòng tải lại hồ sơ.");
            if (customer.Version != input.Version) return VersionConflict();

            var before = customer.Status.ToString();
            customer.Status = target;
            if (target == CustomerStatus.Suspended) customer.SuspensionReason = input.Reason!.Trim();
            Touch(customer);
            Audit(customer, target == CustomerStatus.Suspended ? "SuspendCustomer" : "ReactivateCustomer",
                before, target.ToString(), input.Reason!.Trim());
            return new();
        }, ct);
    }

    private async Task<CustomerMutationResult> Mutate(Func<Task<CustomerMutationResult>> action,
        CancellationToken ct, string? taxCode = null, Guid? id = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await action();
            if (result.Status != 200) return result;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            return VersionConflict();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_customers_tax_code" })
        {
            await transaction.RollbackAsync(ct);
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
            return Duplicate(await FindExisting(taxCode!, id!.Value, ct));
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException)
        {
            logger.LogError(ex, "Customer mutation failed");
            return new(500, "customer.save_failed", "Không thể lưu khách hàng. Vui lòng thử lại.");
        }
    }

    private static void Touch(Customer customer)
    {
        customer.Version++;
        customer.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private void Audit(Customer customer, string action, string? before = null, string? after = null,
        string? reason = null, string? changes = null) => db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Action = action,
            EntityType = "Customer",
            EntityId = customer.Id,
            EntityCode = customer.Code,
            StatusBefore = before,
            StatusAfter = after,
            Note = reason,
            ChangesJson = changes
        });

    private Task<ExistingCustomer?> FindExisting(string taxCode, Guid id, CancellationToken ct) =>
        db.Set<Customer>().AsNoTracking().Where(c => c.TaxCode == taxCode && c.Id != id)
            .Select(c => new ExistingCustomer(c.Id, c.Code, c.Name, c.Status.ToString())).SingleOrDefaultAsync(ct);

    private static Dictionary<string, string?> Fields(Customer c) => new()
    {
        ["name"] = c.Name,
        ["taxCode"] = c.TaxCode,
        ["address"] = c.Address,
        ["representative"] = c.Representative,
        ["position"] = c.Position,
        ["contactPerson"] = c.ContactPerson,
        ["phone"] = c.Phone,
        ["email"] = c.Email
    };

    private static void ValidateVersion(int version, Dictionary<string, string[]> errors)
    {
        if (version < 1) errors["version"] = ["Vui lòng tải lại hồ sơ trước khi lưu."];
    }

    private static CustomerMutationResult Invalid(Dictionary<string, string[]> errors) =>
        new(400, "customer.validation_failed", "Thông tin khách hàng không hợp lệ", errors);
    private static CustomerMutationResult NotFound() => new(404, "customer.not_found", "Không tìm thấy khách hàng");
    private static CustomerMutationResult VersionConflict() =>
        new(409, "customer.version_conflict", "Hồ sơ vừa được người khác thay đổi. Vui lòng tải lại dữ liệu mới nhất.");
    private static CustomerMutationResult Duplicate(ExistingCustomer? existing) =>
        new(409, "customer.tax_code_exists", "Mã số thuế đã thuộc khách hàng khác", ExistingCustomer: existing);
}
