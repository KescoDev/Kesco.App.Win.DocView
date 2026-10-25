using System.Collections.Immutable;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Existing production WPF/Core/coordinator/file/read adapters over explicitly isolated simulator authorities.
    private static async Task RunSave65RenditionAsync()
    {
        foreach (bool pdf in new[] { true, false }) await Save65RenditionCaseAsync(pdf);
        Check(DatabaseActivity.ActiveCount == 0, "Save65Rendition:NoProductionDatabaseActivity");
    }

    private static async Task Save65RenditionCaseAsync(bool pdf)
    {
        string label = "Save65Rendition:" + (pdf ? "PDF" : "TIFF");
        string directory = Path.Combine(root, pdf ? "save65-rendition-pdf" : "save65-rendition-tiff"); Directory.CreateDirectory(directory);
        string original = Path.Combine(directory, pdf ? "исходный документ.pdf" : "исходный документ.tif");
        if (pdf) FixtureCorpus.WritePdf(original); else FixtureCorpus.WriteTiff(original, 64, 96, 3);
        string originalHash = Hash(original), nonce = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
        int publications = 0;
        var options = new StandDocumentSaveRuntimeOptions(worker, Path.Combine(temporary, "docview-editing-" + nonce),
            Path.Combine(temporary, "docview-save-archive-" + nonce), 1, 1, new(true, [new(1, false, false, [])], [1, 2], [1]),
            Path.Combine(temporary, "docview-save-simulator-" + nonce), Path.Combine(temporary, "docview-save-journal-" + nonce),
            Path.Combine(temporary, "docview-save-artifacts-" + nonce), 1251)
        { Fault = (point, _, _) => { if (point == StandSaveFaultPoint.CatalogPublished) publications++; return Task.CompletedTask; } };
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        EditingOutputFormat format = pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff;
        var review = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1,
            new(new(1, "", "", new(2026, 1, 1), false, ""), false, true, [1, 2]), token);
        DocumentSaveResult seed;
        using (var source = runtime.Artifacts.RegisterImport(original))
        {
            seed = await runtime.Saves.SubmitAsync(new(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(source.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, review!.Validation.Candidate),
                new(format, [], []), [], null, review.Validation.Confirmations), token);
        }
        Check(seed.IsComplete && seed.Backend == DocumentSaveBackend.SimulatorArchive && !seed.CanCheckpointNativeSource,
            label + ":SeedConfirmedThroughExistingSimulatorCoordinator");
        string Extension() => pdf ? ".PDF" : ".TIF";
        string seedCanonical = Path.Combine(options.StandRoot, "Saved", seed.OperationId.ToString("N") + Extension());
        string seedHash = Hash(seedCanonical);
        var target = (await runtime.ImageDeletion.ReadAsync(runtime.Context, seed.Identities!.DocumentId, token))!;
        Check(target.Images.Length == 1 && target.MainImageId == seed.Identities.ImageId, label + ":ExactExistingTargetCaptured");
        DocumentSaveRequest Request(LocalDocumentSaveSource source) => new(Guid.NewGuid(), 1, runtime.Context, target.Properties, source,
            new(DocumentSaveMode.NewImage, 1, target.Properties.DocumentId, null, null, false, null,
                new(target.Properties.Values, false, true, target.Properties.Persons.Where(x => x.Position == 0).Select(x => x.PersonId).ToImmutableArray())),
            new(format, [], []), [], null, []);

        // Cancel the actual rendition window before any command dispatch; its VM owns only this registration.
        var cancellationRegistration = runtime.Artifacts.RegisterImport(original);
        var cancelledModel = new DocumentRenditionSaveViewModel(Request(new(cancellationRegistration.Selection)), DocumentSaveBackend.SimulatorArchive,
            runtime.Boundary, runtime.Saves, new Save65RenditionInteraction(), NullLogger<DocumentRenditionSaveViewModel>.Instance, cancellationRegistration);
        var cancelledWindow = CreateSave65RenditionWindow(cancelledModel, target);
        try
        {
            cancelledWindow.Show(); await Settle(cancelledWindow); await Click(cancelledWindow, "Save.Rendition.Cancel");
            await CloseSave65WindowAsync(cancelledWindow);
            var afterCancel = await runtime.Content.ReadAsync(runtime.Context, target.Properties.DocumentId, token);
            Check(cancelledModel.Result is null && publications == 1 && afterCancel!.Images.Count == 1 &&
                Hash(original) == originalHash && Hash(seedCanonical) == seedHash, label + ":ActualWindowCancelPreservesSourceTargetAndCanonicalBeforeDispatch");
        }
        finally { await CloseSave65WindowAsync(cancelledWindow); await cancelledModel.DisposeAsync(); }

        Window? correction = null, renditionWindow = null; LocalEditorDocumentSaveImport? accepted = null;
        DocumentRenditionSaveViewModel? model = null;
        try
        {
            correction = await OpenSave65CorrectionAsync(runtime, original);
            var row = (ImageOutputRow)correction.GetType().GetField("row", Instance)!.GetValue(correction)!;
            await Wait(() => row.Editor?.CanEdit == true); var editor = row.Editor!;
            editor.SetSelection([editor.Pages[1].Id]); await Settle(correction);
            await Click(correction, "Editor.RotateRight"); await Wait(() => editor.CanEdit && editor.Pages[1].Transform.QuarterTurns == 1);
            Find<ComboBox>(correction, "Save.SourceReview.PageMode").SelectedValue = ImageOutputPageMode.List;
            Find<TextBox>(correction, "Save.SourceReview.Pages").Text = "2,3"; await Settle(correction);
            Check(row.Pages == "2,3" && row.PageMode == ImageOutputPageMode.List, label + ":CorrectedSourcePageMembershipCapturedInGraphOrder");
            Capture(correction, pdf ? "save65-rendition-pdf-correction.png" : "save65-rendition-tiff-correction.png");
            await Click(correction, "Save.SourceReview.Accept"); await Wait(() => !correction.IsVisible, 60000);
            accepted = (LocalEditorDocumentSaveImport)correction.GetType().GetProperty("Result", Instance)!.GetValue(correction)!;
            Check(accepted is { Pages: 2 } && accepted.Format == format, label + ":FinishedPrivateCorrectionRetainsTwoSelectedPages");
            model = new(Request(accepted!.Source), DocumentSaveBackend.SimulatorArchive, runtime.Boundary, runtime.Saves,
                new Save65RenditionInteraction(), NullLogger<DocumentRenditionSaveViewModel>.Instance, accepted.Registration);
            renditionWindow = CreateSave65RenditionWindow(model, target); renditionWindow.Show(); await Settle(renditionWindow);
            Check(model.Captured.Intent.Mode == DocumentSaveMode.NewImage && model.Captured.Intent.PrintedFormId is null &&
                model.Captured.Intent.ImageId is null && !model.MakeMain, label + ":ActualRenditionWindowShowsOrdinaryAdditionWithoutReplacement");
            Capture(renditionWindow, pdf ? "save65-rendition-pdf-window.png" : "save65-rendition-tiff-window.png");
            await Click(renditionWindow, "Save.Rendition.Accept"); await Wait(() => model.Result is not null && !model.IsBusy, 90000);
            var result = model.Result!;
            Check(result.IsComplete && result.Completed == result.Required && result.Backend == DocumentSaveBackend.SimulatorArchive && !result.CanCheckpointNativeSource,
                label + ":RequiredSaveCompletionConfirmedInSimulatorOnly:" + model.Status);
            Check(result.Identities!.DocumentId == seed.Identities.DocumentId && result.Identities.ImageId != seed.Identities.ImageId && publications == 2,
                label + ":SameDocumentReceivesExactlyOneNewImageIdentity");
            await CloseSave65WindowAsync(renditionWindow); renditionWindow = null;
            var content = (await runtime.Content.ReadAsync(runtime.Context, result.Identities.DocumentId, token))!;
            var added = content.Images.Single(x => x.ImageId == result.Identities.ImageId);
            Check(content.Images.Count == 2 && content.Images.Any(x => x.ImageId == seed.Identities.ImageId) &&
                content.MainImageId == seed.Identities.ImageId && added.Pages == 2 && added.PrintedFormId is null,
                label + ":OrdinaryReadPipelineRetainsOldImageAndMainAndFindsNewTwoPageImage");
            string canonical = Path.Combine(options.StandRoot, "Saved", result.OperationId.ToString("N") + Extension());
            if (pdf)
            {
                using var document = UglyToad.PdfPig.PdfDocument.Open(canonical);
                Check(document.NumberOfPages == 2 && document.GetPage(1).Text.Contains("page 2 of 3") && document.GetPage(2).Text.Contains("page 3 of 3") &&
                    Math.Abs(document.GetPage(1).Width - 800) < .1 && Math.Abs(document.GetPage(1).Height - 600) < .1 &&
                    Math.Abs(document.GetPage(2).Width - 600) < .1 && Math.Abs(document.GetPage(2).Height - 800) < .1,
                    label + ":ActualCanonicalPdfRetainsSelectedVectorTextOrderAndOnlyPageTwoRotation");
            }
            else CheckTiff(canonical, [(96, 64), (64, 96)], label);
            using var display = runtime.Content.RetainDisplayImage(runtime.Context, added);
            await runtime.Content.PrepareThumbnailsAsync(runtime.Context, added, token);
            using var registration = runtime.Artifacts.RegisterImport(original);
            await using var originalLease = await runtime.Artifacts.OpenImportAsync(registration.Selection, token);
            for (int i = 0; i < 2; i++)
            {
                // TIFF physical fidelity uses native pixel bounds: magnified previews may interpolate
                // before or after rotation. PDF retains its independent native vector-render oracle.
                int renderBound = pdf ? 800 : 96;
                var reopened = await runtime.Content.RenderAsync(runtime.Context, added, i, renderBound, renderBound, 0, token);
                PageFrame expected;
                if (pdf) expected = await Save65RenditionNativePdfAsync(original, i + 1, i == 0 ? 1 : 0, token);
                else
                {
                    var geometry = originalLease.NativePages[i + 1];
                    var page = new EditingPage(Guid.NewGuid(), originalLease.Id, i + 1, geometry, new(i == 0 ? 1 : 0), geometry.Bounds);
                    expected = await runtime.Artifacts.RenderAsync(originalLease, page, null, new(), renderBound, renderBound, token);
                }
                Check(expected.Width == reopened.Width && expected.Height == reopened.Height && expected.Pixels.SequenceEqual(reopened.Pixels),
                    label + $":OrdinaryReopenPage{i + 1}ExactlyMatchesIndependentSelectedOriginalAndRotation");
            }
            Check(Hash(original) == originalHash && Hash(seedCanonical) == seedHash, label + ":LocalOriginalAndPreviouslySavedCanonicalRemainUnchanged");
            outputs.Add(new { Case = label, SaveBackend = "SimulatorArchive", ProductionSql = false, NativeRpc = false,
                SeedDocumentId = seed.Identities.DocumentId, SeedImageId = seed.Identities.ImageId, result.OperationId,
                result.Identities.DocumentId, result.Identities.ImageId, added.Pages, added.Format, Canonical = canonical,
                CanonicalSha256 = Hash(canonical), SeedCanonicalSha256 = seedHash, Publications = publications });
        }
        finally
        {
            if (renditionWindow is not null) await CloseSave65WindowAsync(renditionWindow);
            if (model is not null) await model.DisposeAsync();
            if (correction?.IsVisible == true) await CloseSave65WindowAsync(correction);
            if (accepted is not null) await accepted.DisposeAsync();
        }
    }

    private static Window CreateSave65RenditionWindow(DocumentRenditionSaveViewModel model, DocumentMergeFacts target)
    {
        var type = Wpf.GetType("DocView.Presentation.Wpf.DocumentRenditionSaveWindow", true)!;
        return (Window)Activator.CreateInstance(type, Instance, null,
            [model, target, NullLoggerFactory.Instance, new LookupEntry[] { new(1, "Synthetic type") },
                new LookupEntry[] { new(1, "Synthetic person A"), new(2, "Synthetic person B") }, false, new LookupEntry[] { new(1, "Synthetic storage") }, null], null)!;
    }
    private static async Task<PageFrame> Save65RenditionNativePdfAsync(string original, int pageIndex, int quarterTurns, CancellationToken token)
    {
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        try
        {
            var request = new DocView.Imaging.Contracts.PageRequest(original, pageIndex, 800, 800, quarterTurns, ExpectedPages: 3);
            return await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport, [request, token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
    }
    private sealed class Save65RenditionInteraction : IDocumentRenditionSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Captured rendition cannot be repicked.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token) => Task.FromResult(captured.Intent.Mode == DocumentSaveMode.NewImage);
    }
}
