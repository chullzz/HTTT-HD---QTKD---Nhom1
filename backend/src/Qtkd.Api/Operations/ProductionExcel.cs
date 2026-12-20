using System.Globalization;
using ClosedXML.Excel;

namespace Qtkd.Api.Operations;

public record ExcelReadResult(string? Error, List<RawVolumeRow> Rows)
{
    public bool IsValid => Error is null;
}

/// <summary>Đọc tệp Excel sản lượng và sinh tệp mẫu (PB-35, TASK-83).</summary>
public static class ProductionExcel
{
    public const string ColumnServiceCode = "Mã dịch vụ";
    public const string ColumnOccurrenceDate = "Ngày phát sinh";
    public const string ColumnQuantity = "Số lượng";
    public const string ColumnDocumentNumber = "Số chứng từ";
    public const string ColumnDocumentDate = "Ngày chứng từ";

    private static readonly string[] RequiredColumns = [ColumnServiceCode, ColumnOccurrenceDate, ColumnQuantity, ColumnDocumentNumber];

    /// <summary>
    /// Đọc dòng dữ liệu (từ dòng 2) của trang tính đầu tiên. Chỉ báo lỗi cho cả tệp khi tệp hỏng,
    /// thiếu cột bắt buộc hoặc quá nhiều dòng; lỗi từng dòng do <see cref="VolumeRowValidator"/> xử lý.
    /// Số dòng của <see cref="RawVolumeRow.RowNumber"/> chính là số dòng trong Excel.
    /// </summary>
    public static ExcelReadResult Read(Stream stream)
    {
        try
        {
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheets.FirstOrDefault();
            if (sheet is null)
            {
                return Fail("Tệp Excel không có trang tính nào.");
            }

            var columns = FindColumns(sheet);
            var missing = RequiredColumns.Where(name => !columns.ContainsKey(name)).ToList();
            if (missing.Count > 0)
            {
                return Fail($"Tệp Excel thiếu cột bắt buộc: {string.Join(", ", missing)}. Vui lòng dùng tệp mẫu.");
            }

            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
            if (lastRow - 1 > ProductionVolumeRules.MaxImportRows)
            {
                return Fail($"Tệp có quá nhiều dòng, tối đa {ProductionVolumeRules.MaxImportRows} dòng dữ liệu.");
            }

            var rows = new List<RawVolumeRow>();
            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var row = new RawVolumeRow(
                    rowNumber,
                    CellText(sheet, rowNumber, columns, ColumnServiceCode),
                    CellText(sheet, rowNumber, columns, ColumnOccurrenceDate),
                    CellText(sheet, rowNumber, columns, ColumnQuantity),
                    CellText(sheet, rowNumber, columns, ColumnDocumentNumber),
                    CellText(sheet, rowNumber, columns, ColumnDocumentDate),
                    QuantityIsText: sheet.Cell(rowNumber, columns[ColumnQuantity]).DataType == XLDataType.Text);

                // Dòng trống hoàn toàn (thường là dòng thừa cuối tệp) không phải dữ liệu.
                if (row.ServiceCode is null && row.OccurrenceDate is null && row.Quantity is null
                    && row.DocumentNumber is null && row.DocumentDate is null)
                {
                    continue;
                }

                rows.Add(row);
            }

            return new ExcelReadResult(null, rows);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Fail("Không đọc được tệp Excel. Tệp có thể bị hỏng hoặc không phải định dạng .xlsx.");
        }
    }

    /// <summary>Tệp mẫu: trang "Sản lượng" có dòng tiêu đề, trang "Hướng dẫn" giải thích từng cột.</summary>
    public static byte[] BuildTemplate()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sản lượng");
        string[] headers = [ColumnServiceCode, ColumnOccurrenceDate, ColumnQuantity, ColumnDocumentNumber, ColumnDocumentDate];
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            sheet.Column(i + 1).Width = 20;
        }

        var guide = workbook.Worksheets.Add("Hướng dẫn");
        string[][] lines =
        [
            ["Cột", "Bắt buộc", "Mô tả"],
            [ColumnServiceCode, "Có", "Mã dịch vụ trong danh mục, dịch vụ phải đang hoạt động."],
            [ColumnOccurrenceDate, "Có", "Ngày phát sinh, định dạng yyyy-MM-dd hoặc dd/MM/yyyy; nằm trong kỳ và thời hạn hợp đồng."],
            [ColumnQuantity, "Có", "Số lớn hơn 0, tối đa 4 chữ số thập phân."],
            [ColumnDocumentNumber, "Có", "Số chứng từ của lần ghi nhận."],
            [ColumnDocumentDate, "Không", "Ngày chứng từ, định dạng yyyy-MM-dd hoặc dd/MM/yyyy."],
            ["", "", $"Nhập dữ liệu từ dòng 2 của trang \"Sản lượng\", tối đa {ProductionVolumeRules.MaxImportRows} dòng."],
        ];
        for (var r = 0; r < lines.Length; r++)
        {
            for (var c = 0; c < lines[r].Length; c++)
            {
                guide.Cell(r + 1, c + 1).Value = lines[r][c];
            }
        }

        guide.Row(1).Style.Font.Bold = true;
        guide.Column(1).Width = 20;
        guide.Column(3).Width = 90;

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static ExcelReadResult Fail(string error) => new(error, []);

    private static Dictionary<string, int> FindColumns(IXLWorksheet sheet)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lastColumn = sheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
        for (var column = 1; column <= lastColumn; column++)
        {
            var header = sheet.Cell(1, column).GetFormattedString().Trim();
            if (header.Length > 0 && !columns.ContainsKey(header))
            {
                columns[header] = column;
            }
        }

        return columns;
    }

    /// <summary>Đưa ô về chữ chuẩn hóa; ô ngày thành yyyy-MM-dd, ô số thành số theo kiểu invariant; ô trống thành null.</summary>
    private static string? CellText(IXLWorksheet sheet, int row, Dictionary<string, int> columns, string column)
    {
        if (!columns.TryGetValue(column, out var columnNumber))
        {
            return null;
        }

        var cell = sheet.Cell(row, columnNumber);
        if (cell.IsEmpty())
        {
            return null;
        }

        string text;
        if (cell.DataType == XLDataType.DateTime)
        {
            text = cell.GetDateTime().ToString(ProductionVolumeRules.DateFormat, CultureInfo.InvariantCulture);
        }
        else if (cell.DataType == XLDataType.Number)
        {
            // Số quá lớn không đổi được sang decimal; để nguyên dạng chữ cho bước kiểm tra báo "không hợp lệ".
            var number = cell.GetDouble();
            text = Math.Abs(number) < 1e15
                ? ((decimal)number).ToString(CultureInfo.InvariantCulture)
                : number.ToString("R", CultureInfo.InvariantCulture);
        }
        else
        {
            text = cell.GetString();
        }

        text = text.Trim();
        return text.Length == 0 ? null : text;
    }
}
