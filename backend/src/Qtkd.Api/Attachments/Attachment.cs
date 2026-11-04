namespace Qtkd.Api.Attachments;

/// <summary>Loại hồ sơ mà một Tệp đính kèm thuộc về. Thêm giá trị mới khi có loại Hồ sơ khác cần đính kèm tệp.</summary>
public static class AttachmentDocumentTypes
{
    public const string Contract = "Contract";
}

/// <summary>
/// Tệp đính kèm (xem CONTEXT.md): bản scan, văn bản hợp đồng... gắn với một Hồ sơ.
/// Một bảng dùng chung cho mọi loại Hồ sơ (ERD: ATTACHMENTS có DOC_TYPE); tệp nằm trên đĩa,
/// DB chỉ giữ thông tin mô tả (docs/deferred.md). Không có khóa ngoại tới Hồ sơ vì <see cref="DocumentId"/>
/// trỏ tới nhiều bảng khác nhau tùy <see cref="DocumentType"/>.
/// </summary>
public class Attachment
{
    public Guid Id { get; set; }

    /// <summary>Một trong <see cref="AttachmentDocumentTypes"/>.</summary>
    public required string DocumentType { get; set; }

    public Guid DocumentId { get; set; }

    /// <summary>Tên tệp gốc người dùng tải lên (chỉ để hiển thị, không dùng làm đường dẫn).</summary>
    public required string FileName { get; set; }

    public required string ContentType { get; set; }

    public long SizeBytes { get; set; }

    /// <summary>Mã băm SHA-256 (chữ hex thường) của nội dung tệp, để kiểm tra toàn vẹn.</summary>
    public required string ChecksumSha256 { get; set; }

    /// <summary>Đường dẫn tương đối so với thư mục lưu trữ gốc.</summary>
    public required string StoragePath { get; set; }

    public Guid UploadedById { get; set; }

    public DateTime UploadedAt { get; set; }
}
