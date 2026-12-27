using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Qtkd.Api.Attachments;

namespace Qtkd.Api.Billing;

public static class ReceivableReconciliationConstants
{
    public const string RequestType = "ReceivableReconciliation";
    public const string RelatedEntityType = "Receivable";

    public const string StatusSubmitted = "Submitted";
    public const string StatusInProgress = "InProgress";
    public const string StatusResolved = "Resolved";
    public const string StatusClosed = "Closed";

    public static readonly string[] AllStatuses =
    [
        StatusSubmitted,
        StatusInProgress,
        StatusResolved,
        StatusClosed,
    ];

    public const int MaxContentLength = 2000;
    public const int MaxExchangeMessageLength = 2000;
    public const int MaxResolutionLength = 2000;
    public const int MaxPaymentReferenceLength = 200;

    public const string AuthorCustomer = "Customer";
    public const string AuthorAccountant = "Accountant";

    public static bool IsFinalStatus(string? status) =>
        string.Equals(status, StatusResolved, StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, StatusClosed, StringComparison.OrdinalIgnoreCase);

    public static string? NormalizeStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return AllStatuses.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record CustomerRequestExchangeItem(
    Guid Id,
    string AuthorType,
    Guid AuthorId,
    string AuthorName,
    string Message,
    List<StoredAttachment> Attachments,
    DateTimeOffset CreatedAt,
    string Visibility = AttachmentVisibilities.Customer);

public static class CustomerRequestExchanges
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static List<CustomerRequestExchangeItem> FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<CustomerRequestExchangeItem>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string ToJson(IReadOnlyList<CustomerRequestExchangeItem> items) =>
        JsonSerializer.Serialize(items, JsonOptions);

    public static bool IsCustomerVisible(CustomerRequestExchangeItem item) =>
        !string.Equals(item.Visibility, AttachmentVisibilities.Internal, StringComparison.OrdinalIgnoreCase);
}

public sealed record ParsedPaymentRecord(
    Guid? Id,
    string ReferenceKey,
    DateTimeOffset PaidAt,
    DateOnly PaidDay,
    decimal Amount,
    string? Method,
    string? DocumentNumber,
    string? Note,
    Guid? RecordedBy,
    DateTimeOffset? RecordedAt,
    IReadOnlyList<StoredAttachment> Attachments);

/// <summary>
/// Đọc cột JSONB <see cref="Receivable.PaymentRecords"/>, tương thích cả dữ liệu mẫu cũ
/// (chỉ có paidAt, amount, method, note) lẫn bản ghi đầy đủ của UC-45 (có id, documentNumber, attachments, recordedBy, recordedAt).
/// </summary>
public static class ReceivablePaymentRecordParser
{
    public static IReadOnlyList<ParsedPaymentRecord> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];

            var items = new List<ParsedPaymentRecord>();
            var index = 0;

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                index++;
                if (element.ValueKind != JsonValueKind.Object) continue;

                var id = TryGetGuid(element, "id");
                var paidAt = TryGetDateTimeOffset(element, "paidAt") ?? DateTimeOffset.MinValue;
                var amount = TryGetDecimal(element, "amount") ?? 0m;
                var method = TryGetString(element, "method");
                var documentNumber = TryGetString(element, "documentNumber");
                var note = TryGetString(element, "note");
                var recordedBy = TryGetGuid(element, "recordedBy");
                var recordedAt = TryGetDateTimeOffset(element, "recordedAt");
                var attachments = ParseAttachments(element);

                var referenceKey = id.HasValue
                    ? id.Value.ToString()
                    : !string.IsNullOrWhiteSpace(documentNumber)
                        ? documentNumber.Trim()
                        : $"legacy-{index}";

                var paidDay = DateOnly.FromDateTime(paidAt.UtcDateTime);

                items.Add(new ParsedPaymentRecord(
                    Id: id,
                    ReferenceKey: referenceKey,
                    PaidAt: paidAt,
                    PaidDay: paidDay,
                    Amount: amount,
                    Method: method,
                    DocumentNumber: documentNumber,
                    Note: note,
                    RecordedBy: recordedBy,
                    RecordedAt: recordedAt,
                    Attachments: attachments));
            }

            return items
                .OrderByDescending(p => p.PaidAt)
                .ThenBy(p => p.ReferenceKey, StringComparer.Ordinal)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static ParsedPaymentRecord? FindByReference(IReadOnlyList<ParsedPaymentRecord> records, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        var trimmed = reference.Trim();

        return records.FirstOrDefault(r =>
            string.Equals(r.ReferenceKey, trimmed, StringComparison.OrdinalIgnoreCase)
            || (r.Id.HasValue && string.Equals(r.Id.Value.ToString(), trimmed, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(r.DocumentNumber)
                && string.Equals(r.DocumentNumber.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)));
    }

    private static List<StoredAttachment> ParseAttachments(JsonElement parent)
    {
        if (!TryGetPropertyIgnoreCase(parent, "attachments", out var arrayEl)
            || arrayEl.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<StoredAttachment>();
        foreach (var item in arrayEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var id = TryGetGuid(item, "id");
            var storagePath = TryGetString(item, "storagePath");
            if (!id.HasValue || string.IsNullOrWhiteSpace(storagePath)) continue;

            var fileName = TryGetString(item, "fileName") ?? "chung-tu";
            var contentType = TryGetString(item, "contentType") ?? "application/octet-stream";
            var sizeBytes = TryGetInt64(item, "sizeBytes") ?? 0;
            var checksum = TryGetString(item, "checksumSha256") ?? string.Empty;
            var uploadedBy = TryGetGuid(item, "uploadedById") ?? Guid.Empty;
            var uploadedAt = TryGetDateTimeOffset(item, "uploadedAt") ?? DateTimeOffset.UtcNow;
            var visibility = TryGetString(item, "visibility") ?? AttachmentVisibilities.Customer;

            list.Add(new StoredAttachment(
                id.Value,
                fileName,
                contentType,
                sizeBytes,
                checksum,
                storagePath,
                uploadedBy,
                uploadedAt,
                visibility));
        }

        return list;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetString(JsonElement obj, string name) =>
        TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static Guid? TryGetGuid(JsonElement obj, string name)
    {
        var text = TryGetString(obj, name);
        return Guid.TryParse(text, out var parsed) ? parsed : null;
    }

    private static decimal? TryGetDecimal(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var dec)) return dec;
        if (el.ValueKind == JsonValueKind.String
            && decimal.TryParse(el.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return null;
    }

    private static long? TryGetInt64(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var val)) return val;
        return null;
    }

    private static DateTimeOffset? TryGetDateTimeOffset(JsonElement obj, string name)
    {
        var text = TryGetString(obj, name);
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
            return dto;
        if (DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return ReceivableStatuses.ToStoredDueDate(day);
        return null;
    }
}

public static class ReceivableAttachmentValidator
{
    public static void ValidateFiles(IReadOnlyList<IFormFile> files, Dictionary<string, string[]> errors)
    {
        if (files.Count == 0) return;

        var fileErrors = new List<string>();
        if (files.Count > AttachmentRules.MaxFilesPerUpload)
        {
            fileErrors.Add($"Chỉ được đính kèm tối đa {AttachmentRules.MaxFilesPerUpload} tệp mỗi lần gửi.");
        }

        foreach (var file in files)
        {
            var safeName = AttachmentRules.SafeFileName(file.FileName);
            var ext = Path.GetExtension(safeName).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(ext) || !AttachmentRules.AllowedExtensions.Contains(ext))
            {
                fileErrors.Add($"Tệp '{safeName}' sai định dạng cho phép ({AttachmentRules.AllowedExtensionsText}).");
            }

            if (file.Length <= 0)
            {
                fileErrors.Add($"Tệp '{safeName}' không có nội dung.");
            }
            else if (file.Length > AttachmentRules.MaxFileSizeBytes)
            {
                fileErrors.Add($"Tệp '{safeName}' vượt quá dung lượng tối đa 10 MB.");
            }
        }

        if (fileErrors.Count > 0)
        {
            errors["files"] = [.. fileErrors];
        }
    }

    public static async Task<string> ComputeFilesFingerprintAsync(
        IReadOnlyList<IFormFile> files,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0) return string.Empty;

        var parts = new List<string>(files.Count);
        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
            parts.Add($"{AttachmentRules.SafeFileName(file.FileName)}:{file.Length}:{hash}");
        }

        return string.Join("|", parts);
    }

    public static string ComputeSha256(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
