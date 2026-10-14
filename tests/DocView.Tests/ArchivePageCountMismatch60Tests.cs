using System.Text.Json;
using DocView.Application;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class ArchivePageCountMismatch60Tests
{
    [Theory]
    [InlineData(7, 1, 0)]
    [InlineData(1, 2, 0)]
    [InlineData(1, 1, 10)]
    [InlineData(7, 1, 10)]
    public async Task ArchiveMismatchOpensActualPagesAndPersistsOnePendingNotice(int declared, int actual, int sizeOffset)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-count60-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 11545, "TIF"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, actual);
            string pending = Path.Combine(root, "pending");

            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                NullLogger<ProcessPageRenderer>.Instance, mismatchOutbox: new FilePageCountMismatchOutbox(pending));
            var image = new DocumentImage(11545, 1, "TIF", declared, [root], 0, new FileInfo(path).Length + sizeOffset);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var frame = await renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token);
            Assert.Equal(actual, frame.PageCount);
            Assert.True(await renderer.IsSourceCurrentAsync(image, frame, deadline.Token));
            Assert.Equal(actual, (await renderer.RenderThumbnailAsync(image, actual - 1, 64, 96, 0, deadline.Token)).PageCount);
            string notice = Assert.Single(Directory.GetFiles(pending, "*.json"));
            using var json = JsonDocument.Parse(File.ReadAllText(notice));
            Assert.Equal("PendingConnector", json.RootElement.GetProperty("Status").GetString());
            var mail = json.RootElement.GetProperty("Mail");
            Assert.Equal("Error [DocView]DocView.Archive:" + (sizeOffset == 0 ? "PageCountMismatch" : "ArchiveMetadataMismatch"), mail.GetProperty("Subject").GetString());
            Assert.Equal("UTF-8", mail.GetProperty("BodyEncoding").GetString());
            Assert.Contains("DatabasePages", mail.GetProperty("HtmlBody").GetString());
            Assert.Contains("ActualPages", mail.GetProperty("HtmlBody").GetString());
            Assert.Equal(declared, json.RootElement.GetProperty("Notice").GetProperty("DatabasePages").GetInt32());
            Assert.Equal(actual, json.RootElement.GetProperty("Notice").GetProperty("ActualPages").GetInt32());

            await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(image with { Format = "PDF" }, 0, 64, 96, 0, deadline.Token));
            Assert.Single(Directory.GetFiles(pending, "*.json"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ConcurrentDuplicateNoticesRemainDurableAndUnsent()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-outbox60-" + Guid.NewGuid().ToString("N"));
        try
        {
            var clock = new MailClock();
            var outbox = new FilePageCountMismatchOutbox(root, clock);
            var notice = new PageCountMismatchNotice(11560, 342, 1, 68176, Guid.NewGuid());
            await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => outbox.EnqueueAsync(notice, CancellationToken.None)));
            Assert.Single(Directory.GetFiles(root));
            await outbox.EnqueueAsync(notice with { ImageId = 11561 }, CancellationToken.None);
            Assert.Single(Directory.GetFiles(root));
            clock.Now = clock.Now.AddMinutes(19);
            await outbox.EnqueueAsync(notice, CancellationToken.None);
            Assert.Single(Directory.GetFiles(root));
            clock.Now = clock.Now.AddMinutes(1);
            await outbox.EnqueueAsync(notice, CancellationToken.None);
            Assert.Equal(2, Directory.GetFiles(root).Length);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class MailClock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
