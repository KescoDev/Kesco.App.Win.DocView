using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.EditorPerf.Measurement;

/// <summary>Separated persistent viewer, one-shot draft render and synthetic output measurements.</summary>
internal static class NativeMeasurements
{
    internal static async Task RunAsync(string root, string worker)
    {
        using var journal = new Journal(root, "measure");
        var items = JsonSerializer.Deserialize<Corpus.Item[]>(await File.ReadAllTextAsync(Path.Combine(root, "corpus.json")))!;
        foreach (var item in items)
        {
            if (item.Width == 0) continue;
            string path = Path.Combine(root, "corpus", item.Name), archive = Path.Combine(root, "native-archive", item.Name.Replace('/', '_'));
            if (item.Format == "TIF")
                for (int repeat = 0; repeat < 20; repeat++)
                    await journal.MeasureAsync(item.Name, "local-directory-count-select-last", repeat, () =>
                    {
                        using var tiff = Tiff.Open(path, "r") ?? throw new IOException();
                        if (tiff.NumberOfDirectories() != item.Pages || !tiff.SetDirectory((short)(item.Pages - 1))) throw new InvalidDataException();
                        return Task.FromResult<PageFrame?>(null);
                    });
            string named = ArchiveImagePath.Resolve(archive, 500, item.Format); Directory.CreateDirectory(Path.GetDirectoryName(named)!);
            File.Copy(path, named);
            var log = new ProbeLogger<ProcessPageRenderer>(journal);
            await using (var viewer = new ProcessPageRenderer(worker, log))
            {
                var image = new DocumentImage(500, 1, item.Format, item.Pages, [archive], 0);
                int n = item.Width > 4096 ? 3 : 20;
                foreach (int edge in new[] { 320, 1600 })
                    for (int repeat = 0; repeat < n; repeat++)
                    {
                        int page = new[] { 0, item.Pages - 1, item.Pages / 2, 0 }[repeat % 4];
                        var frame = await journal.MeasureAsync(item.Name, $"viewer-{(edge == 320 ? "thumbnail" : "page")}-{(repeat == 0 && edge == 320 ? "process-cold" : "persistent")}", repeat,
                            async () => Validate(await viewer.RenderAsync(image, page, edge, edge, 0, default), item.Pages));
                        if (frame is null) break;
                    }
                if (item.Name == "scan-200.tif")
                {
                    using var cancel = new CancellationTokenSource(); log.Flushed = () => cancel.Cancel();
                    await journal.MeasureAsync(item.Name, "viewer-cancel-after-flush", 0,
                        async () => await viewer.RenderAsync(image, 199, 1600, 1600, 0, cancel.Token), true);
                    log.Flushed = null;
                    await journal.MeasureAsync(item.Name, "viewer-restart", 0,
                        async () => Validate(await viewer.RenderAsync(image, 199, 1600, 1600, 0, default), 200));
                }
                if (item.Format == "PDF")
                    foreach (var legacy in new[] { (Name: "legacy-pdf-thumbnail-18dpi", Width: 150, Height: 200), (Name: "legacy-pdf-page-200dpi", Width: 1666, Height: 2222) })
                        for (int repeat = 0; repeat < (item.Width > 4096 ? 3 : 20); repeat++)
                        {
                            var frame = await journal.MeasureAsync(item.Name, "viewer-" + legacy.Name, repeat,
                                async () => Validate(await viewer.RenderAsync(image, repeat % item.Pages, legacy.Width, legacy.Height, 0, default), item.Pages));
                            if (frame is null) break;
                        }
            }
            File.Delete(named);
            await using (var provider = Provider(root, worker, journal))
            {
                using var choice = provider.RegisterImport(path); IEditingArtifactLease? source = null;
                await journal.MeasureAsync(item.Name, "editor-copy-inspect-open", 0,
                    async () => { source = await provider.OpenImportAsync(choice.Selection, default); if (source.NativePages.Length != item.Pages || source.Sha256 != item.Sha256) throw new InvalidDataException(); return null; });
                if (source is not null)
                {
                    await using (source)
                    {
                        int n = item.Width > 4096 ? 3 : item.Name.StartsWith("small/") ? 3 : 20;
                        foreach (int edge in new[] { 320, 1600 })
                            for (int repeat = 0; repeat < n; repeat++)
                            {
                                int index = new[] { 0, item.Pages - 1, item.Pages / 2, 0 }[repeat % 4];
                                var frame = await journal.MeasureAsync(item.Name, $"editor-{(edge == 320 ? "thumbnail" : "page")}-one-shot", repeat,
                                    async () => Validate(await provider.RenderAsync(source, Page(source, index), null, new(), edge, edge, default), item.Pages));
                                if (frame is null) break;
                            }
                        if (item.Name is "small/color.tif" or "small/document.pdf") await NotesAndOutputAsync(provider, source, item.Name, journal);
                        if (item.Format == "PDF")
                            foreach (var legacy in new[] { (Name: "legacy-pdf-thumbnail-18dpi", Width: 150, Height: 200), (Name: "legacy-pdf-page-200dpi", Width: 1666, Height: 2222) })
                                for (int repeat = 0; repeat < (item.Width > 4096 ? 3 : 20); repeat++)
                                {
                                    var frame = await journal.MeasureAsync(item.Name, "editor-" + legacy.Name, repeat,
                                        async () => Validate(await provider.RenderAsync(source, Page(source, repeat % item.Pages), null, new(), legacy.Width, legacy.Height, default), item.Pages));
                                    if (frame is null) break;
                                }
                    }
                }
            }
            if (await Corpus.HashAsync(path) != item.Sha256) throw new InvalidDataException("Source changed.");
        }
        await using (var provider = Provider(root, worker, journal))
        {
            using var choice = provider.RegisterImport(Path.Combine(root, "corpus", "small", "malformed.tif"));
            await journal.MeasureAsync("small/malformed.tif", "malformed-inspect", 0,
                async () => { await using var source = await provider.OpenImportAsync(choice.Selection, default); return null; }, true);
        }
        journal.Evidence(new { Scenario = "native-final-cleanup", RemainingPrivateFiles = Directory.Exists(Path.Combine(root, "native-work")) ? Directory.GetFiles(Path.Combine(root, "native-work"), "*", SearchOption.AllDirectories).Length : 0 });
    }

    internal static ProcessEditingArtifactProvider Provider(string root, string worker, Journal journal) =>
        new(Path.Combine(root, "native-work"), worker, new NoLocations(), new ProbeLogger<ProcessEditingArtifactProvider>(journal), 1251);
    internal static EditingPage Page(IEditingArtifactLease source, int index = 0) => new(Guid.NewGuid(), source.Id, index, source.NativePages[index], new(0), source.NativePages[index].Bounds);
    private static PageFrame Validate(PageFrame frame, int pages)
    {
        if (frame.PageCount != pages || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4 || frame.Pixels.Length > 16000000) throw new InvalidDataException();
        return frame;
    }
    private static async Task NotesAndOutputAsync(ProcessEditingArtifactProvider provider, IEditingArtifactLease source, string name, Journal journal)
    {
        var page = Page(source); var state = new DocumentEditingState([page], source.PreferredOutput);
        state.LoadAnnotations(page.Id, await provider.ReadAnnotationsAsync(source, page, default));
        state.AddAnnotation(page.Id, new(Guid.NewGuid(), null, EditingAnnotationKind.Note, new(4, 8, 40, 32), "synthetic-author", "1",
            new(0xff000000, 0xffffff00, 1, new("Arial", 6)), "Synthetic note", true));
        var draft = state.Snapshot(); PageFrame? annotated = null;
        await journal.MeasureAsync(name, "annotation-render", 0, async () => annotated = await provider.RenderAsync(source, page, draft.Annotations![page.Id], new(), 600, 800, default));
        await journal.MeasureAsync(name, "private-native-output-reopen", 0, async () =>
        {
            await using var prepared = await provider.PrepareNativeOutputAsync(draft, [source], default);
            var notes = await provider.ReadAnnotationsAsync(prepared, Page(prepared), default);
            if (notes.Marks.Length != 1 || notes.Marks[0].Text != "Synthetic note") throw new InvalidDataException();
            return await provider.RenderAsync(prepared, Page(prepared), null, new(), 600, 800, default);
        });
        if (annotated is not null)
        {
            byte[] pixels = new byte[32 * 24 * 4]; for (int offset = 0; offset < pixels.Length; offset += 4) { pixels[offset + 2] = 220; pixels[offset + 3] = 255; }
            var bitmap = BitmapSource.Create(32, 24, 96, 96, PixelFormats.Bgra32, null, pixels, 32 * 4);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var bytes = new MemoryStream(); encoder.Save(bytes);
            async IAsyncEnumerable<EncodedStampLayer> Layers() { await Task.CompletedTask; yield return new(new(50, 70, 0, 0), false, bytes.ToArray()); }
            await journal.MeasureAsync(name, "stamp-compose-one-layer", 0,
                async () => await provider.ComposeStampsAsync(annotated, new(600, 800, 96, 96), new(1, 0, 0, 1, 0, 0), 1, Layers(), default));
        }
    }
    private sealed class NoLocations : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => throw new NotSupportedException(); }
}
