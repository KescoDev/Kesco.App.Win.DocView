using System.Text.Json;
using DocView.Application;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using DocView.Imaging.Contracts;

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NotificationStorageFailureDoesNotPreventDisplay(bool denied)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-mail-failure60-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = ArchiveImagePath.Resolve(root, 11545, "TIF"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, 2);
            var outbox = new FaultOutbox { Error = denied ? new UnauthorizedAccessException("Synthetic denial") : new IOException("Synthetic disk failure") };
            var log = new NoticeLogger();
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                log, mismatchOutbox: outbox);
            var image = new DocumentImage(11545, 1, "TIF", 1, [root], 0, new FileInfo(path).Length + 10);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var frame = await renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token);
            Assert.Equal(2, frame.PageCount);
            Assert.True(await renderer.IsSourceCurrentAsync(image, frame, deadline.Token));
            var thumbnails = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => renderer.RenderThumbnailAsync(image, 1, 64, 96, 0, deadline.Token)));
            Assert.All(thumbnails, thumbnail => Assert.Equal(2, thumbnail.PageCount));
            Assert.Equal(1, outbox.Calls);
            Assert.Single(log.Events, id => id == 2119);
            Assert.DoesNotContain(2117, log.Events);
            Assert.Equal(1, image.DeclaredPages);
            Assert.Equal(new FileInfo(path).Length + 10, image.DeclaredBytes);
            var refusal = await Assert.ThrowsAsync<PrivatePageDecodeFailureException>(() => renderer.RenderPrivateAsync(new PageRequest(path, 0, 64, 96, 0,
                ExpectedBytes: new FileInfo(path).Length, ExpectedFormat: "TIF", ExpectedPages: 1), deadline.Token));
            Assert.Equal("IntegrityViolation", refusal.Code);
            Assert.Equal(1, outbox.Calls);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task FailedPersistenceRetriesOnLaterDemandAndOnlyDurableSuccessIsSuppressed()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-mail-recovery60-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = ArchiveImagePath.Resolve(root, 11545, "TIF"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, 2);
            string pending = Path.Combine(root, "pending"); File.WriteAllText(pending, "Blocks directory creation");
            var clock = new MailClock();
            var outbox = new FaultOutbox { Inner = new FilePageCountMismatchOutbox(pending, clock) };
            var log = new NoticeLogger();
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                log, mismatchOutbox: outbox, notificationTimeProvider: clock);
            var image = new DocumentImage(11545, 1, "TIF", 1, [root], 0, new FileInfo(path).Length);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            Assert.Equal(2, (await renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token)).PageCount);
            Assert.Equal(1, outbox.Calls); Assert.DoesNotContain(2117, log.Events);
            File.Delete(pending);
            clock.Now = clock.Now.AddSeconds(59);
            Assert.Equal(2, (await renderer.RenderThumbnailAsync(image, 1, 64, 96, 0, deadline.Token)).PageCount);
            Assert.Equal(1, outbox.Calls); Assert.False(Directory.Exists(pending));
            clock.Now = clock.Now.AddSeconds(1);
            Assert.Equal(2, (await renderer.RenderThumbnailAsync(image, 1, 64, 96, 0, deadline.Token)).PageCount);
            Assert.Equal(2, outbox.Calls);
            string record = Assert.Single(Directory.GetFiles(pending, "*.json"));
            using var json = JsonDocument.Parse(File.ReadAllText(record));
            Assert.Equal("PendingConnector", json.RootElement.GetProperty("Status").GetString());
            Assert.Single(log.Events, id => id == 2119); Assert.Single(log.Events, id => id == 2117);
            clock.Now = clock.Now.AddMinutes(19);
            await renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token);
            Assert.Single(Directory.GetFiles(pending, "*.json"));
            clock.Now = clock.Now.AddMinutes(1);
            await renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token);
            Assert.Equal(2, Directory.GetFiles(pending, "*.json").Length);
            Assert.Equal(1, image.DeclaredPages);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NotificationCancellationIsNotConvertedToDisplaySuccessOrRetryDelay(bool ioDuringCancellation)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-mail-cancel60-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = ArchiveImagePath.Resolve(root, 11545, "TIF"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, 2);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
            var outbox = new FaultOutbox { Before = _ => attempt.Cancel(),
                Error = ioDuringCancellation ? new IOException("Interrupted write") : new OperationCanceledException(attempt.Token) };
            var log = new NoticeLogger();
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                log, mismatchOutbox: outbox);
            var image = new DocumentImage(11545, 1, "TIF", 1, [root], 0, new FileInfo(path).Length);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => renderer.RenderAsync(image, 0, 64, 96, 0, attempt.Token));
            Assert.DoesNotContain(2117, log.Events); Assert.DoesNotContain(2119, log.Events);
            outbox.Before = null; outbox.Error = null;
            Assert.Equal(2, (await renderer.RenderThumbnailAsync(image, 1, 64, 96, 0, deadline.Token)).PageCount);
            Assert.Equal(2, outbox.Calls);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class FaultOutbox : IPageCountMismatchOutbox
    {
        internal Exception? Error;
        internal int Calls;
        internal IPageCountMismatchOutbox? Inner;
        internal Action<CancellationToken>? Before;
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
        { Calls++; Before?.Invoke(token); return Error is { } error ? Task.FromException(error) : Inner?.EnqueueAsync(notice, token) ?? Task.CompletedTask; }
    }

    private sealed class NoticeLogger : ILogger<ProcessPageRenderer>
    {
        internal readonly System.Collections.Concurrent.ConcurrentQueue<int> Events = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format) => Events.Enqueue(id.Id);
    }

    private sealed class MailClock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
