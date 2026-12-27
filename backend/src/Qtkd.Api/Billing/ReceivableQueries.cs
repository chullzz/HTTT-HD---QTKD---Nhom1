using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>
/// UC-44 (PB-46): đọc Công nợ. Trạng thái luôn tính bằng <see cref="ReceivableStatuses.Resolve"/>, kể cả khi lọc,
/// không dùng cột <see cref="Receivable.Status"/> vì Quá hạn phụ thuộc ngày đọc.
/// </summary>
public sealed class ReceivableQueries(AppDbContext db, TimeProvider clock)
{
    public async Task<ReceivableListResponse> ListAsync(ReceivableFilter filter, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var receivables = db.Set<Receivable>().AsNoTracking();
        if (filter.CustomerId is { } customerId) receivables = receivables.Where(r => r.CustomerId == customerId);
        if (filter.DueFrom is { } dueFrom)
        {
            var from = ReceivableStatuses.ToStoredDueDate(dueFrom);
            receivables = receivables.Where(r => r.DueDate >= from);
        }

        if (filter.DueTo is { } dueTo)
        {
            var to = ReceivableStatuses.ToStoredDueDate(dueTo);
            receivables = receivables.Where(r => r.DueDate <= to);
        }

        var rows = await (
            from r in receivables
            join s in db.Set<PaymentSheet>() on r.PaymentSheetId equals s.Id
            join c in db.Set<Customer>() on r.CustomerId equals c.Id
            select new
            {
                r.Id,
                r.CustomerId,
                CustomerCode = c.Code,
                CustomerName = c.Name,
                r.PaymentSheetId,
                SheetCode = s.Code,
                r.TotalAmount,
                r.PaidAmount,
                r.RemainingAmount,
                r.DueDate,
            })
            .ToListAsync(ct);

        var items = rows
            .Select(x => new ReceivableListItem(
                x.Id,
                x.CustomerId,
                x.CustomerCode,
                x.CustomerName,
                x.PaymentSheetId,
                x.SheetCode,
                x.TotalAmount,
                x.PaidAmount,
                x.RemainingAmount,
                ReceivableStatuses.ToDueDay(x.DueDate),
                ReceivableStatuses.Resolve(x.RemainingAmount, x.PaidAmount, x.DueDate, now)))
            .Where(i => filter.Status is null || i.Status == filter.Status)
            .OrderBy(i => i.Status == ReceivableStatuses.Settled)
            .ThenBy(i => i.DueDate)
            .ThenBy(i => i.PaymentSheetCode, StringComparer.Ordinal)
            .ToList();

        var customers = items
            .GroupBy(i => (i.CustomerId, i.CustomerCode, i.CustomerName))
            .Select(g =>
            {
                var totals = Sum(g);
                return new ReceivableCustomerSummary(
                    g.Key.CustomerId,
                    g.Key.CustomerCode,
                    g.Key.CustomerName,
                    totals.TotalAmount,
                    totals.PaidAmount,
                    totals.RemainingAmount,
                    totals.OverdueAmount,
                    g.Where(i => i.Status != ReceivableStatuses.Settled).Min(i => (DateOnly?)i.DueDate));
            })
            .OrderByDescending(c => c.OverdueAmount)
            .ThenByDescending(c => c.RemainingAmount)
            .ThenBy(c => c.CustomerCode, StringComparer.Ordinal)
            .ToList();

        var customerOptions = await db.Set<Customer>().AsNoTracking()
            .Where(c => db.Set<Receivable>().Any(r => r.CustomerId == c.Id))
            .OrderBy(c => c.Code)
            .Select(c => new ReceivableCustomerOption(c.Id, c.Code, c.Name))
            .ToListAsync(ct);

        return new(Sum(items), customers, items, customerOptions);
    }

    public async Task<ReceivableDetail?> DetailAsync(Guid id, CancellationToken ct)
    {
        var row = await (
            from r in db.Set<Receivable>().AsNoTracking()
            join s in db.Set<PaymentSheet>() on r.PaymentSheetId equals s.Id
            join p in db.Set<ProductionPeriod>() on s.PeriodId equals p.Id
            join k in db.Set<Contract>() on s.ContractId equals k.Id
            join c in db.Set<Customer>() on r.CustomerId equals c.Id
            where r.Id == id
            select new
            {
                Receivable = r,
                CustomerCode = c.Code,
                CustomerName = c.Name,
                SheetCode = s.Code,
                p.PeriodName,
                ContractCode = k.Code,
                ContractName = k.Name,
            })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;

        var receivable = row.Receivable;
        return new(
            receivable.Id,
            receivable.CustomerId,
            row.CustomerCode,
            row.CustomerName,
            receivable.PaymentSheetId,
            row.SheetCode,
            row.PeriodName,
            row.ContractCode,
            row.ContractName,
            receivable.TotalAmount,
            receivable.PaidAmount,
            receivable.RemainingAmount,
            ReceivableStatuses.ToDueDay(receivable.DueDate),
            ReceivableStatuses.Resolve(receivable.RemainingAmount, receivable.PaidAmount, receivable.DueDate, clock.GetUtcNow()),
            await PaymentsAsync(receivable.PaymentRecords, ct));
    }

    private async Task<IReadOnlyList<ReceivablePayment>> PaymentsAsync(string json, CancellationToken ct)
    {
        var records = ReceivablePaymentRecord.ListFromJson(json);
        var recorderIds = records.Select(r => r.RecordedBy).OfType<Guid>().Distinct().ToList();
        var recorders = recorderIds.Count == 0
            ? []
            : await db.Set<User>().AsNoTracking()
                .Where(u => recorderIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        // Khoản mới luôn thêm vào cuối mảng, nên trong cùng một ngày thanh toán, phần tử sau là khoản ghi sau.
        return [.. records
            .AsEnumerable()
            .Reverse()
            .Select(r => new ReceivablePayment(
                ReceivableStatuses.ToDueDay(r.PaidAt),
                r.Amount,
                r.Method,
                r.DocumentNumber,
                r.Note,
                [.. (r.Attachments ?? []).Select(a => a.FileName)],
                r.RecordedBy is { } by ? recorders.GetValueOrDefault(by) : null,
                r.RecordedAt))
            .OrderByDescending(p => p.PaidOn)];
    }

    private static ReceivableTotals Sum(IEnumerable<ReceivableListItem> items) =>
        items.Aggregate(new ReceivableTotals(0m, 0m, 0m, 0m), (sum, i) => new(
            sum.TotalAmount + i.TotalAmount,
            sum.PaidAmount + i.PaidAmount,
            sum.RemainingAmount + i.RemainingAmount,
            sum.OverdueAmount + (i.Status == ReceivableStatuses.Overdue ? i.RemainingAmount : 0m)));
}
