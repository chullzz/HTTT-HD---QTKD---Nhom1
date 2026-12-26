using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>
/// Kiểm tra điều kiện hợp lệ PAY-04 (PB-42, UC-40): không cho phép gửi đối soát / trình duyệt nếu
/// tổng tiền âm hoặc thiếu dòng dịch vụ bắt buộc phát sinh từ sản lượng trong kỳ;
/// miễn điều kiện đủ dòng cho Bảng hủy (<c>IsAdjustment &amp;&amp; AdjustmentKind == "Cancellation"</c>).
/// </summary>
public static class PaymentSheetValidation
{
    public sealed record Pay04Result(bool IsValid, string? ErrorMessage);

    public static async Task<Pay04Result> ValidatePay04Async(
        AppDbContext db,
        PaymentSheet sheet,
        IReadOnlyList<PaymentSheetLine> lines,
        CancellationToken ct)
    {
        if (sheet.IsAdjustment && string.Equals(sheet.AdjustmentKind, PaymentSheetAdjustmentKinds.Cancellation, StringComparison.Ordinal))
        {
            if (lines.Count > 0 || sheet.GrandTotal != 0m)
            {
                return new Pay04Result(false, "Bảng hủy bảng thanh toán không được có dòng dịch vụ và tổng tiền phải bằng 0.");
            }

            return new Pay04Result(true, null);
        }

        if (lines.Count == 0)
        {
            return new Pay04Result(false, "Bảng thanh toán phải có ít nhất một dòng dịch vụ.");
        }

        if (lines.Any(l => l.LineTotal < 0m || l.TaxAmount < 0m) || sheet.Subtotal < 0m || sheet.TotalTax < 0m || sheet.GrandTotal < 0m)
        {
            return new Pay04Result(false, "Tổng tiền và thành tiền các dòng trên bảng thanh toán không được âm.");
        }

        var requiredServiceIds = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == sheet.PeriodId && v.Quantity > 0m)
            .Select(v => v.ServiceId)
            .Distinct()
            .ToListAsync(ct);

        if (requiredServiceIds.Count > 0)
        {
            var presentServiceIds = lines.Select(l => l.ServiceId).ToHashSet();
            if (requiredServiceIds.Any(id => !presentServiceIds.Contains(id)))
            {
                return new Pay04Result(false, "Bảng thanh toán còn thiếu dịch vụ phát sinh sản lượng bắt buộc của kỳ.");
            }
        }

        return new Pay04Result(true, null);
    }

    public static async Task<bool> IsPeriodPendingReReconciliationAsync(
        AppDbContext db,
        Guid periodId,
        CancellationToken ct)
    {
        var status = await db.Set<ProductionPeriod>().AsNoTracking()
            .Where(p => p.Id == periodId)
            .Select(p => p.ReconciliationStatus)
            .SingleOrDefaultAsync(ct);
        return string.Equals(status, ReconciliationStatuses.PendingReReconciliation, StringComparison.Ordinal);
    }
}
