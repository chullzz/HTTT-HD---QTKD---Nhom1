using System.Text.Json;

namespace Qtkd.Api.Attachments;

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
    DateTimeOffset UploadedAt);

/// <summary>Chuyển danh sách Tệp đính kèm sang và từ chuỗi JSON của cột <c>attachments</c>.</summary>
public static class StoredAttachments
{
    public static string ToJson(IReadOnlyList<StoredAttachment> attachments) => JsonSerializer.Serialize(attachments);

    public static List<StoredAttachment> FromJson(string json) => JsonSerializer.Deserialize<List<StoredAttachment>>(json) ?? [];
}
