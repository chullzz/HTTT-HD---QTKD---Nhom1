using System.Globalization;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Qtkd.Api.Operations;

/// <summary>
/// Kết xuất Bảng kê đối soát sản lượng theo Khách hàng và Kỳ sản lượng ra tệp PDF và Excel (UC-36, PB-38, TASK-86).
/// </summary>
public static class ProductionStatementExporter
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    static ProductionStatementExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static string VersionLabel(int statementVersion) =>
        statementVersion > 0 ? $"Phiên bản {statementVersion}" : "Bản xem trước";

    public static string PdfFileName(ProductionStatementDetail s) =>
        BuildFileName(s, ".pdf");

    public static string ExcelFileName(ProductionStatementDetail s) =>
        BuildFileName(s, ".xlsx");

    private static string BuildFileName(ProductionStatementDetail s, string extension)
    {
        var startCompact = s.PeriodStart.Replace("-", "", StringComparison.Ordinal);
        var endCompact = s.PeriodEnd.Replace("-", "", StringComparison.Ordinal);
        var versionSuffix = s.StatementVersion > 0 ? $"v{s.StatementVersion}" : "XemTruoc";
        return $"BangKeSanLuong_{SanitizeCode(s.ContractCode)}_{startCompact}_{endCompact}_{versionSuffix}{extension}";
    }

    private static string SanitizeCode(string value)
    {
        var chars = value.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray();
        return chars.Length > 0 ? new string(chars) : "KySanLuong";
    }

    private static string VnDate(string? isoDate)
    {
        if (string.IsNullOrWhiteSpace(isoDate)) return "—";
        return DateOnly.TryParseExact(isoDate, ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : isoDate;
    }

    private static string FormatQty(decimal quantity) =>
        quantity.ToString("#,##0.####", Vi);

    public static byte[] RenderPdf(ProductionStatementDetail s, DateTimeOffset exportedAt) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(x => x.FontSize(9.5f));

            page.Header().Column(col =>
            {
                col.Item().Text("CÔNG TY ABC").Bold().FontSize(12);
                col.Item().PaddingTop(10).AlignCenter().Text("BẢNG KÊ ĐỐI SOÁT SẢN LƯỢNG THỰC HIỆN").Bold().FontSize(15);
                col.Item().AlignCenter().Text($"{s.PeriodName} ({VnDate(s.PeriodStart)} – {VnDate(s.PeriodEnd)}) · {VersionLabel(s.StatementVersion)}").SemiBold();
                col.Item().PaddingTop(10).Text($"Khách hàng: {s.CustomerName} ({s.CustomerCode}) — MST: {s.CustomerTaxCode}");
                if (!string.IsNullOrWhiteSpace(s.CustomerAddress))
                {
                    col.Item().Text($"Địa chỉ: {s.CustomerAddress}");
                }
                col.Item().Text($"Hợp đồng: {s.ContractCode} — {s.ContractName}");
            });

            page.Content().PaddingVertical(12).Column(col =>
            {
                col.Item().Text("1. Tổng hợp sản lượng theo dịch vụ").Bold().FontSize(10.5f);
                col.Item().PaddingTop(4).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28);
                        c.ConstantColumn(80);
                        c.RelativeColumn(3);
                        c.ConstantColumn(65);
                        c.ConstantColumn(55);
                        c.ConstantColumn(85);
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "STT", "Mã DV", "Tên dịch vụ", "ĐVT", "Số dòng", "Tổng số lượng" })
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(4).Text(title).Bold();
                        }
                    });

                    var idx = 0;
                    foreach (var line in s.SummaryLines)
                    {
                        Cell(table).Text((++idx).ToString(CultureInfo.InvariantCulture));
                        Cell(table).Text(line.ServiceCode);
                        Cell(table).Text(line.ServiceName);
                        Cell(table).Text(line.Unit);
                        Cell(table).AlignRight().Text(line.VoucherCount.ToString(CultureInfo.InvariantCulture));
                        Cell(table).AlignRight().Text(FormatQty(line.TotalQuantity));
                    }
                });

                col.Item().PaddingTop(14).Text("2. Chi tiết chứng từ sản lượng phát sinh trong kỳ").Bold().FontSize(10.5f);
                col.Item().PaddingTop(4).Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(26);
                        c.ConstantColumn(64);
                        c.ConstantColumn(68);
                        c.RelativeColumn(2.4f);
                        c.ConstantColumn(68);
                        c.ConstantColumn(54);
                        c.RelativeColumn(1.4f);
                        c.ConstantColumn(64);
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "STT", "Ngày PS", "Mã DV", "Dịch vụ", "Số lượng", "ĐVT", "Số chứng từ", "Ngày CT" })
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(4).Text(title).Bold();
                        }
                    });

                    var idx = 0;
                    foreach (var v in s.VolumeLines)
                    {
                        Cell(table).Text((++idx).ToString(CultureInfo.InvariantCulture));
                        Cell(table).Text(VnDate(v.OccurrenceDate));
                        Cell(table).Text(v.ServiceCode);
                        Cell(table).Text(v.ServiceName);
                        Cell(table).AlignRight().Text(FormatQty(v.Quantity));
                        Cell(table).Text(v.Unit);
                        Cell(table).Text(v.DocumentNumber ?? "—");
                        Cell(table).Text(VnDate(v.DocumentDate));
                    }
                });

                col.Item().PaddingTop(18).Row(row =>
                {
                    row.RelativeItem().AlignCenter().Column(sign =>
                    {
                        sign.Item().Text("ĐẠI DIỆN CÔNG TY ABC").Bold();
                        sign.Item().Text("(Ký, ghi rõ họ tên)").Italic().FontSize(8.5f);
                    });
                    row.RelativeItem().AlignCenter().Column(sign =>
                    {
                        sign.Item().Text("XÁC NHẬN CỦA KHÁCH HÀNG").Bold();
                        sign.Item().Text("(Ký, đóng dấu xác nhận đối soát)").Italic().FontSize(8.5f);
                    });
                });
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
        }))
        .WithMetadata(new DocumentMetadata
        {
            Title = $"Bảng kê sản lượng {s.ContractCode} - {s.PeriodName} ({VersionLabel(s.StatementVersion)})",
        })
        .GeneratePdf();

    public static byte[] RenderExcel(ProductionStatementDetail s, DateTimeOffset exportedAt)
    {
        using var workbook = new XLWorkbook();

        var summarySheet = workbook.Worksheets.Add("Tổng hợp");
        summarySheet.Cell(1, 1).Value = "CÔNG TY ABC — BẢNG KÊ ĐỐI SOÁT SẢN LƯỢNG THỰC HIỆN";
        summarySheet.Cell(1, 1).Style.Font.Bold = true;
        summarySheet.Cell(1, 1).Style.Font.FontSize = 13;

        summarySheet.Cell(2, 1).Value = "Khách hàng";
        summarySheet.Cell(2, 2).Value = $"{s.CustomerName} ({s.CustomerCode})";
        summarySheet.Cell(3, 1).Value = "Mã số thuế";
        summarySheet.Cell(3, 2).Value = s.CustomerTaxCode;
        summarySheet.Cell(4, 1).Value = "Hợp đồng";
        summarySheet.Cell(4, 2).Value = $"{s.ContractCode} — {s.ContractName}";
        summarySheet.Cell(5, 1).Value = "Kỳ sản lượng";
        summarySheet.Cell(5, 2).Value = $"{s.PeriodName} ({VnDate(s.PeriodStart)} - {VnDate(s.PeriodEnd)})";
        summarySheet.Cell(6, 1).Value = "Phiên bản bản kê";
        summarySheet.Cell(6, 2).Value = VersionLabel(s.StatementVersion);
        summarySheet.Cell(7, 1).Value = "Thời điểm kết xuất";
        summarySheet.Cell(7, 2).Value = exportedAt.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        for (var r = 2; r <= 7; r++)
        {
            summarySheet.Cell(r, 1).Style.Font.Bold = true;
        }

        string[] summaryHeaders = ["STT", "Mã dịch vụ", "Tên dịch vụ", "Đơn vị tính", "Số dòng chứng từ", "Tổng số lượng"];
        for (var c = 0; c < summaryHeaders.Length; c++)
        {
            var cell = summarySheet.Cell(9, c + 1);
            cell.Value = summaryHeaders[c];
            cell.Style.Font.Bold = true;
        }

        for (var i = 0; i < s.SummaryLines.Count; i++)
        {
            var line = s.SummaryLines[i];
            var row = 10 + i;
            summarySheet.Cell(row, 1).Value = i + 1;
            summarySheet.Cell(row, 2).Value = line.ServiceCode;
            summarySheet.Cell(row, 3).Value = line.ServiceName;
            summarySheet.Cell(row, 4).Value = line.Unit;
            summarySheet.Cell(row, 5).Value = line.VoucherCount;
            summarySheet.Cell(row, 6).Value = line.TotalQuantity;
        }

        summarySheet.Column(1).Width = 8;
        summarySheet.Column(2).Width = 20;
        summarySheet.Column(3).Width = 42;
        summarySheet.Column(4).Width = 18;
        summarySheet.Column(5).Width = 18;
        summarySheet.Column(6).Width = 20;

        var detailSheet = workbook.Worksheets.Add("Chi tiết sản lượng");
        string[] detailHeaders = ["STT", "Ngày phát sinh", "Mã dịch vụ", "Tên dịch vụ", "Số lượng", "Đơn vị tính", "Số chứng từ", "Ngày chứng từ", "Ghi chú điều chỉnh"];
        for (var c = 0; c < detailHeaders.Length; c++)
        {
            var cell = detailSheet.Cell(1, c + 1);
            cell.Value = detailHeaders[c];
            cell.Style.Font.Bold = true;
        }

        for (var i = 0; i < s.VolumeLines.Count; i++)
        {
            var v = s.VolumeLines[i];
            var row = 2 + i;
            detailSheet.Cell(row, 1).Value = i + 1;
            detailSheet.Cell(row, 2).Value = VnDate(v.OccurrenceDate);
            detailSheet.Cell(row, 3).Value = v.ServiceCode;
            detailSheet.Cell(row, 4).Value = v.ServiceName;
            detailSheet.Cell(row, 5).Value = v.Quantity;
            detailSheet.Cell(row, 6).Value = v.Unit;
            detailSheet.Cell(row, 7).Value = v.DocumentNumber ?? string.Empty;
            detailSheet.Cell(row, 8).Value = v.DocumentDate is not null ? VnDate(v.DocumentDate) : string.Empty;
            detailSheet.Cell(row, 9).Value = v.AdjustmentReason ?? string.Empty;
        }

        detailSheet.Column(1).Width = 8;
        detailSheet.Column(2).Width = 16;
        detailSheet.Column(3).Width = 18;
        detailSheet.Column(4).Width = 38;
        detailSheet.Column(5).Width = 16;
        detailSheet.Column(6).Width = 16;
        detailSheet.Column(7).Width = 22;
        detailSheet.Column(8).Width = 16;
        detailSheet.Column(9).Width = 36;

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static IContainer Cell(TableDescriptor table) => table.Cell().Border(0.5f).Padding(4);
}
