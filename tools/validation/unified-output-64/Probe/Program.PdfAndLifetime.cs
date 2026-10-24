using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
    private static async Task RunPdfModes(double scale)
    {
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        {
            string directory = Path.Combine(root, "pdf-" + mode); Directory.CreateDirectory(directory);
            string original = Path.Combine(directory, "source.pdf"); FixtureCorpus.WritePdf(original); string hash = Hash(original);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "pdf-fixture", NullLoggerFactory.Instance);
            using (var choice = provider.RegisterImport(original)) await workspace.AddLocalAsync(choice.Selection, "source.pdf", OutputLocalProvenance.ImageFolder, default);
            var transport = new CaptureTransport(directory); DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null;
            if (mode == OutputTransport.Email)
            {
                delivery = new(new SimulatedDeliveryAttemptStore());
                mail = new(new(delivery, workspace, transport), 7, [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient")],
                    new(mode, "", [.. workspace.Items.Select(x => x.Initial)]))
                { Subject = "Prepared PDF vector source" };
            }
            var owned = delivery;
            var model = new ImageOutputViewModel(mode, workspace, NullLoggerFactory.Instance, mail, release: owned is null ? null : () => owned.DisposeAsync());
            var window = new ImageOutputWindow(model, NullLoggerFactory.Instance);
            if (scale != 1) ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(scale, scale);
            window.Show();
            try
            {
                await Wait(() => model.Items.Single().Editor?.CanEdit == true); var editor = model.Items.Single().Editor!;
                Find<TabControl>(window, "Output.Tabs").SelectedIndex = 0; await Settle(window);
                editor.SetSelection([editor.Pages[1].Id]); await Settle(window); await Click(window, "Editor.RotateRight");
                await Wait(() => editor.CanEdit && editor.Pages[1].Transform.QuarterTurns == 1);
                Find<TextBox>(window, "Output.Name").Text = "edited-pdf";
                Find<ComboBox>(window, "Output.PageMode").SelectedValue = ImageOutputPageMode.List; Find<TextBox>(window, "Output.Pages").Text = "2,3";
                string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "pdf vector proof";
                Find<TabControl>(window, "Output.Tabs").SelectedIndex = 1; await Settle(window);
                await Click(window, mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save"); await Wait(() => model.IsSealed && !model.IsBusy, 90000);
                Check(mode == OutputTransport.Email ? mail!.Receipt?.State == DeliveryState.Accepted : Directory.GetFiles(target).Length == 1,
                    mode + ":ActualPdfReleaseSucceeded:" + model.Status);
                string output = mode == OutputTransport.Email ? transport.Files.Single() : Directory.GetFiles(target).Single();
                using var result = UglyToad.PdfPig.PdfDocument.Open(output);
                Check(result.NumberOfPages == 2, mode + ":PdfSelectedPagesWritten");
                Check(Math.Abs(result.GetPage(1).Width - 800) < .1 && Math.Abs(result.GetPage(1).Height - 600) < .1 &&
                    Math.Abs(result.GetPage(2).Width - 600) < .1 && Math.Abs(result.GetPage(2).Height - 800) < .1, mode + ":PdfOnlySelectedPageHasRotatedGeometry");
                Check(result.GetPage(1).Text.Contains("page 2 of 3") && result.GetPage(2).Text.Contains("page 3 of 3"), mode + ":NativePdfVectorTextAndPageIdentityRetained");
                Check(hash == Hash(original), mode + ":PdfOriginalUnchanged");
                outputs.Add(new { Mode = mode + ":Pdf", Path = output, Sha256 = Hash(output), Pages = result.NumberOfPages });
            }
            finally { await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
        }
    }
    private static async Task CheckCallerCopyAndCancellation()
    {
        foreach (bool invalidate in new[] { false, true })
        {
            string directory = Path.Combine(root, invalidate ? "caller-invalidation" : "caller-cancel"); Directory.CreateDirectory(directory);
            string original = Path.Combine(directory, "source.tif"); FixtureCorpus.WriteTiff(original, 64, 96, 3); string hash = Hash(original);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            IEditingArtifactLease lease;
            using (var registration = provider.RegisterImport(original)) lease = await provider.OpenImportAsync(registration.Selection, default);
            var owner = await LocalDocumentEditingOwner.OpenAsync(Guid.NewGuid(), lease, _ => Task.FromResult(DocumentEditingAvailability.Available),
                provider, provider, provider, new Authors(), NullLogger<DocumentEditingSession>.Instance, default);
            var caller = new DocumentEditorViewModel(new LocalEditorViewLifetime(owner, new Discard()), NullLogger<DocumentEditorViewModel>.Instance);
            var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "caller-fixture", NullLoggerFactory.Instance);
            ImageOutputWindow? window = null;
            try
            {
                await Wait(() => caller.CanEdit); caller.SetSelection([caller.Pages[1].Id]); await caller.RotateClockwiseCommand.ExecuteAsync(); await Wait(() => caller.CanEdit);
                long callerRevision = caller.State!.Graph.Revision;
                var capture = await caller.CaptureOutputCopyAsync(true, default);
                await workspace.AddLocalCaptureAsync(capture, "caller-copy", OutputLocalProvenance.ImageFolder, default);
                var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance); window = new(model, NullLoggerFactory.Instance); window.Show();
                await Wait(() => model.Items.Single().Editor?.CanEdit == true);
                var copy = model.Items.Single().Editor!;
                Check(copy.Pages.Count == 1 && copy.Pages[0].Geometry.Width == 96 && copy.Pages[0].Geometry.Height == 64 && copy.Pages[0].Transform.QuarterTurns == 0,
                    "CallerCopy:ExactUnsavedSelectionBakedOnceWithoutDoubleRotation");
                if (invalidate)
                {
                    await caller.RotateClockwiseCommand.ExecuteAsync(); await Wait(() => caller.CanEdit);
                    string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "invalidation proof";
                    await model.ExecuteAsync(); Check(!model.IsSealed && Directory.GetFiles(target).Length == 0, "CallerCopy:LaterCallerRevisionCannotRetargetOrReleaseOldCapture");
                }
                else
                {
                    Find<TabControl>(window, "Output.Tabs").SelectedIndex = 0; await Settle(window); await Click(window, "Editor.RotateRight");
                    await Wait(() => copy.CanEdit && copy.Pages[0].Transform.QuarterTurns == 1);
                    await window.CloseOwnedAsync(); window = null;
                    Check(caller.State!.Graph.Revision == callerRevision && caller.Pages[1].Transform.QuarterTurns == 1 && caller.IsDirty,
                        "CallerCopy:CancelDiscardsOnlyPrivateOutputEditsAndRetainsCallerDraft");
                }
                Check(hash == Hash(original), "CallerCopy:OriginalFileNeverModified");
            }
            finally { if (window is not null) await window.CloseOwnedAsync(); else await workspace.DisposeAsync(); await caller.DisposeAsync(); await provider.DisposeAsync(); }
        }
    }
    private static async Task CheckLargeSourceLifetime()
    {
        string original = Environment.GetEnvironmentVariable("DOCVIEW_A64_LARGE_SOURCE") ?? @"C:\docView_migration\corpus\vector-1000.pdf";
        Check(File.Exists(original), "LargeSource:ExistingReadOnlyBoundedCorpusPresent");
        string originalHash = Hash(original);
        string directory = Path.Combine(root, "large"); Directory.CreateDirectory(directory);
        var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "large-fixture", NullLoggerFactory.Instance);
        var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance, initialize: async token =>
        { using var registration = provider.RegisterImport(original); await workspace.AddLocalAsync(registration.Selection, "many-page-source", OutputLocalProvenance.ImageFolder, token); });
        var window = new ImageOutputWindow(model, NullLoggerFactory.Instance); var watch = Stopwatch.StartNew(); window.Show();
        try
        {
            await Wait(() => model.Items.Count == 1 && model.Items[0].Editor?.CanEdit == true, 90000);
            var editor = model.Items[0].Editor!; Check(editor.Pages.Count == 1000, "LargeSource:ThousandPageMetadataAdmittedWithoutOutputBatch");
            Find<TabControl>(window, "Output.Tabs").SelectedIndex = 0; await Settle(window);
            editor.SetSelection([editor.Pages[999].Id]); await Wait(() => editor.CurrentRenderedPage?.Page == editor.Pages[999].Id, 30000);
            Check(DatabaseActivity.ActiveCount == 0, "LargeSource:NavigationWithoutSql");
            long elapsed = watch.ElapsedMilliseconds; watch.Restart(); await window.CloseOwnedAsync();
            Check(!window.IsVisible && watch.Elapsed < TimeSpan.FromSeconds(30), "LargeSource:CloseCancelsAndDrainsVisiblePageWorkWithinDeadline");
            outputs.Add(new { Case = "LargeSource", ActualPages = 1000, AdmissionAndLastPageMs = elapsed, CloseMs = watch.ElapsedMilliseconds, Bytes = new FileInfo(original).Length });
        }
        finally { if (window.IsVisible) await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
        var cancelledProvider = new ProcessEditingArtifactProvider(Path.Combine(directory, "cancel-work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var cancelledWorkspace = new ImageOutputWorkspace(cancelledProvider, null!, null!, null!, new Authors(), 7, "cancel-fixture", NullLoggerFactory.Instance);
        var cancelledModel = new ImageOutputViewModel(OutputTransport.Download, cancelledWorkspace, NullLoggerFactory.Instance, initialize: async token =>
        { using var registration = cancelledProvider.RegisterImport(original); await cancelledWorkspace.AddLocalAsync(registration.Selection, "cancelled-source", OutputLocalProvenance.ImageFolder, token); });
        var cancelledWindow = new ImageOutputWindow(cancelledModel, NullLoggerFactory.Instance); cancelledWindow.Show(); await Task.Delay(40);
        watch.Restart(); await cancelledWindow.CloseOwnedAsync(); await cancelledProvider.DisposeAsync();
        Check(!cancelledWindow.IsVisible && watch.Elapsed < TimeSpan.FromSeconds(30), "LargeSource:CancelCloseDuringPreparationDrainsOwnerWithoutRelease");
        Check(Hash(original) == originalHash, "LargeSource:ReadOnlyCorpusUnchangedAfterNavigationAndCancel");
    }
    private sealed class Discard : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard); }
}
