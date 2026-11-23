using Microsoft.EntityFrameworkCore;
using Npgsql;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Customers;

public record CreateCustomerInput(string? Name, string? TaxCode, string? Address, string? Representative,
    string? Position, string? ContactPerson, string? Phone, string? Email);
public record ExistingCustomer(Guid Id, string Code, string Name, string Status);
public record CreateCustomerResult(Guid? Id = null, Dictionary<string, string[]>? Errors = null,
    ExistingCustomer? ExistingCustomer = null);

public class CreateCustomer(AppDbContext db, ICurrentUser currentUser)
{
    public async Task<CreateCustomerResult> Execute(CreateCustomerInput input, CancellationToken cancellationToken)
    {
        input = CustomerInputRules.Normalize(input);
        var errors = CustomerInputRules.Validate(input);
        if (errors.Count > 0)
            return new(Errors: errors);
        var taxCode = input.TaxCode!;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Khóa theo giao dịch, dùng chung giữa các tiến trình API, để cấp mã không trùng.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(6006001)", cancellationToken);
        var existing = await FindExisting(taxCode, cancellationToken);
        if (existing is not null)
            return new(ExistingCustomer: existing);

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Code = $"KH-{DateTimeOffset.UtcNow.Year}-{await db.Set<Customer>().CountAsync(cancellationToken) + 1:D4}",
            Name = input.Name!,
            TaxCode = input.TaxCode!,
            Address = input.Address!,
            Representative = input.Representative!,
            Position = input.Position,
            ContactPerson = input.ContactPerson!,
            Phone = input.Phone!,
            Email = input.Email
        };
        db.Add(customer);
        db.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            Customer = customer,
            UserId = currentUser.Id,
            OccurredAt = DateTimeOffset.UtcNow
        });
        db.Add(new SystemAuditLog
        {
            Id = Guid.NewGuid(),
            UserId = currentUser.Id,
            Action = "CreateCustomer",
            EntityType = "Customer",
            EntityId = customer.Id,
            EntityCode = customer.Code,
            StatusBefore = null,
            StatusAfter = customer.Status.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_customers_tax_code" })
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
            return new(ExistingCustomer: await FindExisting(taxCode, cancellationToken));
        }
        return new(Id: customer.Id);
    }

    private Task<ExistingCustomer?> FindExisting(string taxCode, CancellationToken cancellationToken) =>
        db.Set<Customer>().AsNoTracking().Where(c => c.TaxCode == taxCode)
            .Select(c => new ExistingCustomer(c.Id, c.Code, c.Name, c.Status.ToString()))
            .SingleOrDefaultAsync(cancellationToken);
}
