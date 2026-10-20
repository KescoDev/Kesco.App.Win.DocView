using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using PageRequest = DocView.Imaging.Contracts.PageRequest;
using System.Buffers.Binary;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class SourceSnapshotTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Snapshot-" + Guid.NewGuid().ToString("N"));
    public SourceSnapshotTests() => Directory.CreateDirectory(Path.Combine(root, "0000"));
    public void Dispose() => Directory.Delete(root, true);
    private static ProcessPageRenderer Renderer(SourceSnapshotBudget budget) => new(Path.Combine(AppContext.BaseDirectory,
        "Worker", "DocView.Imaging.Worker.exe"), NullLogger<ProcessPageRenderer>.Instance, sourceBudget: budget);
    private static Task<SourceSnapshot> Load(Guid generation, string[] paths, SourceSnapshotBudget budget, CancellationToken token)
        => SourceSnapshot.LoadFromWorkerAsync(generation, paths, budget, Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), token);
    private DocumentImage Write(string format, int id = 1, CancellationToken lifetime = default)
    {
        string path = ArchiveImagePath.Resolve(root, id, format);
        if (format == "PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 80, 120, 3);
        return new(id, 1, format, 3, [root], 0, new FileInfo(path).Length) { SourceLifetime = lifetime };
    }

    [Theory]
    [InlineData("PDF")]
    [InlineData("TIF")]
    public async Task PagesThumbnailsRotationsRoiAndCacheValidationNeverReopenAdmittedSource(string format)
    {
        var image = Write(format); var budget = new SourceSnapshotBudget(new());
        await using (var renderer = Renderer(budget))
        {
            var frames = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => renderer.RenderAsync(image, i % 3, 100, 100, 0, default)));
            Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(image.DeclaredBytes!.Value, budget.SourceReadBytes);
            Assert.Equal(1, budget.AdmittedSnapshots); Assert.Equal(image.DeclaredBytes.Value, budget.ReservedBytes);
            string path = ArchiveImagePath.Resolve(root, image.ImageId, format);
            // An exclusive write/delete succeeds while the document is still viewed.
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            File.Delete(path);
            for (int turns = 0; turns < 4; turns++)
            {
                var page = await renderer.RenderAsync(image with { StoredQuarterTurns = turns }, 2, 110, 110, turns, default);
                Assert.Equal(image.SourceGeneration, page.SourceGeneration);
                var miniature = await renderer.RenderThumbnailAsync(image, 1, 110, 110, turns, default);
                Assert.Equal(PageRenderPurpose.Thumbnail, miniature.Purpose);
            }
            var same = await renderer.RenderAsync(image, 0, 100, 100, 0, default);
            if (format == "PDF") Assert.Equal(0, same.PdfDiagnostics!.DocumentOpens);
            Assert.Equal(frames[0].Pixels, same.Pixels);
            Assert.True(await renderer.IsSourceCurrentAsync(image, same, default));
            var region = await renderer.RenderRegionAsync(image, 1, 90, 90, 0, new(1, 1, 30, 30), default);
            Assert.NotEmpty(region.Pixels);
            Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(image.DeclaredBytes.Value, budget.SourceReadBytes);
            Assert.False(await renderer.IsSourceCurrentAsync(image with { SourceGeneration = Guid.NewGuid() }, same, default));
            await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(image with { DocumentId = 2 }, 0, 100, 100, 0, default));
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "0000")));
        }
        Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task ExplicitGenerationRetirementFreesOnlyItsOwnSourceAndRefreshLoadsReplacement()
    {
        using var firstLifetime = new CancellationTokenSource();
        var first = Write("PDF", 1, firstLifetime.Token); var second = Write("TIF", 2);
        var budget = new SourceSnapshotBudget(new());
        await using var renderer = Renderer(budget);
        var oldFrame = await renderer.RenderAsync(first, 0, 100, 100, 0, default);
        await renderer.RenderAsync(second, 0, 100, 100, 0, default);
        Assert.Equal(first.DeclaredBytes!.Value + second.DeclaredBytes!.Value, budget.ReservedBytes);
        firstLifetime.Cancel();
        Assert.Equal(second.DeclaredBytes.Value, budget.ReservedBytes);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => renderer.RenderAsync(first, 1, 100, 100, 0, default));
        var refreshed = first with { SourceGeneration = Guid.NewGuid(), SourceLifetime = default };
        var newFrame = await renderer.RenderAsync(refreshed, 0, 100, 100, 0, default);
        Assert.NotEqual(oldFrame.SourceGeneration, newFrame.SourceGeneration);
        Assert.False(await renderer.IsSourceCurrentAsync(refreshed, oldFrame, default));
        Assert.Equal(3, budget.SourceOpenCount);
    }

    [Fact]
    public async Task SnapshotIsReadOnlyAndKeepsBudgetUntilTheFinalActiveReaderReleases()
    {
        var image = Write("PDF"); var budget = new SourceSnapshotBudget(new());
        var source = await Load(image.SourceGeneration, [ArchiveImagePath.Resolve(root, 1, "PDF")], budget, default);
        using var process = Process.GetCurrentProcess();
        var lease = source.Borrow();
        using (var view = SourceSnapshotStream.Open(source.DuplicateInto(process)))
        {
            Assert.False(view.CanWrite); Assert.Throws<NotSupportedException>(() => view.WriteByte(0));
            source.Dispose(); Assert.Equal(image.DeclaredBytes!.Value, budget.ReservedBytes);
            Assert.Equal('%', view.ReadByte());
        }
        lease.Dispose(); Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task FailedOrCanceledAdmissionDoesNotPublishOrLeakMemoryAndBudgetHasNoDiskFallback()
    {
        var image = Write("PDF"); string path = ArchiveImagePath.Resolve(root, 1, "PDF");
        var tiny = new SourceSnapshotBudget(new(100, 100));
        await Assert.ThrowsAsync<PreviewException>(() => Load(Guid.NewGuid(), [path], tiny, default));
        Assert.Equal(0, tiny.SourceReadBytes); Assert.Equal(0, tiny.ReservedBytes);
        var budget = new SourceSnapshotBudget(new());
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Load(Guid.NewGuid(), [path], budget, canceled.Token));
        Assert.Equal(0, budget.ReservedBytes); Assert.Equal(0, budget.AdmittedSnapshots);
        Assert.Empty(tiny.ActiveReaderProcessIds); Assert.Empty(budget.ActiveReaderProcessIds);
        using (await OpenExclusiveAsync(path))
            await Assert.ThrowsAsync<PreviewException>(() => Load(Guid.NewGuid(), [path], budget, default));
        Assert.Equal(0, budget.ReservedBytes);
        Assert.Single(Directory.GetFiles(Path.Combine(root, "0000")));
    }
    private static async Task<FileStream> OpenExclusiveAsync(string path)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (true)
        {
            try { return File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None); }
            catch (IOException) when (!deadline.IsCancellationRequested) { await Task.Delay(20, deadline.Token); }
        }
    }

    [Fact]
    public async Task PdfColorProjectionDoesNotMutateTheReusableReadOnlyDocument()
    {
        var image = Write("PDF"); string path = ArchiveImagePath.Resolve(root, 1, "PDF");
        var budget = new SourceSnapshotBudget(new()); using var source = await Load(Guid.NewGuid(), [path], budget, default);
        using var process = Process.GetCurrentProcess(); using var decoder = new PageDecoder();
        var request = new PageRequest(path, 0, 100, 100);
        var first = decoder.Render(request with { Snapshot = source.DuplicateInto(process) });
        Assert.Equal(1, first.PdfDiagnostics!.DocumentOpens);
        var gray = decoder.Render(request with { Color = NativePixelColor.Grayscale, Snapshot = source.DuplicateInto(process) });
        Assert.Equal(1, gray.PdfDiagnostics!.DocumentOpens); Assert.NotEqual(first.Pixels, gray.Pixels);
        var unchanged = decoder.Render(request with { Snapshot = source.DuplicateInto(process) });
        Assert.Equal(0, unchanged.PdfDiagnostics!.DocumentOpens); Assert.Equal(first.Pixels, unchanged.Pixels);
    }

    [Fact]
    public async Task PartialReadCrashAndCloseDuringReadNeverPublishTheAnonymousSection()
    {
        var budget = new SourceSnapshotBudget(new()); string executable = Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe");
        foreach (int id in new[] { 9903, 9904, 9905 })
        {
            Write("PDF", id); string path = ArchiveImagePath.Resolve(root, id, "PDF");
            using var cancellation = new CancellationTokenSource();
            var load = SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget, executable, cancellation.Token, admissionTimeout: TimeSpan.FromSeconds(8));
            if (id == 9903) await Assert.ThrowsAsync<PreviewException>(() => load);
            else if (id == 9904) await Assert.ThrowsAsync<EndOfStreamException>(() => load);
            else
            {
                string marker = path + ".admission.started";
                using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (!File.Exists(marker) || new FileInfo(marker).Length == 0) await Task.Delay(20, wait.Token);
                Assert.Equal(new FileInfo(path).Length, budget.ReservedBytes); cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load.WaitAsync(TimeSpan.FromSeconds(8))); File.Delete(marker);
            }
            Assert.Equal(0, budget.AdmittedSnapshots); Assert.Equal(0, budget.ReservedBytes); Assert.Empty(budget.ActiveReaderProcessIds);
        }
    }

    [Fact]
    public async Task DamagedTagsOnALaterTiffPageDoNotPreventReadingTheHealthyFirstPage()
    {
        var image = Write("TIF"); string path = ArchiveImagePath.Resolve(root, 1, "TIF");
        byte[] bytes = await File.ReadAllBytesAsync(path);
        int first = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        int firstCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(first));
        int second = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(first + 2 + firstCount * 12)));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(second)); bool changed = false;
        for (int entry = 0; entry < count; entry++)
        {
            int at = second + 2 + entry * 12;
            if (BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at)) == 256)
            { BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), 65000); changed = true; break; }
        }
        Assert.True(changed); await File.WriteAllBytesAsync(path, bytes);
        using var decoder = new PageDecoder(); var expected = decoder.Render(new(path, 0, 110, 110));
        var budget = new SourceSnapshotBudget(new()); using var source = await Load(Guid.NewGuid(), [path], budget, default);
        using var process = Process.GetCurrentProcess();
        var actual = decoder.Render(new(path, 0, 110, 110, Snapshot: source.DuplicateInto(process)));
        Assert.Equal(expected.Pixels, actual.Pixels); Assert.Equal(3, actual.PageCount);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task SnapshotTiffDirectoryIndexPreservesBothByteOrders(bool bigEndian)
    {
        string path = ArchiveImagePath.Resolve(root, 1, "TIF");
        using (var file = BitMiracle.LibTiff.Classic.Tiff.Open(path, bigEndian ? "wb" : "wl")!)
        {
            for (int page = 0; page < 2; page++)
            {
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGEWIDTH, 16);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.IMAGELENGTH, 16);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.BITSPERSAMPLE, 8);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.SAMPLESPERPIXEL, 1);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.PHOTOMETRIC, BitMiracle.LibTiff.Classic.Photometric.MINISBLACK);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.PLANARCONFIG, BitMiracle.LibTiff.Classic.PlanarConfig.CONTIG);
                file.SetField(BitMiracle.LibTiff.Classic.TiffTag.ROWSPERSTRIP, 16);
                for (int row = 0; row < 16; row++) file.WriteScanline(Enumerable.Repeat((byte)(page * 50 + row * 5), 16).ToArray(), row);
                file.WriteDirectory();
            }
        }
        var budget = new SourceSnapshotBudget(new()); using var source = await Load(Guid.NewGuid(), [path], budget, default);
        using var process = Process.GetCurrentProcess(); using var decoder = new PageDecoder();
        for (int page = 0; page < 2; page++)
        {
            var request = new PageRequest(path, page, 110, 110);
            var expected = decoder.Render(request);
            var actual = decoder.Render(request with { Snapshot = source.DuplicateInto(process) });
            Assert.Equal(expected.Pixels, actual.Pixels); Assert.Equal(expected.PageCount, actual.PageCount);
        }
    }

    [Fact]
    public async Task CancelingOnePageWaitDoesNotCancelTheOtherWindowSourceAdmission()
    {
        var image = Write("PDF", 9907); var budget = new SourceSnapshotBudget(new());
        string path = ArchiveImagePath.Resolve(root, 9907, "PDF");
        await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            NullLogger<ProcessPageRenderer>.Instance, sourceBudget: budget,
            sourceAdmissionExecutable: Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe"));
        using var firstWait = new CancellationTokenSource();
        var first = renderer.RenderAsync(image, 0, 100, 100, 0, firstWait.Token);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (!File.Exists(path + ".admission.started")) await Task.Delay(20, timeout.Token);
        var second = renderer.RenderAsync(image, 1, 100, 100, 0, timeout.Token);
        firstWait.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(second.IsCompleted); Assert.Equal(image.DeclaredBytes!.Value, budget.ReservedBytes);
        Assert.Single(budget.ActiveReaderProcessIds);
        await File.WriteAllTextAsync(path + ".admission.release", "release", timeout.Token);
        var frame = await second; Assert.Equal(3, frame.PageCount); Assert.Equal(1, budget.SourceOpenCount);
        Assert.Equal(image.DeclaredBytes.Value, budget.SourceReadBytes); Assert.Equal(1, budget.AdmittedSnapshots);
        await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task OlderWorkerIsRefusedAndNeverReceivesThePhysicalArchivePath()
    {
        var image = Write("PDF", 9906); var budget = new SourceSnapshotBudget(new());
        string? previous = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT");
        Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", root);
        try
        {
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe"),
                NullLogger<ProcessPageRenderer>.Instance, sourceBudget: budget,
                sourceAdmissionExecutable: Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"));
            var error = await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(image, 0, 100, 100, 0, default));
            Assert.Contains("не поддерживает снимки", error.Message);
            string wirePath = await File.ReadAllTextAsync(Path.Combine(root, "snapshot-wire.txt"));
            Assert.StartsWith("docview-memory://", wirePath); Assert.DoesNotContain(root, wirePath);
            Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(image.DeclaredBytes!.Value, budget.SourceReadBytes);
            await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes);
        }
        finally { Environment.SetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT", previous); }
    }

    [Fact]
    public async Task UnconfirmedDecoderExitRetainsItsSourceBudgetUntilActualExit()
    {
        var image = Write("PDF"); var budget = new SourceSnapshotBudget(new());
        await using var renderer = Renderer(budget);
        await renderer.RenderAsync(image, 0, 100, 100, 0, default);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var owned = (Process)typeof(ProcessPageRenderer).GetField("process", flags)!.GetValue(renderer)!;
        using var source = await Load(Guid.NewGuid(), [ArchiveImagePath.Resolve(root, 1, "PDF")], budget, default);
        _ = source.DuplicateInto(owned); // Simulate a request-local section still held by an uncertain worker.
        var use = (IDisposable)typeof(ProcessPageRenderer).GetMethod("BorrowSnapshot", flags)!.Invoke(renderer, [source, CancellationToken.None])!;
        typeof(ProcessPageRenderer).GetField("terminationUnconfirmed", flags)!.SetValue(renderer, true);
        source.Dispose(); use.Dispose();
        Assert.Equal(2 * image.DeclaredBytes!.Value, budget.ReservedBytes);
        owned.Kill(entireProcessTree: true); await owned.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (budget.ReservedBytes != image.DeclaredBytes.Value) await Task.Delay(20, wait.Token);
        await renderer.DisposeAsync(); Assert.Equal(0, budget.ReservedBytes);
    }

    [Fact]
    public async Task DecoderRestartReusesTheParentSnapshotAfterTheOriginalFileDisappears()
    {
        var image = Write("PDF"); var budget = new SourceSnapshotBudget(new());
        await using var renderer = Renderer(budget);
        var first = await renderer.RenderAsync(image, 0, 100, 100, 0, default);
        var owned = (Process)typeof(ProcessPageRenderer).GetField("process", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(renderer)!;
        int pid = owned.Id; owned.Kill(entireProcessTree: true); await owned.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        File.Delete(ArchiveImagePath.Resolve(root, 1, "PDF"));
        var next = await renderer.RenderAsync(image, 0, 100, 100, 0, default);
        Assert.Equal(first.Pixels, next.Pixels); Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(image.DeclaredBytes!.Value, budget.SourceReadBytes);
        var restarted = (Process)typeof(ProcessPageRenderer).GetField("process", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(renderer)!;
        Assert.NotEqual(pid, restarted.Id);
    }

    [Fact]
    public async Task NativeBigTiffRefusalIsTheSameForFileAndMemoryInputsIncludingThumbnails()
    {
        if (TiffDiagnostics.Identity().Backend != "Native") return; // Native advertises classic TIFF only; Managed is a separate capability.
        string path = ArchiveImagePath.Resolve(root, 1, "TIF");
        await File.WriteAllBytesAsync(path, [73, 73, 43, 0, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        var budget = new SourceSnapshotBudget(new());
        using var source = await Load(Guid.NewGuid(), [path], budget, default);
        using var process = Process.GetCurrentProcess(); using var decoder = new PageDecoder();
        foreach (var purpose in new[] { PageRenderPurpose.Page, PageRenderPurpose.Thumbnail })
        {
            var request = new PageRequest(path, 0, 110, 110, Purpose: purpose);
            Assert.Throws<NotSupportedException>(() => decoder.Render(request));
            Assert.Throws<NotSupportedException>(() => decoder.Render(request with { Snapshot = source.DuplicateInto(process) }));
        }
    }

    [Fact]
    public async Task AdmissionTimeoutAndCancellationTerminateOnlyTheirOwnReaderBeforePublishing()
    {
        var image = Write("PDF"); string path = ArchiveImagePath.Resolve(root, 1, "PDF");
        string executable = Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe");
        var budget = new SourceSnapshotBudget(new());
        foreach (bool cancel in new[] { true, false })
        {
            using var cancellation = new CancellationTokenSource();
            var load = SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget, executable, cancellation.Token,
                admissionTimeout: TimeSpan.FromSeconds(cancel ? 8 : 2));
            string marker = path + ".admission.started";
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!File.Exists(marker) || new FileInfo(marker).Length == 0) await Task.Delay(20, wait.Token);
            int pid = int.Parse(await File.ReadAllTextAsync(marker, wait.Token));
            using var reader = Process.GetProcessById(pid);
            if (cancel)
            { cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load.WaitAsync(TimeSpan.FromSeconds(8))); }
            else await Assert.ThrowsAsync<PreviewException>(() => load.WaitAsync(TimeSpan.FromSeconds(8)));
            Assert.True(reader.HasExited); Assert.Equal(0, budget.ReservedBytes); Assert.Equal(0, budget.AdmittedSnapshots);
            Assert.Empty(budget.ActiveReaderProcessIds); File.Delete(marker);
        }
    }

    [Fact]
    public async Task TwoDocumentWindowsShareOneSourceAndLastImageConsumerReleasesItWithCacheOffAndOn()
    {
        var image = Write("PDF");
        foreach (bool enabled in new[] { false, true })
        {
            var budget = new SourceSnapshotBudget(new()); var reader = new Catalog(image, root);
            await using var registry = new DocumentSessionRegistry(reader, reader, () => Renderer(budget),
                NullLogger<DocumentContentCatalog>.Instance, fullPageCacheOptions: new(Enabled: enabled));
            var key = new DocumentSessionKey(DocumentViewerContentTests.Scope, 1);
            var first = await registry.AcquireAsync(key, default); var second = await registry.AcquireAsync(key, default);
            Assert.Same(first.Content, second.Content);
            var firstImage = first.Content.RetainDisplayImage(key.Context, reader.Image);
            var secondImage = second.Content.RetainDisplayImage(key.Context, reader.Image);
            await first.Content.PrepareThumbnailsAsync(key.Context, reader.Image, default);
            var frame = await first.Content.RenderAsync(key.Context, reader.Image, 0, 100, 100, 0, default);
            int reads = reader.Reads;
            firstImage.Dispose(); await first.DisposeAsync();
            for (int page = 0; page < 3; page++) await second.Content.RenderAsync(key.Context, reader.Image, page, 100, 100, 0, default);
            var returned = await second.Content.RenderAsync(key.Context, reader.Image, 0, 100, 100, 0, default);
            Assert.Equal(frame.Pixels, returned.Pixels); Assert.Equal(reads, reader.Reads);
            Assert.Equal(1, budget.SourceOpenCount); Assert.Equal(image.DeclaredBytes!.Value, budget.SourceReadBytes);
            secondImage.Dispose(); Assert.Equal(0, budget.ReservedBytes); await second.DisposeAsync();
        }
    }

    private sealed class Catalog(DocumentImage source, string root) : IDocumentContentReader, IArchiveLocationProvider, IDocumentImageRotationReader
    {
        internal readonly DocumentImageMetadata Image = DocumentViewerContentTests.Image(source.ImageId, source.DocumentId, source.DeclaredPages) with
            { Format = source.Format, Bytes = source.DeclaredBytes!.Value };
        internal int Reads;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentContentSnapshot?>(new(documentId, Image.ImageId, false, [Image])); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int page, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentImagePage?>(new(Image, 0)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "fixture", root, true)]); }
        public Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>()); }
    }

    [Fact]
    public void StandardProfileAdmitsKnownLargeCorpusLengthsWithoutOverrides()
    {
        var options = SourceSnapshotOptions.FromSettings(_ => null);
        Assert.Equal(2048L * 1024 * 1024, options.TotalBytes);
        Assert.Equal(1024L * 1024 * 1024, options.MaximumFileBytes);
        Assert.Equal("defaults", options.ConfigurationSource);
        var budget = new SourceSnapshotBudget(options);
        using var tiff = budget.Reserve(583949642, "large.tif");
        using var pdf = budget.Reserve(877338012, "large.pdf");
        Assert.Equal(1461287654, budget.ReservedBytes);
    }

    [Fact]
    public void ExplicitMiBOverridesUseOneValidatedConfiguration()
    {
        var values = new Dictionary<string, string?> { [SourceSnapshotOptions.TotalSetting] = "1536", [SourceSnapshotOptions.FileSetting] = "1024" };
        var options = SourceSnapshotOptions.FromSettings(name => values.GetValueOrDefault(name));
        Assert.Equal(1536L * 1024 * 1024, options.TotalBytes);
        Assert.Equal(1024L * 1024 * 1024, options.MaximumFileBytes);
        Assert.Contains(SourceSnapshotOptions.TotalSetting, options.ConfigurationSource);
        Assert.Contains(SourceSnapshotOptions.FileSetting, options.ConfigurationSource);
        values[SourceSnapshotOptions.FileSetting] = "1537";
        Assert.Throws<ArgumentOutOfRangeException>(() => SourceSnapshotOptions.FromSettings(name => values.GetValueOrDefault(name)));
    }

    [Theory]
    [InlineData("0")] [InlineData("-1")] [InlineData("1.5")] [InlineData("8193")] [InlineData("garbage")]
    public void InvalidOverridesNeverDisableLimits(string value)
    {
        Assert.Throws<ArgumentException>(() => SourceSnapshotOptions.FromSettings(name => name == SourceSnapshotOptions.TotalSetting ? value : null));
    }

    [Fact]
    public void QuotaFailureIdentifiesFileActualLengthLimitsAndRecovery()
    {
        var budget = new SourceSnapshotBudget(new(100, 80));
        using var first = budget.Reserve(60, "first.tif");
        var error = Assert.Throws<PreviewException>(() => budget.Reserve(50, "second.pdf"));
        Assert.Contains("second.pdf", error.Message);
        foreach (string value in new[] { "50", "80", "100", "60", "40", SourceSnapshotOptions.TotalSetting, SourceSnapshotOptions.FileSetting })
            Assert.Contains(value, error.Message);
        Assert.Equal(60, budget.ReservedBytes);
        Assert.Throws<PreviewException>(() => budget.Reserve(81, "oversize.pdf"));
    }

    [Theory]
    [InlineData(1)] [InlineData(10000000)]
    public async Task AdvisoryDbLengthUsesActualOpenedBytesForQuotaAndFullCopy(long declaredBytes)
    {
        var image = Write("PDF"); string path = ArchiveImagePath.Resolve(root, 1, "PDF");
        var budget = new SourceSnapshotBudget(new(image.DeclaredBytes!.Value, image.DeclaredBytes.Value));
        using var source = await SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget,
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), default, expectedBytes: declaredBytes);
        Assert.Equal(image.DeclaredBytes.Value, source.Bytes);
        Assert.Equal(source.Bytes, source.CopiedBytes);
        Assert.Equal(source.Bytes, budget.ReservedBytes);
        Assert.Equal(source.Bytes, budget.SourceReadBytes);
        Assert.Equal(1, source.SuccessfulSourceOpens);
        Assert.True(source.AdmissionMilliseconds > 0);
    }

    [Fact]
    public async Task AllocationCommitFailureReturnsActionableErrorAndReleasesReservationAndReader()
    {
        var image = Write("PDF"); string path = ArchiveImagePath.Resolve(root, 1, "PDF");
        var budget = new SourceSnapshotBudget(new());
        var error = await Assert.ThrowsAsync<PreviewException>(() => SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget,
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), default,
            allocate: _ => throw new IOException("Injected section commit failure")));
        Assert.Contains(path, error.Message);
        Assert.Contains(SourceSnapshotOptions.TotalSetting, error.Message);
        Assert.Equal(0, budget.ReservedBytes); Assert.Equal(0, budget.AdmittedSnapshots);
        Assert.Equal(0, budget.SourceReadBytes); Assert.Equal(1, budget.SourceOpenCount);
        Assert.Empty(budget.ActiveReaderProcessIds);
        using var exclusive = await OpenExclusiveAsync(path);
    }

    [Fact]
    public async Task DiagnosticsDistinguishRetirementFromFinalLeaseRelease()
    {
        var image = Write("PDF"); var budget = new SourceSnapshotBudget(new()); var log = new SnapshotLogger();
        var source = await SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [ArchiveImagePath.Resolve(root, 1, "PDF")], budget,
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), default, diagnostics: log);
        var first = source.Borrow(); var second = source.Borrow();
        source.Dispose(); source.Dispose();
        Assert.Equal(1, budget.RetiredSnapshots); Assert.Equal(0, budget.ReleasedSnapshots);
        Assert.Equal(2, source.ActiveLeases); Assert.Equal(source.Bytes, budget.ReservedBytes);
        Assert.Single(log.Lines); Assert.Contains("active leases 2", log.Lines[0]);
        first.Dispose(); Assert.Equal(source.Bytes, budget.ReservedBytes);
        second.Dispose(); second.Dispose();
        Assert.Equal(1, budget.ReleasedSnapshots); Assert.Equal(0, budget.ReservedBytes);
        Assert.Equal(2, log.Lines.Count); Assert.Contains("final release", log.Lines[1]); Assert.Contains("reserved 0", log.Lines[1]);
    }

    private sealed class SnapshotLogger : Microsoft.Extensions.Logging.ILogger
    {
        internal readonly List<string> Lines = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id,
            TState state, Exception? error, Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, error));
    }

    [Fact]
    public async Task GlobalReservationIncludesConcurrentAdmissionsAndReleaseIsIdempotent()
    {
        var budget = new SourceSnapshotBudget(new(100, 100));
        using var full = budget.Reserve(100);
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => Assert.Throws<PreviewException>(() => budget.Reserve(1)))));
        Assert.Equal(100, budget.ReservedBytes); full.Dispose(); full.Dispose();
        Assert.Equal(0, budget.ReservedBytes); Assert.Equal(100, budget.PeakBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SourceSnapshotBudget(new(100, 101)));
    }
}
