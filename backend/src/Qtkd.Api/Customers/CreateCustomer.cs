using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.ComponentModel.DataAnnotations;
using Npgsql;
using Qtkd.Api.Shared;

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
        var taxCode = input.TaxCode?.Trim() ?? "";
        if (taxCode.Length == 13 && taxCode.All(char.IsAsciiDigit))
            taxCode = taxCode.Insert(10, "-");
        input = input with
        {
            Name = input.Name?.Trim(),
            TaxCode = taxCode,
            Address = input.Address?.Trim(),
            Representative = input.Representative?.Trim(),
            Position = Optional(input.Position),
            ContactPerson = input.ContactPerson?.Trim(),
            Phone = Regex.Replace(input.Phone ?? "", @"[\s-]", ""),
            Email = Optional(input.Email)
        };
        var errors = new Dictionary<string, string[]>();
        Require("name", input.Name, "Vui lòng nhập tên khách hàng.");
        Require("taxCode", input.TaxCode, "Vui lòng nhập mã số thuế.");
        Require("address", input.Address, "Vui lòng nhập địa chỉ.");
        Require("representative", input.Representative, "Vui lòng nhập người đại diện.");
        Require("contactPerson", input.ContactPerson, "Vui lòng nhập người liên hệ.");
        Require("phone", input.Phone, "Vui lòng nhập số điện thoại.");
        if (!errors.ContainsKey("taxCode") &&
            (!Regex.IsMatch(taxCode, @"\A[0-9]{10}(-[0-9]{3})?\z") || taxCode.EndsWith("-000", StringComparison.Ordinal)))
            errors["taxCode"] = ["Mã số thuế phải có 10 số hoặc 10 số-3 số, hậu tố từ 001 đến 999."];
        if (!errors.ContainsKey("phone") && !Regex.IsMatch(input.Phone!, @"\A\+?[0-9]+\z"))
            errors["phone"] = ["Số điện thoại chỉ gồm chữ số, có thể có tiền tố +, khoảng trắng hoặc dấu gạch nối."];
        if (input.Email is not null && !new EmailAddressAttribute().IsValid(input.Email))
            errors["email"] = ["Email không đúng định dạng."];
        if (errors.Count > 0)
            return new(Errors: errors);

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

        void Require(string field, string? value, string message)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = [message];
        }
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task<ExistingCustomer?> FindExisting(string taxCode, CancellationToken cancellationToken) =>
        db.Set<Customer>().AsNoTracking().Where(c => c.TaxCode == taxCode)
            .Select(c => new ExistingCustomer(c.Id, c.Code, c.Name, c.Status.ToString()))
            .SingleOrDefaultAsync(cancellationToken);
}
