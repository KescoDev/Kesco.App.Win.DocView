using System.Collections.Immutable;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DocView.Tests.DocumentOutput;

/// <summary>Real native import/preparation/finished-borrow/publication, with only private synthetic files and no SQL.</summary>
public sealed class LocalImageDiskOutputTests
{
    [Fact]
    public async Task RepresentativeLargeTiffUsesRealSubsetPreparationAndReopensTwoPublishedPages()
    {
        await using var scope = new Scope(); var item = await scope.ImportAsync(false, large: true);
        var row = new LocalImageOutputRow(item) { FirstPage = "2", LastPage = "3" };
        var result = await scope.Output.ExecuteAsync(new(OutputTransport.Download, "fixture", [row.Capture()]), scope.Destination.Destination, scope.Token);
        var receipt = Assert.Single(result.Batch!.PublishedFiles);
        Assert.InRange(receipt.Length, 20L * 1024 * 1024, 32L * 1024 * 1024);
        using var reopened = Tiff.Open(Path.Combine(scope.Target, receipt.LogicalFileName), "r");
        Assert.NotNull(reopened); Assert.Equal(2, reopened.NumberOfDirectories());
        Assert.Equal(scope.OriginalHash, Hash(scope.Original)); Assert.False(result.CleanupRequired);
        Assert.Equal(0, scope.Publisher.Counters.ReservedStagingBytes);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealSubsetPublishesReadableOutputWithoutOverwritingOriginalOrCollision(bool pdf)
    {
        await using var scope = new Scope();
        var item = await scope.ImportAsync(pdf);
        var row = new LocalImageOutputRow(item) { FirstPage = "2", LastPage = "2", Name = "result" };
        string extension = pdf ? ".Pdf" : ".Tiff";
        string occupied = Path.Combine(scope.Target, "result" + extension);
        await File.WriteAllTextAsync(occupied, "foreign-file");
        var result = await scope.Output.ExecuteAsync(new(OutputTransport.Download, "fixture", [row.Capture()]), scope.Destination.Destination, scope.Token);
        var receipt = Assert.Single(Assert.IsType<DiskOutputBatchResult>(result.Batch).PublishedFiles);
        Assert.False(result.CleanupRequired); Assert.Equal("foreign-file", await File.ReadAllTextAsync(occupied));
        Assert.NotEqual(Path.GetFileName(occupied), receipt.LogicalFileName);
        Assert.Contains("_copy_", receipt.LogicalFileName);
        using var registration = scope.Provider.RegisterImport(Path.Combine(scope.Target, receipt.LogicalFileName));
        await using var reopened = await scope.Provider.OpenImportAsync(registration.Selection, scope.Token);
        Assert.Single(reopened.NativePages); Assert.Equal(receipt.Length, reopened.Bytes);
        Assert.Equal(scope.OriginalHash, Hash(scope.Original));
        Assert.Equal(0, scope.Publisher.Counters.ActiveLeases);
    }

    [Fact]
    public async Task CleanupFailureBlocksReplayThenReleasesSameOwnerWithoutDuplicatingPublishedFile()
    {
        bool fail = true;
        await using var scope = new Scope((step, _, _) => step == LocalDiskOutputStep.BeforeCleanup && fail
            ? ValueTask.FromException(new DiskOutputFilesystemException(DiskOutputIssue.AccessDenied)) : ValueTask.CompletedTask);
        try
        {
            var item = await scope.ImportAsync(false);
            var selection = new OutputSelection(OutputTransport.Download, "fixture", [item]);
            var first = await scope.Output.ExecuteAsync(selection, scope.Destination.Destination, scope.Token);
            Assert.Single(first.Batch!.PublishedFiles); Assert.True(first.CleanupRequired);
            var blocked = await scope.Output.ExecuteAsync(selection, scope.Destination.Destination, scope.Token);
            Assert.Null(blocked.Batch); Assert.True(blocked.CleanupRequired);
            Assert.Single(Directory.GetFiles(scope.Target, "*.tiff"));
            fail = false;
            Assert.True((await scope.Output.RecoverCleanupAsync(scope.Token)).CleanupCompleted);
            Assert.Single(Directory.GetFiles(scope.Target, "*.tiff"));
            Assert.Equal(0, scope.Publisher.Counters.ActiveLeases); Assert.Equal(scope.OriginalHash, Hash(scope.Original));
        }
        finally { fail = false; await scope.Output.RecoverCleanupAsync(scope.Token); }
    }

    [Fact]
    public async Task ForgedArchiveOrContentVersionAndCancelledIntentNeverPublish()
    {
        await using var scope = new Scope(); var item = await scope.ImportAsync(false);
        foreach (var facts in new[] { item.CapturedFacts with { Source = new ArchiveOutputSource(10, 20) }, item.CapturedFacts with { ContentVersion = Guid.NewGuid() } })
        {
            var result = await scope.Output.ExecuteAsync(new(OutputTransport.Download, "fixture", [item with { CapturedFacts = facts }]), scope.Destination.Destination, scope.Token);
            Assert.Null(result.Batch); Assert.Null(result.Review.Plan);
        }
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scope.Output.ExecuteAsync(new(OutputTransport.Download, "fixture", [item]), scope.Destination.Destination, cancel.Token));
        Assert.Empty(Directory.GetFiles(scope.Target)); Assert.Equal(scope.OriginalHash, Hash(scope.Original));
    }

    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-LocalOutput-" + Guid.NewGuid().ToString("N"));
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(3));
        internal ProcessEditingArtifactProvider Provider { get; }
        internal LocalDiskOutputPublisher Publisher { get; }
        internal LocalImageDiskOutput Output { get; }
        internal LocalDiskOutputRegistration Destination { get; private set; } = null!;
        internal string Target => Path.Combine(root, "target");
        internal string Original { get; private set; } = "";
        internal string OriginalHash { get; private set; } = "";
        internal CancellationToken Token => deadline.Token;
        internal Scope(Func<LocalDiskOutputStep, LocalDiskOutputHookContext, CancellationToken, ValueTask>? hook = null)
        {
            Directory.CreateDirectory(Target);
            Provider = new(Path.Combine(root, "work"), Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            Publisher = new(faultHook: hook); Output = new(Provider, Publisher);
        }
        internal async Task<OutputSelectionItem> ImportAsync(bool pdf, bool large = false)
        {
            Original = Path.Combine(root, pdf ? "original.pdf" : "original.tif");
            if (pdf) FixtureCorpus.WritePdf(Original); else if (large) WriteLargeTiff(Original); else FixtureCorpus.WriteTiff(Original, 64, 96, 3);
            OriginalHash = Hash(Original);
            Destination = await Publisher.RegisterDestinationAsync(Target, true, Token);
            using var registration = Provider.RegisterImport(Original);
            return await Output.ImportAsync(registration.Selection, Path.GetFileName(Original), Token);
        }
        public async ValueTask DisposeAsync()
        {
            await Output.DisposeAsync(); if (Destination is not null) await Destination.DisposeAsync();
            await Provider.DisposeAsync(); await Publisher.DisposeAsync(); deadline.Dispose();
            string absolute = Path.GetFullPath(root), temporary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            if (!string.Equals(Path.GetDirectoryName(absolute), temporary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(absolute).StartsWith("DocView-LocalOutput-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid test cleanup root.");
            Directory.Delete(absolute, true);
        }
    }
    // A row-sized fixture generator, not a full decoded document buffer or disk-filling stress run.
    private static void WriteLargeTiff(string path)
    {
        using var file = Tiff.Open(path, "w")!; var random = new Random(710); byte[] row = new byte[2048 * 3];
        for (int page = 0; page < 4; page++)
        {
            file.SetField(TiffTag.IMAGEWIDTH, 2048); file.SetField(TiffTag.IMAGELENGTH, 2048);
            file.SetField(TiffTag.SAMPLESPERPIXEL, 3); file.SetField(TiffTag.BITSPERSAMPLE, 8);
            file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); file.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
            file.SetField(TiffTag.COMPRESSION, Compression.NONE); file.SetField(TiffTag.ROWSPERSTRIP, 64);
            file.SetField(TiffTag.XRESOLUTION, 300d); file.SetField(TiffTag.YRESOLUTION, 300d); file.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            for (int y = 0; y < 2048; y++) { random.NextBytes(row); Assert.True(file.WriteScanline(row, y)); }
            Assert.True(file.WriteDirectory());
        }
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new InvalidOperationException("Local output must never discover archive sources.");
    }
}
