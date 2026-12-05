using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Chuyển trạng thái Hợp đồng theo ngày (ADR 0013): Đã duyệt → Hiệu lực khi tới ngày hiệu lực (CTR-05),
/// Hiệu lực → Hết hạn khi qua ngày kết thúc (ngày kết thúc vẫn còn hiệu lực), Phụ lục hết hạn cùng Hợp đồng gốc.
/// Không chờ ký điện tử. Chạy lại không đổi thêm gì.
/// </summary>
public sealed class ContractLifecycle(AppDbContext db)
{
    public async Task<int> RunAsync(DateTimeOffset asOf, CancellationToken ct)
    {
        var count = await MoveAsync(db.Set<Contract>()
            .Where(c => c.Status == ContractStatus.Approved && c.EffectiveDate <= asOf), ContractStatus.Active, "ActivateContract", asOf, ct);

        var lastValidDay = asOf.AddDays(-1);
        count += await MoveAsync(db.Set<Contract>()
            .Where(c => !c.IsAddendum && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active)
                && c.ExpiryDate <= lastValidDay), ContractStatus.Expired, "ExpireContract", asOf, ct);

        count += await MoveAsync(db.Set<Contract>()
            .Where(a => a.IsAddendum && (a.Status == ContractStatus.Approved || a.Status == ContractStatus.Active)
                && db.Set<Contract>().Any(p => p.Id == a.ParentContractId
                    && (p.Status == ContractStatus.Expired || p.Status == ContractStatus.Cancelled))),
            ContractStatus.Expired, "ExpireContract", asOf, ct);
        return count;
    }

    private async Task<int> MoveAsync(IQueryable<Contract> due, ContractStatus to, string action, DateTimeOffset asOf, CancellationToken ct)
    {
        var contracts = await due.ToListAsync(ct);
        var count = 0;
        foreach (var contract in contracts)
        {
            var log = new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                EntityType = nameof(Contract),
                EntityId = contract.Id,
                EntityCode = contract.Code,
                Action = action,
                StatusBefore = contract.Status.ToString(),
                StatusAfter = to.ToString(),
                CreatedAt = asOf,
            };
            db.Add(log);
            contract.Status = to;
            contract.Version++;
            contract.UpdatedAt = asOf;
            // Lưu từng Hợp đồng cùng dòng nhật ký: bản ghi vừa bị sửa đồng thời được bỏ qua, lần chạy sau xử lý lại.
            try { await db.SaveChangesAsync(ct); count++; }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(contract).State = EntityState.Detached;
                db.Entry(log).State = EntityState.Detached;
            }
        }
        return count;
    }
}
