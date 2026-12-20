using System.Globalization;
using System.Text.RegularExpressions;

namespace Qtkd.Api.Operations;

/// <summary>Một dòng dữ liệu thô (chữ) từ biểu mẫu hoặc tệp Excel, trước khi kiểm tra.</summary>
public record RawVolumeRow(
    int RowNumber,
    string? ServiceCode,
    string? OccurrenceDate,
    string? Quantity,
    string? DocumentNumber,
    string? DocumentDate,
    bool QuantityIsText = false);

/// <summary>Thông tin Dịch vụ dùng để đối chiếu từng dòng.</summary>
public record VolumeServiceRef(Guid Id, string Code, string Name, string Status, string Unit);

/// <summary>Dòng đã kiểm tra hợp lệ, sẵn sàng lưu.</summary>
public record ValidVolumeRow(
    int RowNumber,
    VolumeServiceRef Service,
    DateOnly OccurrenceDate,
    decimal Quantity,
    string DocumentNumber,
    DateOnly? DocumentDate);

public record RowValidation(ValidVolumeRow? Row, List<ImportRowError> Errors);

/// <summary>
/// Kiểm tra một dòng sản lượng theo UC-33 A7a (thiếu trường bắt buộc) và A7b (dữ liệu không hợp lệ).
/// Dùng chung cho nhập tay (một dòng) và import Excel (từng dòng), nên hai đường nhập luôn cùng một luật.
/// </summary>
public sealed class VolumeRowValidator
{
    private static readonly Regex DotGroupedNumber = new(@"^[1-9]\d{0,2}(\.\d{3})+$", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public const string FieldServiceCode = "serviceCode";
    public const string FieldOccurrenceDate = "occurrenceDate";
    public const string FieldQuantity = "quantity";
    public const string FieldDocumentNumber = "documentNumber";
    public const string FieldDocumentDate = "documentDate";

    private readonly DateOnly _allowedFrom;
    private readonly DateOnly _allowedTo;
    private readonly Dictionary<string, VolumeServiceRef> _services;

    /// <param name="periodStart">Ngày đầu Kỳ sản lượng.</param>
    /// <param name="periodEnd">Ngày cuối Kỳ sản lượng (bao gồm).</param>
    /// <param name="contractStart">Ngày bắt đầu hiệu lực của Hợp đồng.</param>
    /// <param name="contractEnd">Ngày hết hiệu lực của Hợp đồng (bao gồm).</param>
    /// <param name="services">Danh mục Dịch vụ tra theo mã (không phân biệt hoa thường).</param>
    public VolumeRowValidator(
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly contractStart,
        DateOnly contractEnd,
        IEnumerable<VolumeServiceRef> services)
    {
        // Ngày phát sinh phải nằm trong kỳ và trong thời hạn hiệu lực của Hợp đồng.
        _allowedFrom = periodStart > contractStart ? periodStart : contractStart;
        _allowedTo = periodEnd < contractEnd ? periodEnd : contractEnd;
        _services = services.ToDictionary(service => service.Code.Trim().ToUpperInvariant());
    }

    public RowValidation Validate(RawVolumeRow raw)
    {
        var errors = new List<ImportRowError>();

        var service = FindService(raw, errors);
        var occurrence = ParseOccurrence(raw, errors);
        var quantity = ParseQuantity(raw, errors);
        var documentNumber = ParseDocumentNumber(raw, errors);
        var documentDate = ParseDocumentDate(raw, errors);

        if (errors.Count > 0)
        {
            return new RowValidation(null, errors);
        }

        return new RowValidation(
            new ValidVolumeRow(raw.RowNumber, service!, occurrence!.Value, quantity!.Value, documentNumber!, documentDate),
            errors);
    }

    public static bool TryParseDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text?.Trim(), ProductionVolumeRules.AcceptedDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private VolumeServiceRef? FindService(RawVolumeRow raw, List<ImportRowError> errors)
    {
        var code = raw.ServiceCode?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldServiceCode, "Vui lòng nhập mã dịch vụ."));
            return null;
        }

        if (!_services.TryGetValue(code.ToUpperInvariant(), out var service))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldServiceCode, $"Mã dịch vụ '{code}' không tồn tại."));
            return null;
        }

        if (service.Status != "Active")
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldServiceCode, $"Dịch vụ '{service.Code}' đã ngừng sử dụng, không thể ghi nhận sản lượng."));
            return null;
        }

        return service;
    }

    private DateOnly? ParseOccurrence(RawVolumeRow raw, List<ImportRowError> errors)
    {
        if (string.IsNullOrWhiteSpace(raw.OccurrenceDate))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldOccurrenceDate, "Vui lòng nhập ngày phát sinh."));
            return null;
        }

        if (!TryParseDate(raw.OccurrenceDate, out var date))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldOccurrenceDate, $"Ngày phát sinh không hợp lệ (định dạng {ProductionVolumeRules.DateFormat} hoặc dd/MM/yyyy)."));
            return null;
        }

        if (date < _allowedFrom || date > _allowedTo)
        {
            errors.Add(new ImportRowError(
                raw.RowNumber,
                FieldOccurrenceDate,
                $"Ngày phát sinh phải thuộc kỳ và thời hạn hợp đồng ({_allowedFrom:dd/MM/yyyy} đến {_allowedTo:dd/MM/yyyy})."));
            return null;
        }

        return date;
    }

    private static decimal? ParseQuantity(RawVolumeRow raw, List<ImportRowError> errors)
    {
        if (string.IsNullOrWhiteSpace(raw.Quantity))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldQuantity, "Vui lòng nhập số lượng."));
            return null;
        }

        // Người Việt viết "1.000" là một nghìn; đọc theo dạng máy sẽ lưu thành 1 mà không ai biết (UC-33 A7b).
        // Chỉ áp cho giá trị người dùng gõ dạng chữ: ô số của Excel và bước xác nhận gửi số thật.
        if (raw.QuantityIsText && DotGroupedNumber.IsMatch(raw.Quantity.Trim()))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldQuantity,
                $"Số lượng \"{raw.Quantity.Trim()}\" dễ hiểu nhầm. Không dùng dấu chấm phân cách hàng nghìn, hoặc định dạng ô kiểu số."));
            return null;
        }

        if (!decimal.TryParse(raw.Quantity.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity)
            || quantity != decimal.Round(quantity, ProductionVolumeRules.QuantityScale))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldQuantity, $"Số lượng không hợp lệ (số, tối đa {ProductionVolumeRules.QuantityScale} chữ số thập phân)."));
            return null;
        }

        // Ràng buộc DB chỉ chặn số âm; nghiệp vụ yêu cầu số lượng lớn hơn 0.
        if (quantity <= 0)
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldQuantity, "Số lượng phải lớn hơn 0."));
            return null;
        }

        if (quantity >= ProductionVolumeRules.QuantityLimit)
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldQuantity, "Số lượng quá lớn."));
            return null;
        }

        return quantity;
    }

    private static string? ParseDocumentNumber(RawVolumeRow raw, List<ImportRowError> errors)
    {
        var number = raw.DocumentNumber?.Trim();
        if (string.IsNullOrEmpty(number))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldDocumentNumber, "Vui lòng nhập số chứng từ."));
            return null;
        }

        if (number.Length > ProductionVolumeRules.MaxDocumentNumberLength)
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldDocumentNumber, $"Số chứng từ tối đa {ProductionVolumeRules.MaxDocumentNumberLength} ký tự."));
            return null;
        }

        return number;
    }

    private static DateOnly? ParseDocumentDate(RawVolumeRow raw, List<ImportRowError> errors)
    {
        // Ngày chứng từ không bắt buộc, nhưng đã nhập thì phải đúng định dạng.
        if (string.IsNullOrWhiteSpace(raw.DocumentDate))
        {
            return null;
        }

        if (!TryParseDate(raw.DocumentDate, out var date))
        {
            errors.Add(new ImportRowError(raw.RowNumber, FieldDocumentDate, $"Ngày chứng từ không hợp lệ (định dạng {ProductionVolumeRules.DateFormat} hoặc dd/MM/yyyy)."));
            return null;
        }

        return date;
    }
}
