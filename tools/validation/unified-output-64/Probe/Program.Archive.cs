using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task RunArchiveModes(double scale)
    {
        var pixelProofs = new Dictionary<OutputTransport, string[]>();
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        {
            string directory = Path.Combine(root, "archive-" + mode); Directory.CreateDirectory(directory);
            var ports = new ArchivePorts(directory); ports.Initialize(); string originalHash = Hash(ports.Path);
            var properties = new DocumentPropertyService(ports, NullLogger<DocumentPropertyService>.Instance);
            var admission = new DocumentReleaseAdmission(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, ports, properties, admission, new Authors(), 7, "archive-fixture", NullLoggerFactory.Instance,
                new FileMailAuditIntentStore(directory, ports), ports);
            DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null;
            var transport = new CaptureTransport(directory);
            await workspace.AddArchiveAsync(ports.Origin, [11], 22, mode, default);
            if (mode == OutputTransport.Email)
            {
                delivery = new(new SimulatedDeliveryAttemptStore());
                mail = new(new(delivery, workspace, transport), 7, [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient", 31, 32)],
                    new(mode, "", [.. workspace.Items.Select(x => x.Initial)]))
                { Subject = "Synthetic signed archive", HtmlBody = "<p>Native output proof</p>" };
            }
            var ownedDelivery = delivery;
            var model = new ImageOutputViewModel(mode, workspace, NullLoggerFactory.Instance, mail, release: ownedDelivery is null ? null : () => ownedDelivery.DisposeAsync());
            var window = new ImageOutputWindow(model, NullLoggerFactory.Instance);
            if (scale != 1) ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(scale, scale);
            window.Show(); await Wait(() => model.Items.Single().Editor?.CanEdit == true); await Settle(window);
            var row = model.Items.Single(); var editor = row.Editor!; var tabs = Find<TabControl>(window, "Output.Tabs"); tabs.SelectedIndex = 0;
            await Wait(() => editor.Frame is not null); await Settle(window);
            Check(row.Source.Editor!.Archive!.Origin == ports.Origin && row.Source.Editor.Archive.Properties.AllowedFields == DocumentPropertyFields.None,
                mode + ":ArchiveOutputCopyRetainsOriginWithoutArchiveEditPermission");
            Check(editor.Pages[0].Transform.QuarterTurns == 1 && !editor.IsDirty, mode + ":RawStoredRotationAdmittedAsCleanPhysicalGraph");
            Check(editor.Frame!.IsAnnulled, mode + ":AnnulledPreviewFlagRetained");
            int reads = ports.Reads;
            editor.SetSelection([editor.Pages[1].Id]); await Settle(window); await Click(window, "Editor.RotateRight");
            await Wait(() => editor.CanEdit && editor.Pages[1].Transform.QuarterTurns == 1);
            editor.SetSelection([editor.Pages[2].Id]); await Settle(window); editor.SetSelection([editor.Pages[0].Id]); await Settle(window);
            Check(ports.Reads == reads, mode + ":PageSelectionAndRotationUseZeroDatabaseReads");
            Find<TextBox>(window, "Output.Name").Text = "signed-release";
            Find<ComboBox>(window, "Output.PageMode").SelectedValue = ImageOutputPageMode.Span;
            Find<TextBox>(window, "Output.Pages").Text = "1-2";
            var selected = Find<ListBox>(window, "Editor.Thumbnails"); Check(selected.SelectionMode == SelectionMode.Single, mode + ":LegacySinglePageSelection");
            Check(!Visuals(window).OfType<Button>().Any(x => System.Windows.Automation.AutomationProperties.GetAutomationId(x) is "Editor.FlipHorizontal" or "Editor.FlipVertical"),
                mode + ":ForbiddenFlipToolbarAbsent");
            Capture(window, $"{mode}-raw-signed-annulled-preview.png");
            tabs.SelectedIndex = 1;
            string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "synthetic archive output";
            await Click(window, mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save");
            await Wait(() => model.IsSealed && !model.IsBusy, 90000);
            Check(mode == OutputTransport.Email ? mail!.Receipt?.State == DeliveryState.Accepted : Directory.GetFiles(target).Length == 1,
                mode + ":RawSignedActualOutputSucceeded:" + model.Status);
            string output = mode == OutputTransport.Email ? transport.Files.Single() : Directory.GetFiles(target).Single();
            CheckTiff(output, [(96, 64), (96, 64)], mode + ":RawArchive");
            pixelProofs.Add(mode, PixelHashes(output));
            Check(mode == OutputTransport.Email ? ports.MailAudits == 1 && ports.DownloadAudits == 0 : ports.DownloadAudits == 1 && ports.MailAudits == 0,
                mode + ":IndependentAuditOnlyOnceBeforeNativeOutput");
            Check(originalHash == Hash(ports.Path), mode + ":SignedArchiveOriginalUnchanged");
            outputs.Add(new
            {
                Mode = mode + ":RawArchive",
                Output = output,
                Pixels = pixelProofs[mode],
                OriginalHash = originalHash,
                ports.RotationReads,
                ports.OverlayReads,
                ports.MailAudits,
                ports.DownloadAudits
            });
            await window.CloseOwnedAsync(); await provider.DisposeAsync();
        }
        Check(pixelProofs[OutputTransport.Download].SequenceEqual(pixelProofs[OutputTransport.Email]), "SignedArchive:EmailAndDiskHaveIdenticalPixelsWithRawRotationStampAndAnnulment");
        await CheckArchiveRefusalsAndCompatibleMetadata();
        await CheckReplaceBinding();
        await CheckPartialAdmission();
    }
    private static async Task CheckPartialAdmission()
    {
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        {
            string directory = Path.Combine(root, "partial-" + mode); Directory.CreateDirectory(directory);
            var ports = new ArchivePorts(directory); ports.Initialize(); ports.HasLayers = false;
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, ports, new(ports, NullLogger<DocumentPropertyService>.Instance),
                new(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance), new Authors(), 7, "partial-fixture", NullLoggerFactory.Instance,
                new FileMailAuditIntentStore(directory, ports), ports);
            await workspace.AddArchiveAsync(ports.Origin, [11, 12], null, mode, default);
            DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null; var transport = new CaptureTransport(directory);
            if (mode == OutputTransport.Email)
            {
                delivery = new(new SimulatedDeliveryAttemptStore());
                mail = new(new(delivery, workspace, transport), 7, [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient")],
                    new(mode, "", [.. workspace.Items.Where(x => x.Editor is not null).Select(x => x.Initial)]))
                { Subject = "Approved plus denied" };
            }
            var owned = delivery;
            var model = new ImageOutputViewModel(mode, workspace, NullLoggerFactory.Instance, mail, release: owned is null ? null : () => owned.DisposeAsync());
            var window = new ImageOutputWindow(model, NullLoggerFactory.Instance);
            if (layoutScale != 1) { ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(layoutScale, layoutScale); window.Height *= layoutScale; }
            window.Show();
            try
            {
                await Wait(() => model.Items.Count == 2 && model.Items.Single(x => x.Editor is not null).Editor!.CanEdit); await Settle(window);
                Check(model.Items.Single(x => x.Editor is null).Source.Refusal.Length > 0 && !model.Items.Single(x => x.Editor is null).Included,
                    mode + ":DeniedImageRemainsVisibleWithoutFakeGraph");
                var allowed = model.Items.Single(x => x.Editor is not null); var refused = model.Items.Single(x => x.Editor is null);
                foreach (double width in suiteName == "Chrome" ? new double[] { 650, 700, 780, 900, 1050 } : new double[] { 800 })
                {
                    window.Width = width * layoutScale;
                    Find<TabControl>(window, "Output.Tabs").SelectedIndex = 0; model.Selected = allowed; await Settle(window);
                    var outputBar = Find<WrapPanel>(window, "Editor.OutputToolbar"); var viewBar = Find<WrapPanel>(window, "Editor.ViewToolbar");
                    var originalChrome = (outputBar.ActualHeight, viewBar.ActualHeight);
                    foreach (var selection in new ImageOutputRow?[] { refused, null })
                    {
                        model.Selected = selection; await Settle(window);
                        var unavailableOutput = Find<WrapPanel>(window, "Editor.OutputToolbar"); var unavailableView = Find<WrapPanel>(window, "Editor.ViewToolbar");
                        Check(Math.Abs(unavailableOutput.ActualHeight - originalChrome.Item1) < .1 && Math.Abs(unavailableView.ActualHeight - originalChrome.Item2) < .1,
                            mode + $":UnavailableEditorRetainsBothToolbarRowHeights:{width}");
                        Check(!unavailableOutput.IsEnabled && !unavailableView.IsEnabled && !Find<TextBox>(window, "Output.Name").IsEnabled &&
                            !Visuals(window).Any(x => x.GetType().FullName == "DocView.Presentation.Wpf.DocumentEditorSurface"), mode + $":UnavailableEditorHasNoPreviousFrameOrEnabledEditingInputs:{width}");
                    }
                }
                model.Selected = allowed; await Wait(() => allowed.Editor!.CanEdit); await Settle(window);
                Find<TabControl>(window, "Output.Tabs").SelectedIndex = 1; await Settle(window);
                string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "partial admission proof";
                await Click(window, mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save"); await Wait(() => model.IsSealed && !model.IsBusy, 90000);
                Check(mode == OutputTransport.Email ? mail!.Receipt?.State == DeliveryState.Accepted && transport.Files.Count == 1 : Directory.GetFiles(target).Length == 1,
                    mode + ":ApprovedImageActualBytesReleasedDespiteVisibleDenial:" + model.Status);
                Check((mode == OutputTransport.Email ? ports.MailImageIds : ports.DownloadImageIds).SequenceEqual(new[] { 22 }),
                    mode + ":DeniedImageNeverEntersAuditOrTransport");
            }
            finally { await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
        }
    }
    private static async Task CheckReplaceBinding()
    {
        string directory = Path.Combine(root, "replace-binding"); Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target);
        var ports = new ArchivePorts(directory); ports.Initialize(); ports.HasLayers = false; ports.AddSecondImage(target);
        var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var workspace = new ImageOutputWorkspace(provider, ports, new(ports, NullLogger<DocumentPropertyService>.Instance),
            new(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance), new Authors(), 7, "replace-fixture", NullLoggerFactory.Instance, stampReader: ports);
        var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance);
        try
        {
            await workspace.AddArchiveAsync(ports.Origin, [11], 22, OutputTransport.Download, default); await model.InitializeAsync();
            await Wait(() => model.Items.Count == 2 && model.Items.All(x => x.Editor?.CanEdit == true));
            var a = model.Items.Single(x => x.Source.Initial.CapturedFacts.Source == new ArchiveOutputSource(11, 22));
            var b = model.Items.Single(x => !ReferenceEquals(x, a));
            a.Name = "replace-proof"; a.Included = true; b.Included = false;
            var selectionA = new OutputSelection(OutputTransport.Download, "synthetic replace proof", [.. model.Items.Select(x => x.Capture())]);
            await workspace.PrepareDestinationAsync(target, selectionA, DiskOutputCollisionIntent.Replace, default);
            a.Included = false; b.Included = true;
            var selectionB = new OutputSelection(OutputTransport.Download, "synthetic replace proof", [.. model.Items.Select(x => x.Capture())]);
            bool refused = false; try { await workspace.SealAsync(selectionB, default); } catch (DocumentContentException) { refused = true; }
            Check(refused && ports.DownloadAudits == 0, "Replace:PreparedSubsetCannotAuthorizeAnotherSourceAtDestination");
            bool rootRefused = false;
            try { await workspace.PrepareDestinationAsync(target, selectionB, DiskOutputCollisionIntent.Replace, default); } catch (DocumentContentException) { rootRefused = true; }
            Check(rootRefused && ports.DownloadAudits == 0, "Replace:ActualSelectedArchiveRootExcludedBeforeSeal");
            a.Included = true; b.Included = false;
            var selection = new OutputSelection(OutputTransport.Download, "synthetic replace proof", [.. model.Items.Select(x => x.Capture())]);
            string output = Path.Combine(target, "replace-proof.Tiff"); File.WriteAllBytes(output, [1, 2, 3]);
            await workspace.PrepareDestinationAsync(target, selection, DiskOutputCollisionIntent.Replace, default); await workspace.SealAsync(selection, default);
            var result = await workspace.SaveAsync(target, DiskOutputCollisionIntent.Replace, default);
            Check(result.PublishedFiles.Count() == 1 && new FileInfo(output).Length > 3 && ports.DownloadAudits == 1, "Replace:AdmittedOutputAtomicallyReplacesOnlyExplicitTarget");
        }
        finally { await model.DisposeAsync(); await provider.DisposeAsync(); }
    }
    private static string[] PixelHashes(string path)
    {
        using var stream = File.OpenRead(path); var decoder = new TiffBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return decoder.Frames.Select(frame =>
        {
            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0); int stride = converted.PixelWidth * 4;
            byte[] pixels = new byte[stride * converted.PixelHeight]; converted.CopyPixels(pixels, stride, 0); return Convert.ToHexString(SHA256.HashData(pixels));
        }).ToArray();
    }
    private static async Task CheckArchiveRefusalsAndCompatibleMetadata()
    {
        foreach (string scenario in new[] { "stale-counts", "changed-revision", "denied-rights", "overlay-retry" })
        {
            string directory = Path.Combine(root, scenario); Directory.CreateDirectory(directory);
            var ports = new ArchivePorts(directory); ports.Initialize(); ports.HasLayers = false;
            if (scenario == "stale-counts") ports.Image = ports.Image with { Pages = 1, Bytes = ports.Image.Bytes + 1 };
            if (scenario == "overlay-retry") ports.InvalidSecondStamp = true;
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, ports, new(ports, NullLogger<DocumentPropertyService>.Instance),
                new(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance), new Authors(), 7, "refusal-fixture", NullLoggerFactory.Instance, stampReader: ports);
            try
            {
                if (scenario == "overlay-retry")
                {
                    ports.HasLayers = true;
                    bool refused = false; try { await workspace.AddArchiveAsync(ports.Origin, [11], 22, OutputTransport.Download, default); } catch (DocumentContentException) { refused = true; }
                    Check(refused && (long)typeof(ImageOutputWorkspace).GetField("overlayBytes", Instance)!.GetValue(workspace)! == 0, "OverlayCapture:FailedAdmissionDoesNotReserveEncodedBudget");
                    ports.InvalidSecondStamp = false;
                    await workspace.AddArchiveAsync(ports.Origin, [11], 22, OutputTransport.Download, default);
                    Check(workspace.Items.Count == 1, "OverlayCapture:CorrectedAdmissionCanRetryWithoutBudgetLeak"); continue;
                }
                await workspace.AddArchiveAsync(ports.Origin, [11], 22, OutputTransport.Download, default);
                var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance);
                await model.InitializeAsync(); await Wait(() => model.Items[0].Editor?.CanEdit == true);
                var editor = model.Items[0].Editor!;
                if (scenario == "stale-counts") Check(editor.Pages.Count == 3 && model.Refusals.Count > 0, "StaleDbCounts:ActualSnapshotPagesAdmittedWithNotice");
                if (scenario == "changed-revision") ports.Image = ports.Image with { StorageModifiedBy = 99 };
                if (scenario == "denied-rights") ports.Mask = 1;
                string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "synthetic refusal";
                await model.ExecuteAsync(); Check(!model.IsSealed && ports.DownloadAudits == 0 && Directory.GetFiles(target).Length == 0,
                    scenario + ":FreshStrictPreflightRefusesBeforeAuditOrPublication");
                await model.DisposeAsync();
            }
            finally { await workspace.DisposeAsync(); await provider.DisposeAsync(); }
        }
    }
    private sealed class ArchivePorts(string directory) : IArchiveLocationProvider, IDocumentContentReader, IDocumentPropertyStore,
        IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector, IArchiveDownloadAuditWriter, IDocumentImageRotationReader,
        IDocumentImageStampReader, IMailBusinessAudit
    {
        internal readonly DocumentReadContext Origin = new DocumentNodeContext(11);
        internal DocumentImageMetadata Image = null!;
        internal int Reads, RotationReads, OverlayReads, DownloadAudits, MailAudits, Mask = 3;
        internal readonly List<int> MailImageIds = [], DownloadImageIds = [];
        internal bool HasLayers = true, InvalidSecondStamp, SameCaptionDocuments;
        internal string Path => ArchiveImagePath.Resolve(System.IO.Path.Combine(directory, "archive"), 22, "TIF");
        private readonly DateTime time = new(2026, 10, 22, 0, 0, 0, DateTimeKind.Utc);
        private byte[] artwork = [];
        private DocumentImageMetadata? secondImage;
        private string? secondRoot;
        internal void Initialize()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!); FixtureCorpus.WriteTiff(Path, 64, 96, 3);
            Image = new(22, 11, time, 7, time, 7, 0, time, 7, "TIF", 3, new FileInfo(Path).Length, null, "");
            var bitmap = BitmapSource.Create(10, 8, 300, 300, PixelFormats.Bgra32, null,
                Enumerable.Range(0, 80).SelectMany(_ => new byte[] { 0, 0, 0, 255 }).ToArray(), 40);
            var encoder = new BmpBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var bytes = new MemoryStream(); encoder.Save(bytes); artwork = bytes.ToArray();
        }
        internal void AddSecondImage(string root)
        {
            secondRoot = root; string path = ArchiveImagePath.Resolve(root, 23, "TIF"); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, 3); secondImage = Image with { ImageId = 23, Bytes = new FileInfo(path).Length };
        }
        internal void EnableDuplicateCaptions()
        {
            SameCaptionDocuments = true; HasLayers = false;
            AddSecondImage(System.IO.Path.Combine(directory, "archive"));
            File.Copy(Path, ArchiveImagePath.Resolve(System.IO.Path.Combine(directory, "archive"), 24, "TIF"));
            File.Copy(Path, ArchiveImagePath.Resolve(System.IO.Path.Combine(directory, "archive"), 25, "TIF"));
        }
        private ImmutableArray<DocumentPropertySignature> Signatures => !HasLayers ? [] :
            InvalidSecondStamp ? [Stamp(1), Stamp(2) with { Page = 999 }, new(3, 22, 7, 7, time, 2, null, null, null, null, null, null)] :
            [Stamp(1), new(3, 22, 7, 7, time, 2, null, null, null, null, null, null)];
        private DocumentPropertySignature Stamp(int id) => new(id, 22, 7, 7, time, 100, 1, 1, 12, 10, 100, 0);
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "owned-fixture", imageId == 23 ? secondRoot! : System.IO.Path.Combine(directory, "archive"), true)]); }
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        {
            Reads++; return Task.FromResult<DocumentContentSnapshot?>(documentId == 12 ? new(12, 24, false, SameCaptionDocuments ? [Image with { DocumentId = 12, ImageId = 24 }, Image with { DocumentId = 12, ImageId = 25 }] : [Image with { DocumentId = 12, ImageId = 24 }]) :
            new(11, 22, false, secondImage is null ? [Image] : [Image, secondImage]));
        }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token) => throw new InvalidOperationException("Output navigation cannot read SQL page facts");
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        {
            Reads++; return Task.FromResult<DocumentPropertySnapshot?>(new(documentId, 7, new(10, documentId == 12 && !SameCaptionDocuments ? "denied-fixture" : "signed-fixture", "1", null, false, ""), null, 7, 7,
                time, time, [], Signatures, false, true, 0, DocumentPropertyFields.None));
        }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) => throw new InvalidOperationException("No archive edit facts");
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("No archive writes");
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token)
        { Reads++; return Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(documentId == 12 && !SameCaptionDocuments ? 0 : Mask))); }
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token)
            => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(DocumentReleaseProjectedReason.FromProjection(rawReason, rawReason.Trim())));
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { DownloadAudits++; DownloadImageIds.Add(request.ImageId); return Task.FromResult(DocumentReleaseAuditResult.Admitted(77)); }
        public Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        { Reads++; RotationReads++; return Task.FromResult<IReadOnlyDictionary<int, int>>(image.ImageId == 22 ? new Dictionary<int, int> { [0] = 1 } : new Dictionary<int, int>()); }
        public Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope, CancellationToken token)
            => Task.FromResult<IReadOnlyList<DocumentStampOverlaySource>?>(Signatures.Where(x => x.Kind == 100).Select(x => new DocumentStampOverlaySource(new(x, artwork.Length), artwork)).ToArray());
        public async Task<DocumentImageDisplayOverlays?> ReadImageDisplayStateAsync(DocumentSignatureScope scope, CancellationToken token)
        { Reads++; OverlayReads++; return new((await ReadImageDisplayAsync(scope, token))!, HasLayers); }
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        {
            MailAudits++; MailImageIds.AddRange(request.Plan.Items.Select(x => ((ArchiveOutputSource)x.ReviewedFacts.Source).ImageId)); int id = 100;
            return ValueTask.FromResult<ImmutableArray<MailAuditRow>>([.. request.Plan.Items.SelectMany(x => request.Draft.Recipients.Select((_, index) =>
                new MailAuditRow(request.Draft.IntentId, x.ReviewedFacts.ItemId, request.Draft.ActorId, index, id++)))]);
        }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversationId, string itemId, CancellationToken token) => ValueTask.CompletedTask;
    }
}
