using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Qtkd.Api.Billing;

/// <summary>Bản PDF cố định của Bảng thanh toán để hai bên ký (UC-16): người ký thấy đúng các dòng và số tiền đã duyệt.</summary>
public static class PaymentSheetPdf
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static byte[] Render(PaymentSheetDetail sheet, DateTimeOffset exportedAt) => Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(36);
        page.DefaultTextStyle(x => x.FontSize(10));

        page.Header().Column(col =>
        {
            col.Item().Text("CÔNG TY ABC").Bold().FontSize(12);
            col.Item().PaddingTop(12).AlignCenter()
                .Text(Title(sheet)).Bold().FontSize(16);
            col.Item().AlignCenter().Text(sheet.Code).SemiBold();
            col.Item().PaddingTop(12).Text($"Khách hàng: {sheet.CustomerName}");
            col.Item().Text($"Hợp đồng: {sheet.ContractCode} - {sheet.ContractName}");
            col.Item().Text($"Kỳ sản lượng: {sheet.PeriodName} ({Date(sheet.PeriodStart)} - {Date(sheet.PeriodEnd)})");
            if (sheet.IsAdjustment)
            {
                col.Item().Text($"Bảng thanh toán gốc: {sheet.OriginalPaymentSheetCode}");
                col.Item().Text($"Lý do: {sheet.AdjustmentReason}");
            }
        });

        page.Content().PaddingVertical(12).Column(col =>
        {
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(30);
                    c.RelativeColumn(3);
                    c.ConstantColumn(80);
                    c.ConstantColumn(70);
                    c.ConstantColumn(90);
                    c.ConstantColumn(100);
                    c.ConstantColumn(55);
                    c.ConstantColumn(90);
                });
                table.Header(h =>
                {
                    foreach (var title in new[] { "STT", "Dịch vụ", "ĐVT", "Số lượng", "Đơn giá (VNĐ)", "Thành tiền", "Thuế suất", "Tiền thuế" })
                        h.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(4).Text(title).Bold();
                });
                var i = 0;
                foreach (var line in sheet.Lines)
                {
                    Cell(table).Text((++i).ToString(CultureInfo.InvariantCulture));
                    Cell(table).Text($"{line.ServiceCode} - {line.ServiceName}");
                    Cell(table).Text(line.Unit);
                    Cell(table).AlignRight().Text(line.Quantity.ToString("#,##0.####", Vi));
                    Cell(table).AlignRight().Text(Money(line.UnitPrice));
                    Cell(table).AlignRight().Text(Money(line.LineTotal));
                    Cell(table).AlignRight().Text((line.TaxRate * 100).ToString("0.##", Vi) + "%");
                    Cell(table).AlignRight().Text(Money(line.TaxAmount));
                }
            });
            col.Item().PaddingTop(8).AlignRight().Text($"Tổng tiền trước thuế: {Money(sheet.Subtotal)} VNĐ");
            col.Item().AlignRight().Text($"Tiền thuế: {Money(sheet.TotalTax)} VNĐ");
            col.Item().AlignRight().Text($"Tổng cộng: {Money(sheet.GrandTotal)} VNĐ").Bold().FontSize(12);
        });

        page.Footer().Row(row =>
        {
            row.RelativeItem().Text($"Xuất ngày {exportedAt.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm}");
            row.RelativeItem().AlignRight().Text(t =>
            {
                t.Span("Trang ");
                t.CurrentPageNumber();
                t.Span("/");
                t.TotalPages();
            });
        });
    })).WithMetadata(new DocumentMetadata { Title = $"Bảng thanh toán {sheet.Code}" }).GeneratePdf();

    private static string Title(PaymentSheetDetail sheet) => sheet switch
    {
        { AdjustmentKind: PaymentSheetAdjustmentKinds.Cancellation } => "BẢNG HỦY BẢNG THANH TOÁN",
        { IsAdjustment: true } => "BẢNG THANH TOÁN ĐIỀU CHỈNH",
        _ => "BẢNG THANH TOÁN",
    };

    private static IContainer Cell(TableDescriptor table) => table.Cell().Border(0.5f).Padding(4);
    private static string Date(DateTimeOffset value) => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Money(decimal value) => value.ToString("#,##0.##", Vi);
}
