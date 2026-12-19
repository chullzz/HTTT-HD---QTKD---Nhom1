using System.Text.Json;

namespace Qtkd.Api.Contracts;

/// <summary>
/// Quy tắc nội dung Phụ lục (UC-25 bước 5, ADR 0014), dùng chung khi tạo, sửa và Gửi duyệt Phụ lục
/// để ba nơi không kiểm khác nhau. Khóa lỗi trùng tên ô của form Phụ lục.
/// </summary>
public static class AddendumRules
{
    public const string UnitPriceChange = "UnitPrice";

    public const string TermChange = "Term";

    public const string PaymentTermsChange = "PaymentTerms";

    public const string AddServiceChange = "AddService";

    /// <summary>Đọc mảng loại thay đổi từ cột JSONB <c>change_types</c> của Phụ lục.</summary>
    public static List<string> ParseChangeTypes(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<string>>(json) ?? [];

    /// <summary>
    /// Kiểm loại thay đổi và ngày của Phụ lục so với Hợp đồng gốc. Ngày chưa có (null) thì bỏ qua,
    /// bên gọi tự báo thiếu. <paramref name="newEndDate"/> chỉ có nghĩa khi chọn gia hạn (<see cref="TermChange"/>).
    /// </summary>
    public static void ValidateTerms(
        Contract parent,
        IReadOnlyCollection<string> changeTypes,
        DateOnly? effectiveDate,
        DateOnly? newEndDate,
        Dictionary<string, string[]> errors)
    {
        if (changeTypes.Count == 0)
        {
            errors["changeTypes"] = ["Vui lòng chọn ít nhất một nội dung thay đổi."];
        }
        else if (changeTypes.Any(t => !ContractRules.AddendumChangeTypes.Contains(t)))
        {
            errors["changeTypes"] = ["Nội dung thay đổi không hợp lệ."];
        }

        var parentStart = ToDate(parent.EffectiveDate);
        var parentEnd = ToDate(parent.ExpiryDate);
        if (effectiveDate is { } start && parentStart is { } from && start < from)
        {
            errors["effectiveDate"] = ["Ngày hiệu lực của phụ lục không được trước ngày hiệu lực của hợp đồng gốc."];
        }

        var renewedEnd = changeTypes.Contains(TermChange) ? newEndDate : null;
        if (renewedEnd is { } end && parentEnd is { } currentEnd && end <= currentEnd)
        {
            errors["newEndDate"] = ["Ngày kết thúc mới phải sau ngày kết thúc hiện tại của hợp đồng."];
        }

        // Phụ lục có hiệu lực trong thời hạn Hợp đồng (kể cả thời hạn mới khi gia hạn). Ngày kết thúc mới
        // đã sai thì so với thời hạn hiện tại, để không báo thêm lỗi oan ở ngày hiệu lực.
        var lastValidEnd = errors.ContainsKey("newEndDate") ? parentEnd : renewedEnd ?? parentEnd;
        if (effectiveDate is { } day && !errors.ContainsKey("effectiveDate")
            && lastValidEnd is { } lastDay && day > lastDay)
        {
            errors["effectiveDate"] = ["Ngày hiệu lực của phụ lục phải nằm trong thời hạn hợp đồng."];
        }
    }

    /// <summary>Ngày lưu ở cột <c>timestamptz</c> là 00:00 UTC của ngày đã nhập.</summary>
    public static DateOnly? ToDate(DateTimeOffset? value) => value is { } date ? DateOnly.FromDateTime(date.UtcDateTime) : null;
}
