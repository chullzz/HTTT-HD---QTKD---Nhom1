using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Contracts;
using Qtkd.Api.Operations;
using Qtkd.Api.Pricing;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>Giá trị của <see cref="PaymentSheet.AdjustmentKind"/> (UC-43).</summary>
public static class PaymentSheetAdjustmentKinds
{
    public const string Adjustment = "Adjustment";
    public const string Cancellation = "Cancellation";
}

public sealed record OpenPaymentSheetAdjustment(Guid Id, string Code);

public sealed record PaymentSheetAdjustmentResult(
    int StatusCode,
    string? ErrorTitle = null,
    OpenPaymentSheetAdjustment? Existing = null,
    PaymentSheet? Original = null,
    PaymentSheetAdjustmentPreview? Preview = null);

/// <summary>
/// Điều kiện và cách tính Hồ sơ điều chỉnh / hủy bảng thanh toán (UC-43, PB-45, PAY-05).
/// Số lượng lấy lại từ Sản lượng đã đối soát (PAY-02); đơn giá, ĐVT, thuế và Bảng giá chép từ bảng gốc (PAY-03).
/// </summary>
public sealed class PaymentSheetAdjustments(AppDbContext db, PaymentSheetOperations operations)
{
    /// <summary>Trạng thái mà Hồ sơ điều chỉnh / hủy được coi là đã kết thúc.</summary>
    public static readonly string[] ClosedStatuses =
    [
        PaymentSheetSigningDocumentHandler.SigningCompleteStatus,
        PaymentSheetSigningDocumentHandler.PublishedStatus,
        PaymentSheetSigningDocumentHandler.ExpiredStatus,
        PaymentSheetApprovalHandler.RejectedStatus,
    ];

    /// <summary>
    /// Điều kiện SQL cho partial unique index <c>ix_payment_sheets_open_adjustment_per_original</c>,
    /// dựng trực tiếp từ <see cref="ClosedStatuses"/> để không lệch danh sách trạng thái kết thúc.
    /// </summary>
    public static readonly string OpenAdjustmentSqlFilter =
        $"is_adjustment = true AND original_payment_sheet_id IS NOT NULL AND status NOT IN ({string.Join(", ", ClosedStatuses.Select(s => $"'{s}'"))})";

    /// <summary>Hồ sơ điều chỉnh / hủy chưa kết thúc của bảng gốc; mỗi bảng gốc có tối đa một.</summary>
    public Task<OpenPaymentSheetAdjustment?> FindOpenAsync(Guid originalId, CancellationToken ct) =>
        db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => s.OriginalPaymentSheetId == originalId && s.IsAdjustment && !ClosedStatuses.Contains(s.Status))
            .Select(s => new OpenPaymentSheetAdjustment(s.Id, s.Code))
            .FirstOrDefaultAsync(ct);

    public async Task<PaymentSheetAdjustmentResult> ComputeAsync(Guid originalId, string? kind, CancellationToken ct)
    {
        if (kind is not (PaymentSheetAdjustmentKinds.Adjustment or PaymentSheetAdjustmentKinds.Cancellation))
        {
            return BadRequest("Loại hồ sơ phải là Điều chỉnh hoặc Hủy.");
        }

        var original = await db.Set<PaymentSheet>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == originalId, ct);
        if (original is null)
        {
            return new(StatusCodes.Status404NotFound, "Không tìm thấy Bảng thanh toán gốc.");
        }

        if (FindStatusBlock(original) is { } blocked) return blocked;

        if (await FindOpenAsync(originalId, ct) is { } open)
        {
            return new(StatusCodes.Status409Conflict,
                $"Bảng thanh toán {original.Code} đang có hồ sơ điều chỉnh / hủy {open.Code} chưa xử lý xong.", open);
        }

        var contractActive = await db.Set<Contract>()
            .AnyAsync(c => c.Id == original.ContractId && c.Status == ContractStatus.Active, ct);
        if (!contractActive)
        {
            return BadRequest("Hợp đồng không còn Hiệu lực nên không thể lập hồ sơ điều chỉnh / hủy.");
        }

        IReadOnlyList<PaymentSheetLineItem> lines = [];
        if (kind == PaymentSheetAdjustmentKinds.Adjustment)
        {
            var (error, recomputed) = await RecomputeLinesAsync(original, ct);
            if (error is not null) return BadRequest(error);
            lines = recomputed;
        }

        var subtotal = lines.Sum(l => l.LineTotal);
        var totalTax = lines.Sum(l => l.TaxAmount);
        return new(StatusCodes.Status200OK, Original: original, Preview: new PaymentSheetAdjustmentPreview(
            original.Id,
            original.Code,
            kind,
            original.Subtotal,
            original.TotalTax,
            original.GrandTotal,
            subtotal,
            totalTax,
            subtotal + totalTax,
            lines));
    }

    private static PaymentSheetAdjustmentResult? FindStatusBlock(PaymentSheet original)
    {
        if (original.IsAdjustment)
        {
            return Conflict("Không lập được hồ sơ điều chỉnh / hủy từ một bảng điều chỉnh / hủy khác.");
        }

        return original.Status switch
        {
            PaymentSheetSigningDocumentHandler.ApprovedStatus or PaymentSheetSigningDocumentHandler.SigningCompleteStatus => null,
            PaymentSheetSigningDocumentHandler.SigningStatus =>
                Conflict("Bảng thanh toán đang ký điện tử. Hãy hủy phiên ký trước khi lập hồ sơ điều chỉnh / hủy."),
            PaymentSheetSigningDocumentHandler.PublishedStatus =>
                Conflict("Chưa hỗ trợ lập hồ sơ điều chỉnh / hủy cho Bảng thanh toán đã phát hành vì đã phát sinh Công nợ."),
            PaymentSheetApprovalHandler.PendingApprovalStatus =>
                Conflict("Bảng thanh toán đang chờ duyệt nên chưa lập được hồ sơ điều chỉnh / hủy."),
            PaymentSheetApprovalHandler.RejectedStatus =>
                Conflict("Bảng thanh toán đã bị từ chối nên không lập được hồ sơ điều chỉnh / hủy."),
            PaymentSheetSigningDocumentHandler.ExpiredStatus =>
                Conflict("Bảng thanh toán đã hết hiệu lực nên không lập được hồ sơ điều chỉnh / hủy."),
            _ => BadRequest("Bảng thanh toán chưa được duyệt. Hãy chỉnh sửa trực tiếp bảng này thay vì lập hồ sơ điều chỉnh / hủy."),
        };
    }

    private async Task<(string? Error, IReadOnlyList<PaymentSheetLineItem> Lines)> RecomputeLinesAsync(
        PaymentSheet original, CancellationToken ct)
    {
        var periodReady = await db.Set<ProductionPeriod>().AnyAsync(
            p => p.Id == original.PeriodId && p.IsLocked && p.ReconciliationStatus == ReconciliationStatuses.Agreed, ct);
        if (!periodReady)
        {
            return ("Kỳ sản lượng chưa được Khách hàng đồng ý đối soát lại. Vui lòng hoàn tất đối soát trước khi lập hồ sơ điều chỉnh.", []);
        }

        var originalLines = (await operations.DetailAsync(original.Id, ct))!.Lines;
        var priceListIds = originalLines.Select(l => l.PriceListId).Distinct().ToList();
        var effectiveFrom = await db.Set<PriceList>().AsNoTracking()
            .Where(p => priceListIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.EffectiveFrom.UtcDateTime.Date, ct);
        var volumes = await db.Set<ProductionVolume>().AsNoTracking()
            .Where(v => v.PeriodId == original.PeriodId)
            .Select(v => new { v.ServiceId, v.OccurrenceDate, v.Quantity })
            .ToListAsync(ct);

        var quantities = originalLines.ToDictionary(l => l.Id, _ => 0m);
        var unmatched = new HashSet<Guid>();
        foreach (var volume in volumes)
        {
            var candidates = originalLines.Where(l => l.ServiceId == volume.ServiceId).ToList();
            // Nhiều dòng cùng Dịch vụ: kỳ đi qua nhiều Bảng giá, chọn theo ngày phát sinh như lúc lập bảng gốc.
            var line = candidates.Count == 1
                ? candidates[0]
                : candidates
                    .Where(l => effectiveFrom[l.PriceListId] <= volume.OccurrenceDate.UtcDateTime.Date)
                    .OrderByDescending(l => effectiveFrom[l.PriceListId])
                    .ThenByDescending(l => l.PriceListVersionNumber)
                    .FirstOrDefault();
            if (line is null) unmatched.Add(volume.ServiceId);
            else quantities[line.Id] += volume.Quantity;
        }

        if (unmatched.Count > 0)
        {
            var names = await db.Set<Service>()
                .Where(s => unmatched.Contains(s.Id))
                .OrderBy(s => s.Code)
                .Select(s => s.Code + " - " + s.Name)
                .ToListAsync(ct);
            return ($"Bảng gốc không có đơn giá phù hợp để tính lại cho dịch vụ: {string.Join("; ", names)}.", []);
        }

        if (originalLines.All(l => quantities[l.Id] == l.Quantity))
        {
            return ("Sản lượng đã đối soát không khác bảng gốc nên không có nội dung điều chỉnh.", []);
        }

        return (null, originalLines.Select(l =>
        {
            var quantity = quantities[l.Id];
            var lineTotal = Math.Round(quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero);
            return l with
            {
                Id = Guid.Empty,
                Quantity = quantity,
                LineTotal = lineTotal,
                TaxAmount = Math.Round(lineTotal * l.TaxRate, 2, MidpointRounding.AwayFromZero),
                PreviousQuantity = l.Quantity,
                PreviousUnitPrice = l.UnitPrice,
            };
        }).ToList());
    }

    private static PaymentSheetAdjustmentResult BadRequest(string title) => new(StatusCodes.Status400BadRequest, title);

    private static PaymentSheetAdjustmentResult Conflict(string title) => new(StatusCodes.Status409Conflict, title);
}
