using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Actual WPF correction/requisites + existing simulator coordinator/file/read adapters.
    // No SQL connection, native RPC, production archive or claim that the original PDF incident is fixed.
    private static async Task RunSave65Async()
    {
        await CheckSave65ArchiveCancelConfiguration();
        foreach (string kind in new[] { "PDF", "TIFF", "PNG" }) await RunSave65SourceAsync(kind);
        Check(DatabaseActivity.ActiveCount == 0, "Save65:NoProductionDatabaseActivity");
    }

    private static async Task CheckSave65ArchiveCancelConfiguration()
    {
        var type = Wpf.GetType("DocView.Presentation.Wpf.NativeSaveArchiveWindow", true)!;
        // Construction-only choices grant no archive authority and no native repository is composed.
        var choices = new NativeDocumentSaveArchive[] { new(1, 1, "fixture-only", "", "", false), new(2, 1, "fixture-only", "", "", false) };
        var window = (Window)Activator.CreateInstance(type, Instance, null, [choices], null)!;
        window.Show(); await Settle(window);
        Check(Find<Button>(window, "Save.Native.Archive.Cancel").IsCancel, "Save65:ArchiveChooserCancelConfiguredForEscape:NotPhysicalEscapeProof");
        await Click(window, "Save.Native.Archive.Cancel"); await Wait(() => !window.IsVisible);
        Check(type.GetProperty("Selected", Instance)!.GetValue(window) is null, "Save65:ArchiveChooserCancelDoesNotChooseAnArchive");
    }

    private static async Task RunSave65SourceAsync(string kind)
    {
        string directory = Path.Combine(root, "save65-" + kind); Directory.CreateDirectory(directory);
        string original = Path.Combine(directory, "исходный документ " + kind + (kind == "PDF" ? ".pdf" : kind == "PNG" ? ".png" : ".tif"));
        if (kind == "PDF") FixtureCorpus.WritePdf(original);
        else if (kind == "TIFF") FixtureCorpus.WriteTiff(original, 64, 96, 3);
        else
        {
            byte[] pixels = Enumerable.Range(0, 64 * 96).SelectMany(i => i % 64 < 32 ? new byte[] { 20, 40, 220, 255 } : new byte[] { 200, 160, 30, 255 }).ToArray();
            var bitmap = BitmapSource.Create(64, 96, 300, 300, PixelFormats.Bgra32, null, pixels, 64 * 4);
            // Supported native ordinary-image profile is opaque RGB8; Bgra32 authors RGBA even with alpha=255.
            var rgb = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(rgb));
            using (var file = File.Create(original)) encoder.Save(file);
            Check(File.ReadAllBytes(original)[25] == 2, "Save65:PNG:AuthoredSupportedRgb8ProfileWithoutAlphaChannel");
        }
        string originalHash = Hash(original), nonce = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
        var options = new StandDocumentSaveRuntimeOptions(worker, Path.Combine(temporary, "docview-editing-" + nonce),
            Path.Combine(temporary, "docview-save-archive-" + nonce), 1, 1,
            new(true, [new(1, false, false, [])], [1, 2], [1]), Path.Combine(temporary, "docview-save-simulator-" + nonce),
            Path.Combine(temporary, "docview-save-journal-" + nonce), Path.Combine(temporary, "docview-save-artifacts-" + nonce), 1251);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var token = limit.Token;
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        if (kind == "PDF")
        {
            var cancelled = await OpenSave65CorrectionAsync(runtime, original);
            await Wait(() => ((ImageOutputRow)cancelled.GetType().GetField("row", Instance)!.GetValue(cancelled)!).Editor?.CanEdit == true);
            await Click(cancelled, "Save.SourceReview.Cancel"); await CloseSave65WindowAsync(cancelled);
            Check(cancelled.GetType().GetProperty("Result", Instance)!.GetValue(cancelled) is null && Hash(original) == originalHash,
                "Save65:PDF:CorrectionCancelPreservesOriginalAndProducesNoImport");
        }
        Window? correction = null, saveWindow = null; LocalEditorDocumentSaveImport? accepted = null; DocumentSaveViewModel? model = null;
        try
        {
            correction = await OpenSave65CorrectionAsync(runtime, original);
            var row = (ImageOutputRow)correction.GetType().GetField("row", Instance)!.GetValue(correction)!;
            await Wait(() => row.Editor?.CanEdit == true); var editor = row.Editor!;
            int selectedIndex = kind == "PNG" ? 0 : 1;
            editor.SetSelection([editor.Pages[selectedIndex].Id]); await Settle(correction);
            await Click(correction, "Editor.RotateRight");
            await Wait(() => editor.CanEdit && editor.Pages[selectedIndex].Transform.QuarterTurns == 1);
            Check(editor.Pages.Where((_, i) => i != selectedIndex).All(x => x.Transform.QuarterTurns == 0), $"Save65:{kind}:OnlyChosenPageRotatedInActualCorrectionEditor");
            var mode = Find<ComboBox>(correction, "Save.SourceReview.PageMode"); var pages = Find<TextBox>(correction, "Save.SourceReview.Pages");
            if (kind == "PDF")
            {
                mode.SelectedValue = ImageOutputPageMode.List; pages.Text = "999"; await Settle(correction);
                await Click(correction, "Save.SourceReview.Accept"); await Task.Delay(150); await Settle(correction);
                Check(correction.IsVisible && correction.GetType().GetProperty("Result", Instance)!.GetValue(correction) is null,
                    "Save65:PDF:InvalidRangeRefusedBeforeImportOrSave");
                pages.Text = "2";
            }
            else mode.SelectedValue = ImageOutputPageMode.All;
            await Settle(correction); Capture(correction, $"save65-{kind}-correction.png");
            Check(row.PageMode == (kind == "PDF" ? ImageOutputPageMode.List : ImageOutputPageMode.All) &&
                (kind != "PDF" || row.Pages == "2"), $"Save65:{kind}:PageBindingsReachPrivateRowBeforeAcceptedCapture");
            await Click(correction, "Save.SourceReview.Accept");
            try { await Wait(() => !correction.IsVisible, 60000); }
            catch
            {
                var correctionType = correction.GetType();
                var diagnostic = new
                {
                    Case = "Save65:" + kind,
                    Phase = "AwaitAcceptedCorrectionClose",
                    TechnicalStatus = ((TextBlock)correctionType.GetField("status", Instance)!.GetValue(correction)!).Text,
                    CaptureTaskStatus = (correctionType.GetField("captureTask", Instance)!.GetValue(correction) as Task)?.Status.ToString(),
                    ShutdownTaskStatus = (correctionType.GetField("shutdown", Instance)!.GetValue(correction) as Task)?.Status.ToString(),
                    EditorCanEdit = row.Editor?.CanEdit,
                    ResultExists = correctionType.GetProperty("Result", Instance)!.GetValue(correction) is not null,
                    PageMode = row.PageMode.ToString(),
                    BoundPageInput = row.Pages,
                    IsVisible = correction.IsVisible,
                    IsEnabled = correction.IsEnabled,
                    ProductionSql = false,
                    NativeRpc = false
                };
                outputs.Add(diagnostic);
                File.WriteAllText(Path.Combine(root, $"save65-{kind}-accepted-close-diagnostic.json"), JsonSerializer.Serialize(diagnostic, new JsonSerializerOptions { WriteIndented = true }));
                Capture(correction, $"save65-{kind}-accepted-close-failure.png");
                throw;
            }
            accepted = (LocalEditorDocumentSaveImport)correction.GetType().GetProperty("Result", Instance)!.GetValue(correction)!;
            Check(accepted is not null && accepted.Pages == (kind == "PDF" ? 1 : kind == "TIFF" ? 3 : 1), $"Save65:{kind}:AcceptedInitializedSnapshotRetainsChosenPageCountAfterPrivateEditorClose");
            Check(accepted!.Registration.Selection == accepted.Source.Selection, $"Save65:{kind}:AcceptedSnapshotExposesExactOrdinaryImportRegistration");

            // This fixture composes file/requisites save only, without optional Work/message capabilities.
            var services = new DocumentSaveDialogServices(runtime.CreationTypes)
            { InitialSource = new(accepted.Registration, accepted.Format) };
            model = new(runtime.CreationReview, runtime.Saves, new Save65Interaction(), 1, 1, runtime.Context, DocumentSaveBackend.SimulatorArchive,
                new(new(1, "", "", new(2026, 1, 1), false, ""), false, true, [1, 2]), services, NullLogger<DocumentSaveViewModel>.Instance);
            var saveType = Wpf.GetType("DocView.Presentation.Wpf.DocumentSaveWindow", true)!;
            saveWindow = (Window)Activator.CreateInstance(saveType, Instance, null,
                [model, NullLoggerFactory.Instance, new LookupEntry[] { new(1, "Synthetic type") }, new LookupEntry[] { new(1, "Synthetic person A"), new(2, "Synthetic person B") }, new LookupEntry[] { new(1, "Synthetic storage") }, false, null], null)!;
            _ = (Task)saveType.GetMethod("ShowAsync", Instance)!.Invoke(saveWindow, null)!;
            await Wait(() => model.DefaultsLoaded && model.CanEditRequisites);
            Check(model.HasSource && model.Format == accepted.Format && !model.PickSourceCommand.CanExecute(null), $"Save65:{kind}:RequisitesUseAcceptedFormatAndSourceWithoutRepicking");
            await Click(saveWindow, "Save.New.Accept"); await Wait(() => model.RequisitesAccepted && !model.IsBusy);
            Capture(saveWindow, $"save65-{kind}-requisites.png");
            await Click(saveWindow, "Save.New.Accept"); await Wait(() => model.Result is not null && !model.IsBusy, 90000);
            Check(model.Result!.IsComplete && model.Result.Backend == DocumentSaveBackend.SimulatorArchive && !model.Result.CanCheckpointNativeSource,
                $"Save65:{kind}:ConfirmedSimulatorSaveOnly:" + model.Status);
            var result = model.Result; var identities = result.Identities!;
            await CloseSave65WindowAsync(saveWindow); saveWindow = null;

            var content = await runtime.Content.ReadAsync(runtime.Context, identities.DocumentId, token);
            var image = content!.Images.Single(x => x.ImageId == identities.ImageId);
            Check(content.DocumentId == identities.DocumentId && content.MainImageId == identities.ImageId && image.Pages == accepted.Pages,
                $"Save65:{kind}:OrdinaryContentReadReopensExactConfirmedIdentitiesAndPageCount");
            using var display = runtime.Content.RetainDisplayImage(runtime.Context, image);
            await runtime.Content.PrepareThumbnailsAsync(runtime.Context, image, token);
            var reopened = await runtime.Content.RenderAsync(runtime.Context, image, 0, 800, 800, 0, token);
            Check(reopened.Width > 0 && reopened.Height > 0 && reopened.PageCount == accepted.Pages,
                $"Save65:{kind}:OrdinaryReadPipelineRendersSavedContent");
            // Locate only this exact operation's canonical fixture, never a name/date match.
            string canonical = Path.Combine(options.StandRoot, "Saved", result.OperationId.ToString("N") + (accepted.Format == EditingOutputFormat.Pdf ? ".PDF" : ".TIF"));
            Check(File.Exists(canonical), $"Save65:{kind}:ExactOperationOwnedCanonicalFileExists");
            if (kind == "PDF")
            {
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(canonical);
                Check(pdf.NumberOfPages == 1 && Math.Abs(pdf.GetPage(1).Width - 800) < .1 && Math.Abs(pdf.GetPage(1).Height - 600) < .1,
                    "Save65:PDF:SelectedPageRotatedGeometryWrittenToActualCanonicalPdf");
                Check(pdf.GetPage(1).Text.Contains("page 2 of 3") && !pdf.GetPage(1).Text.Contains("page 1 of 3"),
                    "Save65:PDF:ExactSelectedVectorTextSurvivesCorrectionSaveAndReopen");
            }
            else CheckTiff(canonical, kind == "TIFF" ? [(64, 96), (96, 64), (64, 96)] : [(96, 64)], $"Save65:{kind}");
            using (var registration = runtime.Artifacts.RegisterImport(original))
            {
                await using var source = await runtime.Artifacts.OpenImportAsync(registration.Selection, token);
                int expectedIndex = kind == "PDF" ? 1 : 0; int turns = kind == "PNG" ? 1 : kind == "PDF" ? 1 : 0;
                var geometry = source.NativePages[expectedIndex];
                var page = new EditingPage(Guid.NewGuid(), source.Id, expectedIndex, geometry, new(turns), geometry.Bounds);
                var expected = await runtime.Artifacts.RenderAsync(source, page, null, new(), 800, 800, token);
                if (kind == "PDF") expected = await Save65PdfRenderDiagnosticsAsync(runtime, original, canonical, expected, reopened, token);
                Check(expected.Width == reopened.Width && expected.Height == reopened.Height, $"Save65:{kind}:ReopenedGeometryMatchesIndependentOriginalPageTransform");
                if (kind == "PDF")
                {
                    // Compare native PDF rotation with native saved-page rendering. Rotating an already
                    // rasterized upright bitmap is a separate hinting path retained in diagnostic lanes B/C.
                    Check(expected.Pixels.SequenceEqual(reopened.Pixels), "Save65:PDF:ReopenedPixelsExactlyMatchIndependentNativeRotatedOriginalPage");
                }
                else
                {
                    long error = 0; int different = 0;
                    for (int i = 0; i < expected.Pixels.Length; i++) { int delta = Math.Abs(expected.Pixels[i] - reopened.Pixels[i]); error += delta; if (delta > 24) different++; }
                    Check(error < expected.Pixels.Length * 2L && different < expected.Pixels.Length / 100,
                        $"Save65:{kind}:ReopenedPixelsMatchIndependentSourcePageAndRotation");
                }
                if (kind == "TIFF")
                {
                    // Verify physical pixels at native size; magnified previews interpolate before/after rotation differently.
                    geometry = source.NativePages[1];
                    int nativeBound = checked((int)Math.Max(geometry.Width, geometry.Height));
                    var second = await runtime.Content.RenderAsync(runtime.Context, image, 1, nativeBound, nativeBound, 0, token);
                    page = new(Guid.NewGuid(), source.Id, 1, geometry, new(1), geometry.Bounds);
                    expected = await runtime.Artifacts.RenderAsync(source, page, null, new(), nativeBound, nativeBound, token);
                    foreach (var (label, frame) in new[] { ("expected", expected), ("actual", second) })
                    {
                        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
                        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = File.Create(Path.Combine(root, "save65-TIFF-page2-" + label + ".png")); encoder.Save(file);
                    }
                    outputs.Add(new { Case = "Save65:TIFF:Page2Comparison", ExpectedWidth = expected.Width, ExpectedHeight = expected.Height,
                        ActualWidth = second.Width, ActualHeight = second.Height, ExpectedSha256 = Convert.ToHexString(SHA256.HashData(expected.Pixels)),
                        ActualSha256 = Convert.ToHexString(SHA256.HashData(second.Pixels)) });
                    Check(expected.Width == second.Width && expected.Height == second.Height && expected.Pixels.SequenceEqual(second.Pixels),
                        "Save65:TIFF:AllPagesRetainOrderAndOnlyPageTwoHasPhysicalPixelRotation");
                    foreach (int unchangedIndex in new[] { 0, 2 })
                    {
                        geometry = source.NativePages[unchangedIndex];
                        page = new(Guid.NewGuid(), source.Id, unchangedIndex, geometry, new(0), geometry.Bounds);
                        var unchanged = await runtime.Artifacts.RenderAsync(source, page, null, new(), nativeBound, nativeBound, token);
                        var savedUnchanged = await runtime.Content.RenderAsync(runtime.Context, image, unchangedIndex, nativeBound, nativeBound, 0, token);
                        Check(unchanged.Width == savedUnchanged.Width && unchanged.Height == savedUnchanged.Height && unchanged.Pixels.SequenceEqual(savedUnchanged.Pixels),
                            $"Save65:TIFF:Page{unchangedIndex + 1}ContentAndOrderUnchangedAtNativeSize");
                    }
                }
            }
            Check(Hash(original) == originalHash, $"Save65:{kind}:OriginalFileUnchangedAfterCorrectionSaveAndReopen");
            outputs.Add(new { Case = "Save65:" + kind, Backend = "SimulatorArchive", ProductionSql = false, NativeRpc = false,
                result.OperationId, identities.DocumentId, identities.ImageId, Canonical = canonical, Sha256 = Hash(canonical), image.Pages, image.Format,
                ReopenedPixelSha256 = Convert.ToHexString(SHA256.HashData(reopened.Pixels)), options.StandRoot, options.CatalogRoot, options.JournalRoot });
        }
        finally
        {
            if (saveWindow is not null) await CloseSave65WindowAsync(saveWindow);
            if (model is not null) await model.DisposeAsync();
            if (correction?.IsVisible == true) await CloseSave65WindowAsync(correction);
            if (accepted is not null) await accepted.DisposeAsync();
        }
    }

    private static async Task<PageFrame> Save65PdfRenderDiagnosticsAsync(StandDocumentSaveRuntime runtime, string original, string canonical,
        PageFrame originalProvider, PageFrame ordinaryReopened, CancellationToken token)
    {
        // Direct PageDecoder requests still run inside the normal isolated worker; no PDFium is loaded by WPF.
        var transportType = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(transportType, Instance, null, [worker, NullLogger.Instance], null)!;
        var render = transportType.GetMethod("RenderAsync", Instance)!;
        async Task<PageFrame> Direct(DocView.Imaging.Contracts.PageRequest request) => await (Task<PageFrame>)render.Invoke(transport, [request, token])!;
        var lanes = new Dictionary<string, PageFrame>
        {
            ["B-original-provider-full-roi-q1"] = originalProvider,
            ["G-ordinary-content-reopen-q0"] = ordinaryReopened
        };
        try
        {
            lanes["A-original-decoder-no-roi-q1"] = await Direct(new(original, 1, 800, 800, 1, ExpectedPages: 3));
            lanes["C-original-decoder-full-roi-q1"] = await Direct(new(original, 1, 800, 800, 1, ExpectedPages: 3, Region: new(0, 0, 600, 800)));
            lanes["D-canonical-decoder-no-roi-q0"] = await Direct(new(canonical, 0, 800, 800, ExpectedPages: 1));
            lanes["E-canonical-decoder-full-roi-q0"] = await Direct(new(canonical, 0, 800, 800, ExpectedPages: 1, Region: new(0, 0, 800, 600)));
            using var registration = runtime.Artifacts.RegisterImport(canonical);
            await using var source = await runtime.Artifacts.OpenImportAsync(registration.Selection, token);
            var geometry = source.NativePages[0];
            var page = new EditingPage(Guid.NewGuid(), source.Id, 0, geometry, new(0), geometry.Bounds);
            lanes["F-canonical-provider-full-roi-q0"] = await runtime.Artifacts.RenderAsync(source, page, null, new(), 800, 800, token);
        }
        finally
        {
            await (ValueTask)transportType.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!;
        }
        var ordered = lanes.OrderBy(pair => pair.Key).ToArray();
        Check(new[] { "D-canonical-decoder-no-roi-q0", "E-canonical-decoder-full-roi-q0", "F-canonical-provider-full-roi-q0", "G-ordinary-content-reopen-q0" }
            .All(name => lanes[name].Pixels.SequenceEqual(lanes["A-original-decoder-no-roi-q1"].Pixels)),
            "Save65:PDF:IndependentNativeRotationMatchesAllCanonicalAndReadLanesExactly");
        Check(lanes["B-original-provider-full-roi-q1"].Pixels.SequenceEqual(lanes["C-original-decoder-full-roi-q1"].Pixels),
            "Save65:PDF:FullRegionProviderMatchesDirectDecoderBeforeBitmapRotation");
        foreach (var (name, frame) in ordered)
        {
            var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(root, "save65-PDF-lane-" + name + ".png")); encoder.Save(file);
        }
        var pairs = new List<object>();
        for (int a = 0; a < ordered.Length; a++)
        for (int b = a + 1; b < ordered.Length; b++)
        {
            var first = ordered[a].Value; var second = ordered[b].Value;
            long absoluteError = 0; int unequalBytes = 0, bytesOver24 = 0, maxDelta = 0;
            int comparedBytes = Math.Min(first.Pixels.Length, second.Pixels.Length);
            for (int i = 0; i < comparedBytes; i++)
            {
                int delta = Math.Abs(first.Pixels[i] - second.Pixels[i]); absoluteError += delta;
                if (delta != 0) unequalBytes++; if (delta > 24) bytesOver24++; maxDelta = Math.Max(maxDelta, delta);
            }
            pairs.Add(new
            {
                First = ordered[a].Key,
                Second = ordered[b].Key,
                SameGeometry = first.Width == second.Width && first.Height == second.Height,
                SameByteLength = first.Pixels.Length == second.Pixels.Length,
                ComparedBytes = comparedBytes,
                AbsoluteErrorSum = absoluteError,
                MeanAbsoluteByteError = comparedBytes == 0 ? 0d : absoluteError / (double)comparedBytes,
                UnequalBytes = unequalBytes,
                BytesOverExistingDelta24 = bytesOver24,
                FractionOverExistingDelta24 = comparedBytes == 0 ? 0d : bytesOver24 / (double)comparedBytes,
                MaximumByteDelta = maxDelta,
                FirstPixelSha256 = Convert.ToHexString(SHA256.HashData(first.Pixels)),
                SecondPixelSha256 = Convert.ToHexString(SHA256.HashData(second.Pixels))
            });
        }
        var facts = new
        {
            Case = "Save65:PDF:DiagnosticRenderLanes",
            Purpose = "Classify rendering before/after rotation independently of PDF save/reopen fidelity",
            Classification = "RenderBeforeAfterRotation",
            AcceptanceOracle = "A-original-decoder-no-roi-q1",
            NativeRotationLanes = new[] { "A", "D", "E", "F", "G" },
            RenderUprightThenRotateBitmapLanes = new[] { "B", "C" },
            SaveBackend = "SimulatorArchive",
            ProductionSql = false,
            NativeRpc = false,
            Lanes = ordered.Select(pair => new
            {
                Name = pair.Key, pair.Value.Width, pair.Value.Height, pair.Value.PageCount,
                Bytes = pair.Value.Pixels.Length,
                PixelSha256 = Convert.ToHexString(SHA256.HashData(pair.Value.Pixels)),
                pair.Value.SourceGeometry
            }).ToArray(),
            Pairwise = pairs
        };
        outputs.Add(facts);
        File.WriteAllText(Path.Combine(root, "save65-PDF-render-lanes.json"), JsonSerializer.Serialize(facts, new JsonSerializerOptions { WriteIndented = true }));
        return lanes["A-original-decoder-no-roi-q1"];
    }

    private static async Task<Window> OpenSave65CorrectionAsync(StandDocumentSaveRuntime runtime, string path)
    {
        var workspace = new ImageOutputWorkspace(runtime.Artifacts, null!, null!, null!, new Authors(), 1, "save65-fixture", NullLoggerFactory.Instance);
        using (var choice = runtime.Artifacts.RegisterImport(path)) await workspace.AddLocalAsync(choice.Selection, Path.GetFileName(path), OutputLocalProvenance.ImageFolder, default);
        var type = Wpf.GetType("DocView.Presentation.Wpf.DocumentSaveSourceReviewWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, Instance, null, [workspace, runtime.Artifacts, NullLoggerFactory.Instance], null)!;
        window.Show(); await Settle(window); return window;
    }
    private static async Task CloseSave65WindowAsync(Window window)
        => await (Task)window.GetType().GetMethod("CloseOwnedAsync", Instance)!.Invoke(window, null)!;
    private sealed class Save65Interaction : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Accepted correction cannot be repicked.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
    }
}
