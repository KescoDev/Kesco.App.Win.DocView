using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed partial class EditingNativeWorkerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-edit-native-" + Guid.NewGuid().ToString("N"));
    private readonly Xunit.Abstractions.ITestOutputHelper testOutput;
    public EditingNativeWorkerTests(Xunit.Abstractions.ITestOutputHelper testOutput)
    { this.testOutput = testOutput; Directory.CreateDirectory(directory); }
    public void Dispose()
    {
        string target = Path.GetFullPath(directory), root = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(target).Length <= "docview-edit-native-".Length)
            throw new InvalidOperationException("Invalid test cleanup root.");
        Directory.Delete(target, recursive: true);
    }
    private ProcessEditingArtifactProvider Provider(string workspace = "work") => new(Path.Combine(directory, workspace),
        Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
    private static EditingPage Page(IEditingArtifactLease source, int index = 0) => new(Guid.NewGuid(), source.Id, index,
        source.NativePages[index], new(0), source.NativePages[index].Bounds);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportRenderAndCleanupPreserveOriginalSource(bool pdf)
    {
        string path = Path.Combine(directory, pdf ? "source.pdf" : "source.tif");
        if (pdf) FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 2);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        Assert.Equal(pdf ? 3 : 2, source.NativePages.Length); Assert.Equal(new FileInfo(path).Length, source.Bytes);
        var page = Page(source, 1); var frame = await provider.RenderAsync(source, page, null, new(), 96, 96, default);
        Assert.Equal(source.NativePages.Length, frame.PageCount); Assert.InRange(frame.Width, 1, 96); Assert.Equal(frame.Width * frame.Height * 4, frame.Pixels.Length);
        var rotated = await provider.RenderAsync(source, page with { Transform = new(1) }, null, new(), 96, 96, default);
        Assert.Equal(frame.Width, rotated.Height); Assert.Equal(frame.Height, rotated.Width);
        var notes = await provider.ReadAnnotationsAsync(source, page, default); Assert.Empty(notes.Marks);
        var groups = await provider.ReadAnnotationGroupsAsync(source, [page], ImmutableHashSet<Guid>.Empty, default); Assert.Empty(groups);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task NativeTiffPreparationReopensEditedGeometryAndRetainsSource()
    {
        string path = Path.Combine(directory, "source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page, Page(source, 1)], EditingOutputFormat.Tiff);
        state.Crop(page.Id, new(8, 12, 32, 48)); state.Rotate([page.Id], 1); state.Delete([state.Snapshot().Pages[1].Id]);
        await using var prepared = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        var geometry = Assert.Single(prepared.NativePages); Assert.Equal(48, geometry.Width); Assert.Equal(32, geometry.Height);
        Assert.Equal(300, geometry.DpiX); Assert.Equal(300, geometry.DpiY);
        var originalPreview = await provider.RenderAsync(source, state.Snapshot().Pages[0], null, new(), 48, 32, default);
        var reopened = await provider.RenderAsync(prepared, Page(prepared), null, new(), 48, 32, default);
        Assert.Equal(originalPreview.Pixels, reopened.Pixels); Assert.True(state.IsDirty);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task RegistrationIsOneShotAndAnUnconsumedRegistrationCanBeCancelled()
    {
        string path = Path.Combine(directory, "source.tif"); FixtureCorpus.WriteTiff(path, 32, 48, 1);
        await using var provider = Provider(); var cancelled = provider.RegisterImport(path); cancelled.Dispose();
        await Assert.ThrowsAnyAsync<Exception>(() => provider.OpenImportAsync(cancelled.Selection, default));
        using var choice = provider.RegisterImport(path); await using var lease = await provider.OpenImportAsync(choice.Selection, default);
        await Assert.ThrowsAnyAsync<Exception>(() => provider.OpenImportAsync(choice.Selection, default));
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthoredNoteSurvivesNativePreparationAndReinspectionForTiffAndPdf(bool pdf)
    {
        string path = Path.Combine(directory, pdf ? "notes.pdf" : "notes.tif");
        if (pdf) FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 1);
        byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var page = Page(source); var state = new DocumentEditingState([page], pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
        state.LoadAnnotations(page.Id, await provider.ReadAnnotationsAsync(source, page, default));
        var note = new EditingAnnotation(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(4, 8, 40, 32), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 6)), "Заметка\r\nЁж", true);
        state.AddAnnotation(page.Id, note);
        var draft = state.Snapshot();
        var preview = await provider.RenderAsync(source, page, draft.Annotations![page.Id], new(), 128, 128, default);
        Assert.NotEmpty(preview.Pixels);
        await using var prepared = await provider.PrepareNativeOutputAsync(draft, [source], default);
        var restoredPage = Page(prepared);
        var restored = await provider.ReadAnnotationsAsync(prepared, restoredPage, default);
        var mark = Assert.Single(restored.Marks); Assert.True(mark.CanEdit); Assert.Equal(EditingAnnotationKind.Note, mark.Kind);
        Assert.Equal(note.Text, mark.Text); Assert.Equal(note.Group, mark.Group); Assert.Equal(note.Bounds, mark.Bounds);
        Assert.Equal(note.Style!.Font!.PointSize, mark.Style!.Font!.PointSize); Assert.Equal(note.Style.SecondaryColor, mark.Style.SecondaryColor);
        var groups = await provider.ReadAnnotationGroupsAsync(prepared, [restoredPage], ImmutableHashSet<Guid>.Empty, default);
        Assert.Contains("synthetic-author", groups); Assert.True(state.IsDirty);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task ForeignLeaseCannotBeRenderedOrUsedAsOutputSource()
    {
        string path = Path.Combine(directory, "source.tif"); FixtureCorpus.WriteTiff(path, 32, 48, 1);
        await using var first = Provider("first"); await using var other = Provider("other"); using var choice = first.RegisterImport(path);
        await using var lease = await first.OpenImportAsync(choice.Selection, default); var page = Page(lease);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => other.RenderAsync(lease, page, null, new(), 32, 48, default));
        var graph = new DocumentEditingState([page], EditingOutputFormat.Tiff).Snapshot();
        await Assert.ThrowsAnyAsync<Exception>(() => other.PrepareNativeOutputAsync(graph, [lease], default));
    }

    [Fact]
    public async Task BadNativeFileDoesNotPoisonNextPreparationOrLeaveAnOutput()
    {
        string bad = Path.Combine(directory, "bad.tif"), good = Path.Combine(directory, "good.tif");
        await File.WriteAllBytesAsync(bad, [1, 2, 3, 4]); FixtureCorpus.WriteTiff(good, 32, 48, 1);
        await using var provider = Provider(); using var broken = provider.RegisterImport(bad);
        await Assert.ThrowsAnyAsync<Exception>(() => provider.OpenImportAsync(broken.Selection, default));
        using var valid = provider.RegisterImport(good); await using var lease = await provider.OpenImportAsync(valid.Selection, default);
        Assert.Single(lease.NativePages); Assert.Equal(32, lease.NativePages[0].Width);
    }

    [Fact]
    public async Task IndependentWicReaderConfirmsOutputPageOrderCropRotationPixelsAndDensity()
    {
        string path = Path.Combine(directory, "independent-source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        var input = await ReadWic(path);
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var first = Page(source); var second = Page(source, 1);
        var state = new DocumentEditingState([first, second], EditingOutputFormat.Tiff);
        state.Shift(second.Id, -1); state.Crop(second.Id, new(8, 12, 32, 48)); state.Rotate([second.Id], 1);
        await using var output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], default);
        // Resolve only our private fixture output by its verified receipt; production lease paths stay encapsulated.
        string prepared = PreparedPath(output);
        var actual = await ReadWic(prepared); Assert.Equal(2, actual.Length);
        Assert.Equal(48, actual[0].Width); Assert.Equal(32, actual[0].Height);
        Assert.Equal(300, actual[0].DpiX, 4); Assert.Equal(300, actual[0].DpiY, 4);
        byte[] original = Convert.FromBase64String(input[1].Pixels), rotated = Convert.FromBase64String(actual[0].Pixels);
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 48; x++)
            {
                // A clockwise quarter-turn maps the output's top-left to the cropped source's bottom-left.
                int sourceOffset = ((12 + 47 - x) * 64 + 8 + y) * 4, targetOffset = (y * 48 + x) * 4;
                Assert.Equal(original.AsSpan(sourceOffset, 4).ToArray(), rotated.AsSpan(targetOffset, 4).ToArray());
            }
        Assert.Equal(input[0], actual[1]);
    }

    private static async Task<WicFrame[]> ReadWic(string path)
    {
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", Path.Combine(AppContext.BaseDirectory, "Read-DocViewTiffFixture.ps1"), "-Path", path })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Assert.True(process.ExitCode == 0, await stderr);
            using var report = JsonDocument.Parse(await stdout);
            Assert.Equal("Windows WIC", report.RootElement.GetProperty("Reader").GetString());
            return report.RootElement.GetProperty("Frames").Deserialize<WicFrame[]>()!;
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
            await Task.WhenAll(stdout, stderr);
        }
    }
    private sealed record WicFrame(int Width, int Height, double DpiX, double DpiY, string Pixels);

    private string PreparedPath(IEditingArtifactLease output, IReadOnlySet<string>? existing = null) => Assert.Single(
        Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories),
        file => existing?.Contains(file) != true && new FileInfo(file).Length == output.Bytes &&
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).Equals(output.Sha256, StringComparison.OrdinalIgnoreCase));

    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new Xunit.Sdk.XunitException("Explicit test imports must not read archive locations");
    }
}
