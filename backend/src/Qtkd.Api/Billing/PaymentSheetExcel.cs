using System.Globalization;
using ClosedXML.Excel;

namespace Qtkd.Api.Billing;

/// <summary>Xuất Bảng thanh toán ra tệp Excel (.xlsx) phục vụ đối soát (UC-40, PB-42).</summary>
public static class PaymentSheetExcel
{
    public static byte[] Render(PaymentSheetDetail sheet, DateTimeOffset exportedAt)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("BangThanhToan");

        var title = sheet switch
        {
            { AdjustmentKind: PaymentSheetAdjustmentKinds.Cancellation } => "BẢNG HỦY BẢNG THANH TOÁN",
            { IsAdjustment: true } => "BẢNG THANH TOÁN ĐIỀU CHỈNH",
            _ => "BẢNG THANH TOÁN",
        };

        ws.Cell(1, 1).Value = "CÔNG TY ABC";
        ws.Cell(1, 1).Style.Font.Bold = true;

        ws.Range(2, 1, 2, 10).Merge().Value = title;
        ws.Cell(2, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Range(3, 1, 3, 10).Merge().Value = sheet.Code;
        ws.Cell(3, 1).Style.Font.Bold = true;
        ws.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Cell(5, 1).Value = "Khách hàng:";
        ws.Cell(5, 2).Value = $"{sheet.CustomerCode} - {sheet.CustomerName}";
        ws.Cell(6, 1).Value = "Hợp đồng:";
        ws.Cell(6, 2).Value = $"{sheet.ContractCode} - {sheet.ContractName}";
        ws.Cell(7, 1).Value = "Kỳ sản lượng:";
        ws.Cell(7, 2).Value = $"{sheet.PeriodName} ({FormatDate(sheet.PeriodStart)} - {FormatDate(sheet.PeriodEnd)})";
        ws.Cell(8, 1).Value = "Ngày xuất:";
        ws.Cell(8, 2).Value = exportedAt.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        var headerRow = 10;
        if (sheet.IsAdjustment)
        {
            ws.Cell(9, 1).Value = "Bảng gốc / Lý do:";
            ws.Cell(9, 2).Value = $"{sheet.OriginalPaymentSheetCode} — {sheet.AdjustmentReason}";
            headerRow = 11;
        }

        string[] headers =
        [
            "STT",
            "Mã dịch vụ",
            "Tên dịch vụ",
            "Bảng giá áp dụng",
            "ĐVT",
            "Số lượng",
            "Đơn giá (VNĐ)",
            "Thành tiền",
            "Thuế suất (%)",
            "Tiền thuế",
        ];

        for (var col = 0; col < headers.Length; col++)
        {
            var cell = ws.Cell(headerRow, col + 1);
            cell.Value = headers[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        var row = headerRow + 1;
        for (var i = 0; i < sheet.Lines.Count; i++)
        {
            var line = sheet.Lines[i];
            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = line.ServiceCode;
            ws.Cell(row, 3).Value = line.ServiceName;
            ws.Cell(row, 4).Value = $"{line.PriceListCode} (v{line.PriceListVersionNumber})";
            ws.Cell(row, 5).Value = line.Unit;
            ws.Cell(row, 6).Value = line.Quantity;
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.####";
            ws.Cell(row, 7).Value = line.UnitPrice;
            ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0.##";
            ws.Cell(row, 8).Value = line.LineTotal;
            ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.##";
            ws.Cell(row, 9).Value = line.TaxRate * 100m;
            ws.Cell(row, 9).Style.NumberFormat.Format = "0.##";
            ws.Cell(row, 10).Value = line.TaxAmount;
            ws.Cell(row, 10).Style.NumberFormat.Format = "#,##0.##";

            for (var col = 1; col <= headers.Length; col++)
            {
                ws.Cell(row, col).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            }

            row++;
        }

        row++;
        ws.Cell(row, 7).Value = "Tổng tiền trước thuế:";
        ws.Cell(row, 7).Style.Font.Bold = true;
        ws.Cell(row, 8).Value = sheet.Subtotal;
        ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.##";
        ws.Cell(row, 8).Style.Font.Bold = true;

        row++;
        ws.Cell(row, 7).Value = "Tổng tiền thuế:";
        ws.Cell(row, 7).Style.Font.Bold = true;
        ws.Cell(row, 8).Value = sheet.TotalTax;
        ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.##";
        ws.Cell(row, 8).Style.Font.Bold = true;

        row++;
        ws.Cell(row, 7).Value = "Tổng cộng thanh toán:";
        ws.Cell(row, 7).Style.Font.Bold = true;
        ws.Cell(row, 8).Value = sheet.GrandTotal;
        ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.##";
        ws.Cell(row, 8).Style.Font.Bold = true;

        ws.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string FormatDate(DateTimeOffset value) =>
        value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
