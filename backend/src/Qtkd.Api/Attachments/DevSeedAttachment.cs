using System.Globalization;
using System.Text;

namespace Qtkd.Api.Attachments;

/// <summary>
/// Sinh tệp PDF mẫu gọn nhẹ trên đĩa cho các Hồ sơ seed ở môi trường Development (TASK-102),
/// để thành viên tải hoặc xem tệp đính kèm trên giao diện không gặp lỗi thiếu tệp.
/// </summary>
public static class DevSeedAttachment
{
    public static async Task<string> CreatePdfJsonAsync(
        IAttachmentStorage storage,
        TimeProvider clock,
        Guid attachmentId,
        string fileName,
        string documentTitle,
        Guid uploadedById,
        DateTimeOffset uploadedAt,
        CancellationToken cancellationToken)
    {
        var monthFolder = clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var expectedPath = $"{monthFolder}/{attachmentId:N}.pdf";
        if (storage.OpenRead(expectedPath) is { } existing)
        {
            await existing.DisposeAsync();
            storage.Delete(expectedPath);
        }

        var bytes = BuildMinimalPdf(documentTitle);
        await using var stream = new MemoryStream(bytes);
        var formFile = new FormFile(stream, 0, bytes.Length, "files", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf",
        };

        var stored = await storage.SaveAsync(attachmentId, formFile, cancellationToken);
        var attachment = new StoredAttachment(
            attachmentId,
            fileName,
            "application/pdf",
            stored.SizeBytes,
            stored.ChecksumSha256,
            stored.StoragePath,
            uploadedById,
            uploadedAt);

        return StoredAttachments.ToJson([attachment]);
    }

    private static byte[] BuildMinimalPdf(string asciiTitle)
    {
        var safeText = asciiTitle.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var content = $"BT /F1 12 Tf 50 780 Td ({safeText}) Tj ET";
        var contentLength = Encoding.ASCII.GetByteCount(content);

        var objects = new[]
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n",
            "4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n",
            string.Create(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Length {contentLength} >>\nstream\n{content}\nendstream\nendobj\n"),
        };

        var builder = new StringBuilder("%PDF-1.4\n");
        var offsets = new int[objects.Length];
        for (var i = 0; i < objects.Length; i++)
        {
            offsets[i] = Encoding.ASCII.GetByteCount(builder.ToString());
            builder.Append(objects[i]);
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(builder.ToString());
        builder.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n");
        builder.Append("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            builder.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        builder.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(builder.ToString());
    }
}
