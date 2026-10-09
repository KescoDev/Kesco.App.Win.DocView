using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Actual owned HWNDs and source-shaped confirmations over controlled SQL/journal ports, never database/device acceptance.</summary>
internal static class NativeFormsUiProof
{
    private static readonly Assembly Views = typeof(PrintWindow).Assembly;
    private static readonly BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    internal static async Task RunAsync(Window owner, List<string> checks)
    {
        foreach (var kind in Enum.GetValues<DocumentArchiveReviewKind>())
        {
            var ports = new Mutations(kind); await using var boundary = new NativeArchiveMutationBoundary(ports, ports, 1, NullLogger<NativeArchiveMutationBoundary>.Instance);
            var prompt = new Prompt(); await using var model = new DocumentArchiveReviewViewModel(kind, ports.First, kind == DocumentArchiveReviewKind.Merge ? ports.Second : null,
                null, prompt, NullLoggerFactory.Instance, boundary);
            var view = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentArchiveReviewWindow", true)!, Internal, null, [model, NullLoggerFactory.Instance], null)!;
            view.Owner = owner; prompt.Owner = view; view.Show();
            Require(new WindowInteropHelper(view).Handle != 0, "ActualMutationHwnd_" + kind);
            var confirm = Button(view, "Save.ArchiveReview.Confirm"); Require(confirm.IsEnabled && confirm.Command is not null, "ActualCapturedMutationCommand_" + kind);
            await model.ConfirmCommand.ExecuteAsync(); Require(model.Outcome == DocumentArchiveReviewOutcome.ServerConfirmed && !confirm.IsEnabled && ports.Writes == 1, "ActualMutationOneShotConfirmedUi_" + kind);
            if (kind == DocumentArchiveReviewKind.ElectronicFormDelete) Require(prompt.Count == 2 && ports.Last!.WholeDocumentConfirmed, "ActualSecondWholeDocumentConfirmation");
            await model.RecoverCommand.ExecuteAsync(); Require(ports.Writes == 1, "ActualMutationRecoveryNoReplay_" + kind);
            view.Close(); await WaitAsync(() => !view.IsVisible);
        }
        var uncertain = new Mutations(DocumentArchiveReviewKind.DocumentDelete) { LoseReply = true };
        await using (var boundary = new NativeArchiveMutationBoundary(uncertain, uncertain, 1, NullLogger<NativeArchiveMutationBoundary>.Instance))
        {
            var prompt = new Prompt(); await using var model = new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.DocumentDelete, uncertain.First, null, null, prompt, NullLoggerFactory.Instance, boundary);
            var view = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentArchiveReviewWindow", true)!, Internal, null, [model, NullLoggerFactory.Instance], null)!;
            view.Owner = owner; prompt.Owner = view; view.Show(); await model.ConfirmCommand.ExecuteAsync();
            Require(model.Outcome == DocumentArchiveReviewOutcome.OutcomeUnknown && !Button(view, "Save.ArchiveReview.Confirm").IsEnabled && Button(view, "Save.ArchiveReview.Recover").IsEnabled,
                "ActualUnknownUiRecoveryOnlyNoEnabledRepeat"); await model.RecoverCommand.ExecuteAsync(); Require(uncertain.Writes == 1, "ActualUnknownUiNeverReplays"); view.Close(); await WaitAsync(() => !view.IsVisible);
            var capture = (await boundary.ReadRetainedRequestAsync(uncertain.Last!.OperationId, default))!;
            await using var historical = new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.DocumentDelete, capture.First, null, null, prompt, NullLoggerFactory.Instance, boundary);
            historical.RestoreNativeOperation(capture, (await boundary.RecoverAsync(capture.OperationId, default))!);
            var restored = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentArchiveReviewWindow", true)!, Internal, null, [historical, NullLoggerFactory.Instance], null)!;
            restored.Owner = owner; restored.Show(); Require(!Button(restored, "Save.ArchiveReview.Confirm").IsEnabled && Button(restored, "Save.ArchiveReview.Recover").IsEnabled,
                "ActualHistoricalMutationWindowRestoredWithoutCurrentSource"); restored.Close(); await WaitAsync(() => !restored.IsVisible);
        }
        var imageFacts = new Mutations(DocumentArchiveReviewKind.DocumentDelete).First;
        imageFacts = imageFacts with { Images = [new(1, 1, imageFacts.Properties.SavedAt, 1, imageFacts.Properties.ModifiedAt, 1,
            0, imageFacts.Properties.ModifiedAt, 1, "TIF", 1, 128, null, "")] };
        var imagePrompt = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentImageWorkflowConfirmationWindow", true)!, Internal, null,
            [imageFacts, 1, true], null)!; imagePrompt.Owner = owner; imagePrompt.Show();
        Require(Button(imagePrompt, "Save.Image.Confirmation.Cancel").IsDefault && !Button(imagePrompt, "Save.Image.Confirmation.Accept").IsDefault, "ActualImagePromptDefaultsToNo");
        Button(imagePrompt, "Save.Image.Confirmation.Cancel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Require(!(bool)imagePrompt.GetType().GetProperty("Accepted", Internal)!.GetValue(imagePrompt)!, "ActualImagePromptCancelNeverApproves");
        var images = new Images(imageFacts); var imageBoundary = new NativeImageDeletionBoundary(images, images, 1, NullLogger<NativeImageDeletionBoundary>.Instance);
        await using (var service = new DocumentImageDeletionService(imageBoundary, NullLogger<DocumentImageDeletionService>.Instance))
        {
            var request = new DocumentImageDeletionRequest(Guid.NewGuid(), images.Before, 2);
            await service.DeleteAsync(request, default); var retained = (await imageBoundary.ReadRetainedRequestAsync(request.OperationId, default))!;
            var previous = await service.RecoverAsync(retained.Original.Origin, retained.OperationId, 1, 2, default);
            await using var model = new DocumentImageDeletionViewModel(service, retained, images, NullLogger<DocumentImageDeletionViewModel>.Instance, previous);
            var restored = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentImageDeletionWindow", true)!, Internal, null, [model, NullLoggerFactory.Instance, false], null)!;
            restored.Owner = owner; restored.Show(); Require(!Button(restored, "Save.ImageDeletion.Delete").IsEnabled && Button(restored, "Save.ImageDeletion.Recover").IsEnabled, "ActualHistoricalImageDeletionWindowIsRecoveryOnly");
            await model.RecoverCommand.ExecuteAsync(); Require(images.Writes == 1, "ActualHistoricalImageDeletionNeverRepeats"); restored.Close(); await WaitAsync(() => !restored.IsVisible);
        }
        var forms = new Forms();
        var desktop = new NativeElectronicFormPrintDesktop(forms, forms, forms, forms, false, _ => false,
            (_, _, _, _, _) => throw new InvalidOperationException("Unsupported renderer must never construct a print view"), NullLoggerFactory.Instance);
        var chooser = await desktop.CreateAsync(owner, forms.Facts.Origin, 1, 1, default); chooser.Show();
        Require(new WindowInteropHelper(chooser).Handle != 0 && !Button(chooser, "ElectronicForm.Print.Prepare").IsEnabled && forms.Opens == 0,
            "ActualImagelessTemplateChooserHasPreciseUnsupportedGate"); chooser.Close(); await WaitAsync(() => !chooser.IsVisible);
        desktop = new(forms, forms, forms, forms, false, _ => true,
            (_, _, _, _, _) => throw new InvalidOperationException("Cancelled rendering must never construct a print view"), NullLoggerFactory.Instance);
        chooser = await desktop.CreateAsync(owner, forms.Facts.Origin, 1, 1, default); chooser.Show();
        var choiceModel = (ElectronicFormPrintChoiceViewModel)chooser.DataContext; var opening = choiceModel.OpenAsync(); await forms.Started.Task;
        chooser.Close(); await opening; await WaitAsync(() => !chooser.IsVisible);
        Require(forms.Drained && forms.Opens == 1, "ActualImagelessChooserCloseCancelsAndJoinsOwnedRendering");
        void Require(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }
    }
    private sealed class Prompt : IDocumentArchiveReviewInteraction
    {
        internal Window Owner = null!; internal int Count;
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => ShowAsync();
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts facts, CancellationToken token) => ShowAsync();
        private async Task<bool> ShowAsync()
        {
            Count++; var type = Views.GetType("DocView.Presentation.Wpf.DocumentSaveStandDesktop+ArchiveConfirmationWindow", true)!;
            var prompt = (Window)Activator.CreateInstance(type, Internal, null, ["Controlled original confirmation", "Captured synthetic target; real owned Yes/No HWND"], null)!;
            prompt.Owner = Owner; var closed = (Task)type.GetMethod("ShowAsync", Internal)!.Invoke(prompt, null)!;
            if (!Button(prompt, "Save.ArchiveReview.Prompt.Cancel").IsDefault) throw new InvalidOperationException("Original prompt must default to No");
            Button(prompt, "Save.ArchiveReview.Prompt.Accept").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); await closed;
            return (bool)type.GetProperty("Accepted", Internal)!.GetValue(prompt)!;
        }
    }
    private sealed class Mutations : INativeArchiveMutationRepository, INativeArchiveMutationJournal
    {
        internal DocumentMergeFacts First, Second; internal NativeArchiveMutationRequest? Last; private NativeArchiveMutationEntry? entry;
        internal int Writes; internal bool LoseReply;
        internal Mutations(DocumentArchiveReviewKind kind)
        {
            var date = new DateTime(2026, 10, 1); var property = new DocumentPropertySnapshot(1, 1, new(10, "", "", null, false, ""), null, 1, 1, date, date,
                [], [], kind == DocumentArchiveReviewKind.ElectronicFormDelete, true, 0, DocumentPropertyFields.All);
            First = new(new WorkDocumentContext(new(1)), property, [], null); Second = First with { Properties = property with { DocumentId = 2 } };
        }
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int id, CancellationToken token) => Task.FromResult<DocumentMergeFacts?>(
            Writes == 0 ? id == 1 ? First : Second : Last!.Kind == NativeArchiveMutationKind.Merge && id == Last.Merge!.SurvivingDocumentId ? id == 1 ? First : Second : null);
        public Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(DocumentSaveIssue.None); }
        public Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token) { Last = request; Writes++; if (LoseReply) throw new IOException("Controlled response loss"); return Task.CompletedTask; }
        public Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid id, CancellationToken token) => Task.FromResult(entry);
        public Task WriteMutationAsync(NativeArchiveMutationEntry next, long? expected, CancellationToken token)
        { if (entry?.Revision != expected) throw new InvalidDataException(); next.Validate(); entry = next; return Task.CompletedTask; }
    }
    private sealed class Forms : IElectronicFormPrintFactsReader, IElectronicFormPrintRenderer, IEditingArtifactRenderer, IPrinterCatalog
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously); internal int Opens; internal bool Drained;
        internal ElectronicFormPrintFacts Facts = new(new DocumentNodeContext(1), new(1, 1, new(10, "", "", null, false, ""), null, 1, 1,
            new(2026, 10, 1), new(2026, 10, 1), [], [], true, true, 0, DocumentPropertyFields.All), new(2026, 10, 1), 1, [new(17, "Controlled report", "/proof/wait", 1, 9)]);
        public Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int id, int actor, CancellationToken token) => Task.FromResult<ElectronicFormPrintFacts?>(Facts);
        public async Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token)
        { Opens++; Started.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException(); } finally { Drained = true; } }
        public Task<PageFrame> RenderAsync(IEditingArtifactLease lease, EditingPage page, EditingPageAnnotations? notes, EditingAnnotationView view, int width, int height, CancellationToken token) => throw new InvalidOperationException();
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => throw new InvalidOperationException("No printer access allowed");
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token) => throw new InvalidOperationException();
    }
    private sealed class Images : INativeImageDeletionRepository, INativeImageDeletionJournal, IDocumentImageDeletionInteraction
    {
        internal DocumentMergeFacts Before; internal int Writes; private NativeImageDeletionEntry? entry;
        internal Images(DocumentMergeFacts source) { Before = source with { MainImageId = 1, Images = [source.Images[0], source.Images[0] with { ImageId = 2 }] }; }
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int document, CancellationToken token) => Task.FromResult<DocumentMergeFacts?>(Before);
        public Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token) => Task.FromResult(DocumentSaveIssue.None);
        public Task DeleteAsync(int image, CancellationToken token) { Writes++; throw new IOException("Controlled image delete lost response"); }
        public Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid id, CancellationToken token) => Task.FromResult(entry);
        public Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expected, CancellationToken token) { if (entry?.Revision != expected) throw new InvalidDataException(); entry = next; return Task.CompletedTask; }
        public Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token) => throw new InvalidOperationException("Historical deletion cannot ask for another confirmation");
    }
    private static Button Button(DependencyObject root, string id)
    {
        if (root is Button button && AutomationProperties.GetAutomationId(button) == id) return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { try { return Button(VisualTreeHelper.GetChild(root, i), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static async Task WaitAsync(Func<bool> predicate)
    { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)); while (!predicate()) await Task.Delay(10, deadline.Token); }
}
