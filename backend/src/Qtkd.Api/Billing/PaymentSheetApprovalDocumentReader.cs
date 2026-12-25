using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Qtkd.Api.Approvals;
using Qtkd.Api.Attachments;
using Qtkd.Api.Customers;
using Qtkd.Api.Identity;
using Qtkd.Api.Operations;
using Qtkd.Api.Shared;

namespace Qtkd.Api.Billing;

/// <summary>Nội dung Bảng thanh toán cho Ban Giám đốc xem khi duyệt (UC-04, UC-41 bước 2).</summary>
public sealed class PaymentSheetApprovalDocumentReader(
    AppDbContext db,
    PaymentSheetOperations operations,
    ProductionReconciliationOperations reconciliation) : IApprovalDocumentReader
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly TimeSpan VnOffset = TimeSpan.FromHours(7);

    public string DocumentType => ApprovalSeed.PaymentSheetDocumentType;
    public string DocumentTypeName => "Bảng thanh toán";

    public async Task<IReadOnlyDictionary<Guid, ApprovalDocumentSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken) =>
        await (from s in db.Set<PaymentSheet>().AsNoTracking()
               join c in db.Set<Customer>() on s.CustomerId equals c.Id
               join p in db.Set<ProductionPeriod>() on s.PeriodId equals p.Id
               where documentIds.Contains(s.Id)
               select new ApprovalDocumentSummary(s.Id, s.Code, "Bảng thanh toán " + p.PeriodName, c.Name, c.TaxCode))
            .ToDictionaryAsync(s => s.DocumentId, cancellationToken);

    public async Task<ApprovalDocumentContent?> GetContentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var sheet = await operations.DetailAsync(documentId, cancellationToken);
        if (sheet is null) return null;

        var attachments = await db.Set<PaymentSheet>().AsNoTracking()
            .Where(s => s.Id == documentId)
            .Select(s => s.Attachments)
            .SingleAsync(cancellationToken);
        var statement = await reconciliation.GetStatementDetailAsync(sheet.PeriodId, cancellationToken);

        var fields = new List<ApprovalDocumentField>
        {
            new("Khách hàng", $"{sheet.CustomerCode} - {sheet.CustomerName}"),
            new("Hợp đồng", $"{sheet.ContractCode} - {sheet.ContractName}"),
            new("Kỳ sản lượng", $"{sheet.PeriodName} ({Date(sheet.PeriodStart)} - {Date(sheet.PeriodEnd)})"),
            new("Người lập", sheet.CreatedByName ?? "—"),
            new("Đối soát Bảng thanh toán", ReconciliationLabel(sheet.ReconciliationStatus)),
            new("Đối soát Kỳ sản lượng", ReconciliationLabel(statement?.ReconciliationStatus)),
            new("Tổng tiền trước thuế", Money(sheet.Subtotal)),
            new("Tiền thuế", Money(sheet.TotalTax)),
            new("Tổng cộng", Money(sheet.GrandTotal)),
        };
        if (sheet.IsAdjustment)
        {
            fields.Add(new("Bảng thanh toán gốc", sheet.OriginalPaymentSheetCode ?? "—"));
            fields.Add(new(IsCancellation(sheet) ? "Lý do hủy" : "Lý do điều chỉnh", sheet.AdjustmentReason ?? "—"));
        }

        var tables = new List<ApprovalDocumentTable>
        {
            new("Dòng dịch vụ",
                ["Dịch vụ", "Bảng giá", "Đơn vị tính", "Số lượng", "Đơn giá", "Thành tiền", "Thuế suất", "Tiền thuế"],
                [3, 4, 5, 6, 7],
                sheet.Lines.Select(l => (IReadOnlyList<string>)
                [
                    $"{l.ServiceCode} - {l.ServiceName}", $"{l.PriceListCode} (v{l.PriceListVersionNumber})", l.Unit,
                    Number(l.Quantity), Money(l.UnitPrice), Money(l.LineTotal), Percent(l.TaxRate), Money(l.TaxAmount),
                ]).ToList()),
            new("Lịch sử đối soát Kỳ sản lượng",
                ["Thời gian", "Người thực hiện", "Kết quả", "Nội dung"],
                [],
                (statement?.ReconciliationHistory ?? []).Select(h => (IReadOnlyList<string>)
                [
                    h.At?.ToOffset(VnOffset).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? "—",
                    h.ActorName ?? "—",
                    h.NewStatus is null ? "—" : ReconciliationLabel(h.NewStatus),
                    h.Note ?? "—",
                ]).ToList()),
        };

        var original = sheet.IsAdjustment && sheet.OriginalPaymentSheetId is { } originalId
            ? await operations.DetailAsync(originalId, cancellationToken)
            : null;

        return new(sheet.Id, sheet.Code, $"Bảng thanh toán {sheet.PeriodName}", sheet.CreatedBy, fields,
            StoredAttachments.FromJson(attachments),
            original is null ? null : Compare(original, sheet),
            tables);
    }

    // Cùng quyền với GET /payment-sheets/{id}.
    public bool CanView(ApprovalDocumentContent document, ICurrentUser user) => user.HasPermission(Permissions.SettlementView);

    private static ApprovalDocumentComparison Compare(PaymentSheetDetail original, PaymentSheetDetail adjusted)
    {
        var rows = original.Lines.Concat(adjusted.Lines)
            .DistinctBy(l => l.ServiceId)
            .Select(l => Row($"{l.ServiceCode} - {l.ServiceName}", LinesText(original, l.ServiceId), LinesText(adjusted, l.ServiceId)))
            .ToList();
        rows.Add(Row("Tổng tiền trước thuế", Money(original.Subtotal), Money(adjusted.Subtotal)));
        rows.Add(Row("Tiền thuế", Money(original.TotalTax), Money(adjusted.TotalTax)));
        rows.Add(Row("Tổng cộng", Money(original.GrandTotal), Money(adjusted.GrandTotal)));
        return new($"Bảng gốc {original.Code}", $"{(IsCancellation(adjusted) ? "Bảng hủy" : "Bảng điều chỉnh")} {adjusted.Code}", rows, []);
    }

    private static bool IsCancellation(PaymentSheetDetail sheet) => sheet.AdjustmentKind == PaymentSheetAdjustmentKinds.Cancellation;

    private static ApprovalComparisonRow Row(string label, string before, string after) => new(label, before, after, before != after);

    // Một Dịch vụ có thể có nhiều dòng khi kỳ đi qua nhiều phiên bản Bảng giá.
    private static string LinesText(PaymentSheetDetail sheet, Guid serviceId)
    {
        var lines = sheet.Lines.Where(l => l.ServiceId == serviceId)
            .Select(l => $"{Number(l.Quantity)} {l.Unit} × {Money(l.UnitPrice)}, thuế {Percent(l.TaxRate)}")
            .ToList();
        return lines.Count == 0 ? "—" : string.Join("; ", lines);
    }

    private static string ReconciliationLabel(string? status) => status switch
    {
        null or ReconciliationStatuses.PendingReconciliation => "Chưa đối soát",
        ReconciliationStatuses.PendingCustomerReconciliation or "WaitingCustomer" => "Chờ khách hàng đối soát",
        ReconciliationStatuses.Agreed or PaymentSheetApprovalHandler.CustomerAgreedStatus => "Khách hàng đồng ý",
        ReconciliationStatuses.Disputed or "CustomerDisputed" => "Khách hàng báo sai",
        ReconciliationStatuses.PendingReReconciliation => "Chờ đối soát lại",
        "Reconciled" => "Đã đối soát",
        _ => status,
    };

    private static string Date(DateTimeOffset value) => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Number(decimal value) => value.ToString("#,##0.####", Vi);
    private static string Money(decimal value) => value.ToString("#,##0.##", Vi);
    private static string Percent(decimal rate) => (rate * 100).ToString("0.##", Vi) + "%";
}
