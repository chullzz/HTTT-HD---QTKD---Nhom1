using System.Text.Json;

namespace Qtkd.Api.Attachments;

/// <summary>Phạm vi hiển thị của Tệp đính kèm (UC-52, UC-55): chỉ tệp Customer được phép hiển thị trên Cổng khách hàng.</summary>
public static class AttachmentVisibilities
{
    public const string Customer = "Customer";
    public const string Internal = "Internal";

    public static bool IsCustomerVisible(StoredAttachment attachment) =>
        !string.Equals(attachment.Visibility, Internal, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Thông tin một Tệp đính kèm, lưu trong cột JSONB <c>attachments</c> của Hồ sơ.
/// Nội dung tệp nằm trên đĩa; <see cref="StoragePath"/> là đường dẫn tương đối so với thư mục lưu trữ.
/// </summary>
public record StoredAttachment(
    Guid Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    string ChecksumSha256,
    string StoragePath,
    Guid UploadedById,
    DateTimeOffset UploadedAt,
    string Visibility = AttachmentVisibilities.Customer);

/// <summary>Chuyển danh sách Tệp đính kèm sang và từ chuỗi JSON của cột <c>attachments</c>.</summary>
public static class StoredAttachments
{
    public static string ToJson(IReadOnlyList<StoredAttachment> attachments) => JsonSerializer.Serialize(attachments);

    public static List<StoredAttachment> FromJson(string json) => JsonSerializer.Deserialize<List<StoredAttachment>>(json) ?? [];
}
