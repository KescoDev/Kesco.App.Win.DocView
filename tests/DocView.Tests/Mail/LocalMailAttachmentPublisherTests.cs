using DocView.Application;
using DocView.Infrastructure;

namespace DocView.Tests.Mail;

public sealed class LocalMailAttachmentPublisherTests
{
    [Fact]
    public async Task PartialCopyCannotPublishAndSuccessfulCopyCannotOverwriteExistingFile()
    {
        string directory = Path.Combine(Path.GetTempPath(), "docview-mail-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); string destination = Path.Combine(directory, "attachment.bin");
        var publisher = new LocalMailAttachmentPublisher();
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(async () => await publisher.PublishAsync(destination, async (stream, token) =>
            { await stream.WriteAsync(new byte[] { 1, 2 }, token); throw new IOException("Synthetic copy failure."); }, default));
            Assert.Empty(Directory.GetFiles(directory));
            await publisher.PublishAsync(destination, async (stream, token) =>
            { await stream.WriteAsync(new byte[] { 3, 4, 5 }, token); return 3; }, default);
            bool copied = false;
            await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await publisher.PublishAsync(destination, (_, _) =>
            { copied = true; return ValueTask.FromResult(0L); }, default));
            Assert.False(copied); Assert.Equal(new byte[] { 3, 4, 5 }, await File.ReadAllBytesAsync(destination));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { if (File.Exists(destination)) File.Delete(destination); Directory.Delete(directory, false); }
    }
}
