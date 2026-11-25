using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Customers;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.CustomerPortal;

/// <summary>Chuyển Tài khoản khách hàng sang dữ liệu trả cho giao diện.</summary>
public static class CustomerAccountView
{
    public static async Task<CustomerAccountSummary> ToSummaryAsync(
        AppDbContext db,
        CustomerAccount account,
        CancellationToken cancellationToken)
    {
        var customer = account.CustomerId is null
            ? null
            : await db.Set<Customer>().AsNoTracking()
                .Where(c => c.Id == account.CustomerId!.Value)
                .Select(c => new { c.Code, c.Name })
                .SingleOrDefaultAsync(cancellationToken);

        return new CustomerAccountSummary(
            account.Id,
            account.Email,
            account.CompanyName,
            account.TaxCode,
            account.Phone,
            account.ContactName,
            account.Status,
            account.CustomerId,
            customer?.Code,
            customer?.Name);
    }
}
