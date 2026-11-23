using Microsoft.AspNetCore.Http;
using Qtkd.Api.Attachments;

namespace Qtkd.Api.Tests.Attachments;

public class AttachmentFailureTests
{
    [Fact]
    public async Task Failed_first_file_copy_removes_partial_file_before_retry()
    {
        var root = Path.Combine(Path.GetTempPath(), "task31-storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new DiskAttachmentStorage(root);
            await using var stream = new BrokenReadStream();
            var file = new FormFile(stream, 0, 100, "Files", "price.pdf");
            await Assert.ThrowsAsync<IOException>(() => storage.SaveAsync(Guid.NewGuid(), file, CancellationToken.None));
            Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
            await using var retry = new MemoryStream([1, 2, 3]);
            var saved = await storage.SaveAsync(Guid.NewGuid(), new FormFile(retry, 0, 3, "Files", "price.pdf"), CancellationToken.None);
            Assert.Equal(3, saved.SizeBytes);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class BrokenReadStream() : MemoryStream(new byte[100])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position > 0) throw new IOException("Injected interrupted upload");
            return base.ReadAsync(buffer[..2], cancellationToken);
        }
    }
}
