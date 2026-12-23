using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Shared;
using Qtkd.Api.System;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Chuyển trạng thái Hợp đồng theo ngày (ADR 0013, ADR 0014): Đã duyệt → Hiệu lực khi tới ngày hiệu lực (CTR-05),
/// áp Thời hạn và Điều khoản thanh toán của Phụ lục vào Hợp đồng gốc trong cùng transaction,
/// Hiệu lực → Hết hạn khi qua ngày kết thúc (ngày kết thúc vẫn còn hiệu lực), Phụ lục hết hạn cùng Hợp đồng gốc.
/// Không chờ ký điện tử. Chạy lại không đổi thêm gì.
/// </summary>
public sealed class ContractLifecycle(AppDbContext db, ILogger<ContractLifecycle> logger)
{
    public async Task<int> RunAsync(DateTimeOffset asOf, CancellationToken ct)
    {
        var count = await MoveAsync(db.Set<Contract>()
            .Where(c => !c.IsAddendum && c.Status == ContractStatus.Approved && c.EffectiveDate <= asOf),
            ContractStatus.Active, "ActivateContract", asOf, ct);

        var deferredParentIds = new HashSet<Guid>();
        count += await ActivateAddendaAsync(asOf, deferredParentIds, ct);

        var lastValidDay = asOf.AddDays(-1);
        count += await MoveAsync(db.Set<Contract>()
            .Where(c => !c.IsAddendum && (c.Status == ContractStatus.Approved || c.Status == ContractStatus.Active)
                && c.ExpiryDate <= lastValidDay
                && !deferredParentIds.Contains(c.Id)), ContractStatus.Expired, "ExpireContract", asOf, ct);

        count += await MoveAsync(db.Set<Contract>()
            .Where(a => a.IsAddendum && (a.Status == ContractStatus.Approved || a.Status == ContractStatus.Active)
                && db.Set<Contract>().Any(p => p.Id == a.ParentContractId
                    && (p.Status == ContractStatus.Expired || p.Status == ContractStatus.Cancelled))),
            ContractStatus.Expired, "ExpireContract", asOf, ct);
        return count;
    }

    private async Task<int> ActivateAddendaAsync(DateTimeOffset asOf, HashSet<Guid> deferredParentIds, CancellationToken ct)
    {
        // ADR 0014: nhiều Phụ lục cùng tới ngày thì áp theo thứ tự ngày hiệu lực (phá hòa theo CreatedAt, Code).
        var dueAddenda = await db.Set<Contract>()
            .Where(a => a.IsAddendum && a.Status == ContractStatus.Approved && a.EffectiveDate <= asOf)
            .OrderBy(a => a.EffectiveDate)
            .ThenBy(a => a.CreatedAt)
            .ThenBy(a => a.Code)
            .ToListAsync(ct);

        var count = 0;
        foreach (var addendum in dueAddenda)
        {
            Contract? parent = null;
            if (addendum.ParentContractId is { } parentId)
            {
                if (deferredParentIds.Contains(parentId))
                {
                    continue;
                }

                parent = await db.Set<Contract>().SingleOrDefaultAsync(c => c.Id == parentId, ct);
                // Hợp đồng gốc đã Hết hạn hoặc Đã hủy thì không kích hoạt / không áp Phụ lục; bước hết hạn sẽ chuyển Phụ lục sang Hết hạn.
                if (parent is null || parent.Status is not (ContractStatus.Approved or ContractStatus.Active))
                {
                    continue;
                }
            }

            List<string> changeTypes;
            try
            {
                changeTypes = AddendumRules.ParseChangeTypes(addendum.ChangeTypes);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Invalid change_types JSON on addendum {AddendumId} ({AddendumCode}); skipping activation.", addendum.Id, addendum.Code);
                continue;
            }
            // Không cho phép Phụ lục gia hạn ghi lùi ngày kết thúc hiện tại của Hợp đồng gốc nếu có phụ lục khác đã kéo dài hơn.
            var skippedReasons = new List<string>();
            var skippedFields = new Dictionary<string, object?>();
            var hasTermChange = parent is not null
                && changeTypes.Contains(AddendumRules.TermChange)
                && addendum.ExpiryDate.HasValue;
            var applyTerm = hasTermChange
                && (parent!.ExpiryDate is null || addendum.ExpiryDate > parent.ExpiryDate);
            if (hasTermChange && !applyTerm)
            {
                logger.LogWarning(
                    "Skipping ExpiryDate ({AddendumExpiry}) from addendum {AddendumCode} because parent {ParentCode} already expires on {ParentExpiry}.",
                    addendum.ExpiryDate, addendum.Code, parent!.Code, parent.ExpiryDate);
                skippedReasons.Add(
                    $"Bỏ qua thời hạn ({addendum.ExpiryDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}) từ phụ lục {addendum.Code} vì hợp đồng gốc đang có hạn {parent!.ExpiryDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.");
                skippedFields["expiryDate"] = new { addendumValue = addendum.ExpiryDate, currentValue = parent!.ExpiryDate };
            }
            var hasPaymentTermsChange = parent is not null
                && changeTypes.Contains(AddendumRules.PaymentTermsChange)
                && !string.IsNullOrWhiteSpace(addendum.PaymentTerms);
            var newerPaymentAddendumCode = hasPaymentTermsChange
                ? await FindNewerActivePaymentTermsAddendumCodeAsync(parent!.Id, addendum, ct)
                : null;
            var applyPaymentTerms = hasPaymentTermsChange && newerPaymentAddendumCode is null;
            if (hasPaymentTermsChange && !applyPaymentTerms)
            {
                logger.LogWarning(
                    "Skipping PaymentTerms from addendum {AddendumCode} (effective {EffectiveDate}) because parent {ParentCode} already applied a newer active PaymentTerms addendum ({NewerAddendumCode}).",
                    addendum.Code, addendum.EffectiveDate, parent!.Code, newerPaymentAddendumCode);
                skippedReasons.Add(
                    $"Bỏ qua điều khoản thanh toán từ phụ lục {addendum.Code} (hiệu lực {addendum.EffectiveDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}) vì hợp đồng gốc đã áp dụng phụ lục mới hơn {newerPaymentAddendumCode}.");
                skippedFields["paymentTerms"] = new { addendumValue = addendum.PaymentTerms, currentValue = parent!.PaymentTerms, newerAddendumCode = newerPaymentAddendumCode };
            }

            var activateLog = new SystemAuditLog
            {
                Id = Guid.NewGuid(),
                EntityType = nameof(Contract),
                EntityId = addendum.Id,
                EntityCode = addendum.Code,
                Action = "ActivateContract",
                StatusBefore = addendum.Status.ToString(),
                StatusAfter = ContractStatus.Active.ToString(),
                Note = skippedReasons.Count > 0 ? string.Join(" ", skippedReasons) : null,
                CreatedAt = asOf,
            };
            db.Add(activateLog);
            addendum.Status = ContractStatus.Active;
            addendum.Version++;
            addendum.UpdatedAt = asOf;

            SystemAuditLog? applyLog = null;
            if (parent is not null && (applyTerm || applyPaymentTerms))
            {
                var before = new Dictionary<string, object?>();
                var after = new Dictionary<string, object?>();

                if (applyTerm)
                {
                    before["expiryDate"] = parent.ExpiryDate;
                    after["expiryDate"] = addendum.ExpiryDate;
                    parent.ExpiryDate = addendum.ExpiryDate;
                }

                if (applyPaymentTerms)
                {
                    before["paymentTerms"] = parent.PaymentTerms;
                    after["paymentTerms"] = addendum.PaymentTerms;
                    parent.PaymentTerms = addendum.PaymentTerms;
                }

                parent.ContentVersion++;
                parent.Version++;
                parent.UpdatedAt = asOf;

                applyLog = new SystemAuditLog
                {
                    Id = Guid.NewGuid(),
                    EntityType = nameof(Contract),
                    EntityId = parent.Id,
                    EntityCode = parent.Code,
                    Action = "ApplyAddendum",
                    StatusBefore = parent.Status.ToString(),
                    StatusAfter = parent.Status.ToString(),
                    ChangesJson = JsonSerializer.Serialize(new { before, after }),
                    Note = $"Áp dụng phụ lục {addendum.Code}",
                    CreatedAt = asOf,
                };
                db.Add(applyLog);
            }

            SystemAuditLog? skipLog = null;
            if (parent is not null && skippedReasons.Count > 0)
            {
                skipLog = new SystemAuditLog
                {
                    Id = Guid.NewGuid(),
                    EntityType = nameof(Contract),
                    EntityId = parent.Id,
                    EntityCode = parent.Code,
                    Action = "SkipAddendumChange",
                    StatusBefore = parent.Status.ToString(),
                    StatusAfter = parent.Status.ToString(),
                    ChangesJson = JsonSerializer.Serialize(new { addendumCode = addendum.Code, skipped = skippedFields }),
                    Note = string.Join(" ", skippedReasons),
                    CreatedAt = asOf,
                };
                db.Add(skipLog);
            }

            // Lưu Phụ lục, Hợp đồng gốc và Nhật ký thao tác trong cùng transaction; xung đột đồng thời thì bỏ qua cho lượt chạy sau.
            try
            {
                await db.SaveChangesAsync(ct);
                count++;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(addendum).State = EntityState.Detached;
                db.Entry(activateLog).State = EntityState.Detached;
                if (applyLog is not null)
                {
                    db.Entry(applyLog).State = EntityState.Detached;
                }

                if (skipLog is not null)
                {
                    db.Entry(skipLog).State = EntityState.Detached;
                }

                if (parent is not null)
                {
                    db.Entry(parent).State = EntityState.Detached;
                    deferredParentIds.Add(parent.Id);
                }
            }
        }

        return count;
    }

    private async Task<string?> FindNewerActivePaymentTermsAddendumCodeAsync(Guid parentId, Contract current, CancellationToken ct)
    {
        var activeSiblings = await db.Set<Contract>().AsNoTracking()
            .Where(a => a.IsAddendum
                && a.ParentContractId == parentId
                && a.Id != current.Id
                && a.Status == ContractStatus.Active
                && a.PaymentTerms != null
                && a.PaymentTerms != "")
            .Select(a => new { a.EffectiveDate, a.CreatedAt, a.Code, a.ChangeTypes, a.PaymentTerms })
            .ToListAsync(ct);

        foreach (var sibling in activeSiblings)
        {
            if (string.IsNullOrWhiteSpace(sibling.PaymentTerms))
            {
                continue;
            }

            List<string> siblingTypes;
            try
            {
                siblingTypes = AddendumRules.ParseChangeTypes(sibling.ChangeTypes);
            }
            catch (JsonException)
            {
                continue;
            }

            if (!siblingTypes.Contains(AddendumRules.PaymentTermsChange))
            {
                continue;
            }

            var isNewer = sibling.EffectiveDate > current.EffectiveDate
                || (sibling.EffectiveDate == current.EffectiveDate && sibling.CreatedAt > current.CreatedAt)
                || (sibling.EffectiveDate == current.EffectiveDate
                    && sibling.CreatedAt == current.CreatedAt
                    && string.Compare(sibling.Code, current.Code, StringComparison.Ordinal) > 0);
            if (isNewer)
            {
                return sibling.Code;
            }
        }

        return null;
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
