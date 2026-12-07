using System.Globalization;
using System.Security.Cryptography;

namespace Qtkd.Api.Attachments;

/// <summary>Quy định chung cho tệp đính kèm tải lên.</summary>
public static class AttachmentRules
{
    public const int MaxFilesPerUpload = 10;

    public const long MaxFileSizeBytes = 10 * 1024 * 1024;

    public static readonly string[] AllowedExtensions = [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg"];

    public static string AllowedExtensionsText => string.Join(", ", AllowedExtensions);

    /// <summary>
    /// Cắt mọi tiền tố đường dẫn khỏi tên tệp do client gửi lên, không phụ thuộc hệ điều hành.
    /// Không dùng <see cref="Path.GetFileName(string)"/> vì trên Linux ký tự '\' không phải dấu
    /// phân cách thư mục, nên tên kiểu @"..\..\etc\passwd.pdf" sẽ bị giữ nguyên.
    /// </summary>
    public static string SafeFileName(string? fileName)
    {
        var name = fileName ?? string.Empty;
        var cut = name.LastIndexOfAny(['/', '\\', ':']);
        return cut >= 0 ? name[(cut + 1)..] : name;
    }
}

public record StoredFile(string StoragePath, string ChecksumSha256, long SizeBytes);

/// <summary>Lưu tệp lên đĩa. Tên tệp trên đĩa là id của tệp đính kèm, không dùng tên người dùng đặt (tránh ghi đè và path traversal).</summary>
public interface IAttachmentStorage
{
    Task<StoredFile> SaveAsync(Guid attachmentId, IFormFile file, CancellationToken cancellationToken);

    /// <summary>Xóa tệp đã lưu; bỏ qua nếu tệp không còn.</summary>
    void Delete(string storagePath);

    /// <summary>Mở tệp đã lưu để đọc; trả <c>null</c> nếu tệp không còn hoặc đường dẫn nằm ngoài thư mục lưu trữ.</summary>
    Stream? OpenRead(string storagePath);
}

public sealed class DiskAttachmentStorage(string rootPath, TimeProvider? clock = null) : IAttachmentStorage
{
    public async Task<StoredFile> SaveAsync(Guid attachmentId, IFormFile file, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var utcNow = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var relativePath = Path.Combine(utcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture), attachmentId.ToString("N") + extension);
        var fullPath = Path.Combine(rootPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        var created = false;
        try
        {
            await using (var target = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                await using var source = file.OpenReadStream();
                await source.CopyToAsync(target, cancellationToken);
            }
            await using var saved = File.OpenRead(fullPath);
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(saved, cancellationToken));
            return new StoredFile(relativePath.Replace('\\', '/'), hash, saved.Length);
        }
        catch
        {
            if (created) File.Delete(fullPath);
            throw;
        }
    }

    public void Delete(string storagePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, storagePath));
        // Chỉ xóa bên trong thư mục lưu trữ.
        if (fullPath.StartsWith(Path.GetFullPath(rootPath), StringComparison.Ordinal))
        {
            File.Delete(fullPath);
        }
    }

    public Stream? OpenRead(string storagePath)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath)) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath));
        return fullPath.StartsWith(root, StringComparison.Ordinal) && File.Exists(fullPath)
            ? File.OpenRead(fullPath)
            : null;
    }
}
