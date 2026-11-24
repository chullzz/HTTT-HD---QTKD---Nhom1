using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Qtkd.Api.Pricing;

// TASK-35 (PB-50): tệp PDF Bảng giá đang áp dụng, ghi rõ phiên bản và thời gian áp dụng.
public static class PriceListPdf
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string VersionText(PriceListDetail p) => $"Phiên bản {p.VersionNumber}";
    public static string PeriodText(PriceListDetail p) =>
        $"Thời gian áp dụng: {VnDate(p.StartDate)} – {(p.EndDate is null ? "không giới hạn" : VnDate(p.EndDate))}";
    public static string FileName(PriceListDetail p) => $"BangGia_{p.Code}_v{p.VersionNumber}.pdf";

    private static string VnDate(string isoDate) =>
        DateOnly.ParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Price(string value) =>
        decimal.Parse(value, CultureInfo.InvariantCulture).ToString("#,##0.##", Vi);

    public static byte[] Render(PriceListDetail p, DateTimeOffset exportedAt) => Document.Create(doc => doc.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(36);
        page.DefaultTextStyle(x => x.FontSize(10));

        page.Header().Column(col =>
        {
            col.Item().Text("CÔNG TY ABC").Bold().FontSize(12);
            col.Item().PaddingTop(12).AlignCenter().Text("BẢNG GIÁ DỊCH VỤ").Bold().FontSize(16);
            col.Item().AlignCenter().Text($"{p.Code} · {VersionText(p)}").SemiBold();
            col.Item().AlignCenter().Text(PeriodText(p));
            col.Item().PaddingTop(12).Text($"Khách hàng: {p.CustomerName}");
            if (p.ContractCode is not null) col.Item().Text($"Hợp đồng: {p.ContractCode}");
            if (p.ServiceGroupName is not null) col.Item().Text($"Nhóm dịch vụ: {p.ServiceGroupName}");
        });

        page.Content().PaddingVertical(12).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(30);
                c.ConstantColumn(70);
                c.RelativeColumn(3);
                c.ConstantColumn(60);
                c.ConstantColumn(90);
                c.RelativeColumn(2);
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "STT", "Mã DV", "Tên dịch vụ", "ĐVT", "Đơn giá (VNĐ)", "Ghi chú" })
                    h.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(4).Text(title).Bold();
            });
            var i = 0;
            foreach (var line in p.Lines)
            {
                Cell(table).Text((++i).ToString(CultureInfo.InvariantCulture));
                Cell(table).Text(line.ServiceCode);
                Cell(table).Text(line.ServiceName);
                Cell(table).Text(line.Unit);
                Cell(table).AlignRight().Text(Price(line.UnitPrice));
                Cell(table).Text(line.Note ?? "");
            }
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
    })).WithMetadata(new DocumentMetadata { Title = $"Bảng giá {p.Code} - {VersionText(p)}" }).GeneratePdf();

    private static IContainer Cell(TableDescriptor table) => table.Cell().Border(0.5f).Padding(4);
}
