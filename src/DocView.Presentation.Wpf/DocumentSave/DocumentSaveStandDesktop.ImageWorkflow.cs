using System.Collections.Immutable;
using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Связанное подключение выбора цели, редактора, сохранения и удаления только стенда с заимствованием существующих владельцев среды.</summary>
internal sealed partial class DocumentSaveStandDesktop
{
    private DocumentSaveTargetSelection? selectedTarget;
    private DocumentSaveTargetWindow? targetWindow;
    private DocumentImageDeletionWindow? deletionWindow;
    private DocumentImageDeletionRequest? deletionCapture;
    private DocumentImageDeletionResult? deletionObservation;
    private bool workflowSaving;
    private Guid? workflowDeletingOperation;
    private enum WorkflowResponseLoss { None, Save, Delete }
    private readonly WorkflowResponseLoss workflowResponseLoss = Environment.GetEnvironmentVariable("DOCVIEW_SAVE_IMAGE_RESPONSE_LOSS") switch
    {
        null or "" or "None" => WorkflowResponseLoss.None,
        "Save" => WorkflowResponseLoss.Save,
        "Delete" => WorkflowResponseLoss.Delete,
        _ => throw new ArgumentException("Invalid standalone image fault selector.")
    };
    /// <inheritdoc />
    public DocumentSaveTargetSelection? SelectedTarget => selectedTarget;
    /// <inheritdoc />
    public DocumentImageDeletionResult? DeletionObservation => deletionObservation;
    /// <inheritdoc />
    public bool CanSaveAll => IsAvailable && savedEditor is { IsVisible: true, ViewModel.CanEdit: true, ViewModel.ArchiveKey: not null };
    /// <inheritdoc />
    public bool CanReplaceImage => CanSaveAll && selectedTarget is { } target && savedEditor!.ViewModel.ArchiveKey is { } key &&
        target.Facts.Origin == key.Origin && target.ImageId == key.Image.ImageId && target.Facts.Images.Contains(key.Image);

    /// <inheritdoc />
    public async Task<bool> ChooseTargetAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable || targetWindow is not null) throw new InvalidOperationException("Standalone target chooser unavailable.");
        var current = runtime!;
        var model = new DocumentSaveTargetViewModel(current.Boundary, current.Context, logging.CreateLogger<DocumentSaveTargetViewModel>());
        var window = new DocumentSaveTargetWindow(model, logging) { Owner = owner }; targetWindow = window;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), request.Token);
            if (window.Selection is not { } choice) return false;
            selectedTarget = choice; await RefreshChosenContentAsync(choice.Facts.Properties.DocumentId, token);
            Changed?.Invoke(this, EventArgs.Empty); return true;
        }
        finally { await window.CloseOwnedAsync(); targetWindow = null; }
    }
    /// <summary>Перепроверяет все зафиксированные сведения цели; устаревший идентификатор не перенаправляет сохранение, открытие и удаление.</summary>
    private async Task<DocumentSaveTargetSelection> CurrentTargetAsync(CancellationToken token)
    {
        if (!IsAvailable || selectedTarget is not { } captured) throw new InvalidOperationException("Standalone target absent.");
        captured.Validate(); var current = await runtime!.Boundary.ReadTargetAsync(runtime.Context, captured.Facts.Properties.DocumentId, token);
        if (current is null || !captured.Facts.HasSameRevision(current))
            throw new DocumentContentException("Выбранное изображение изменилось. Обновите выбор.");
        return new(current, captured.ImageId);
    }
    /// <inheritdoc />
    public async Task<bool> OpenTargetAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); var target = await CurrentTargetAsync(token);
        return await OpenArchivedEditorAsync(target.Facts.Images.Single(image => image.ImageId == target.ImageId), token);
    }
    /// <summary>Читает фактическое зафиксированное содержимое каталога и текущий выбор; снимки квитанций не становятся текущими полномочиями.</summary>
    private async Task RefreshChosenContentAsync(int documentId, CancellationToken token)
    {
        var current = runtime ?? throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        committedContent = await ((IDocumentContentReader)current.Boundary).ReadAsync(current.Context, documentId, request.Token);
        var facts = await current.Boundary.ReadTargetAsync(current.Context, documentId, request.Token);
        if (selectedTarget?.Facts.Properties.DocumentId == documentId)
        {
            var imageId = facts?.Images.FirstOrDefault(image => image.ImageId == selectedTarget.ImageId)?.ImageId ??
                facts?.Images.FirstOrDefault(image => image.ImageId == facts.MainImageId)?.ImageId ?? facts?.Images.FirstOrDefault()?.ImageId;
            selectedTarget = facts is not null && imageId is { } chosen ? new(facts, chosen) : null;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
    /// <inheritdoc />
    public async Task<DocumentSaveResult?> SaveAllAsync(bool replace, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); RequireWriteAdmission();
        if (!CanSaveAll || replace && !CanReplaceImage) throw new DocumentContentException("Откройте выбранное изображение перед сохранением.");
        var current = runtime!; var editor = savedEditor!.ViewModel;
        var key = editor.ArchiveKey!;
        var access = await current.EditingAccess.ReadAsync(key.Origin, key.Image, token);
        var baseline = access.Access ?? throw new DocumentContentException("Исходное изображение изменилось или недоступно.");
        var capture = editor.CaptureArchiveSave(baseline, selectedOnly: false);
        workflowSaving = true;
        try
        {
            if (!replace) return await ShowSaveAsync(null, null, token, capture);
            var target = await CurrentTargetAsync(token);
            if (target.ImageId != baseline.Image.ImageId || !target.Facts.Properties.HasSameRevision(baseline.Properties))
                throw new DocumentContentException("Назначение не соответствует открытому изображению.");
            var properties = target.Facts.Properties;
            var draft = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
                string.IsNullOrEmpty(properties.Values.Number), properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray());
            var request = new DocumentSaveRequest(Guid.NewGuid(), current.Context.ActorId, current.Context, properties, capture.Source,
                new(DocumentSaveMode.ReplaceImage, 1, properties.DocumentId, capture.Source.Baseline.Image.ImageId, null, false, null, draft),
                capture.Selection, [], null, []);
            DocumentRenditionSaveWindow? window = null;
            var warnings = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, current.Artifacts.RegisterImport);
            var interaction = new EditedReplacementInteraction(this, target, warnings, () => window ?? owner);
            var model = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.SimulatorArchive, current.Boundary, current.Saves,
                interaction, logging.CreateLogger<DocumentRenditionSaveViewModel>());
            try
            {
                window = new(model, target.Facts, logging, Types, Persons) { Owner = owner }; renditionWindow = window;
                await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
                if (model.Result?.IsComplete == true) await RefreshChosenContentAsync(properties.DocumentId, CancellationToken.None);
                return model.Result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested && model.Result is not null) { return model.Result; }
            finally
            {
                if (model.Result is { } observed) saveObservation = observed;
                try { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
                finally { if (model.Result is { } final) saveObservation = final; renditionWindow = null; }
            }
        }
        finally { workflowSaving = false; }
    }
    private sealed class EditedReplacementInteraction(DocumentSaveStandDesktop desktop, DocumentSaveTargetSelection target,
        IDocumentSaveInteraction warnings, Func<Window> parent) : IDocumentRenditionSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> issues, CancellationToken token) => warnings.ConfirmAsync(issues, token);
        public async Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token)
        {
            var fresh = await desktop.CurrentTargetAsync(token);
            if (!target.Facts.HasSameRevision(fresh.Facts) || captured.Intent.ImageId != target.ImageId) return false;
            return await ReviewImageAsync(parent(), target.Facts, target.ImageId, false, token);
        }
    }
    /// <summary>Владеет фактическим закрытием «Да/Нет» с конечным сроком; ни один ответ не означает решение о правках источника.</summary>
    private static async Task<bool> ReviewImageAsync(Window parent, DocumentMergeFacts facts, int imageId, bool deletion, CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var window = new DocumentImageWorkflowConfirmationWindow(facts, imageId, deletion) { Owner = parent };
        try { await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), request.Token); return window.Accepted; }
        finally { await window.CloseOwnedAsync(); }
    }
    /// <inheritdoc />
    public async Task<DocumentImageDeletionResult?> DeleteTargetAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); RequireWriteAdmission();
        var target = await CurrentTargetAsync(token);
        return await ShowDeletionAsync(new(Guid.NewGuid(), target.Facts, target.ImageId), null, token);
    }
    /// <inheritdoc />
    public Task<DocumentImageDeletionResult?> RecoverDeletionAsync(DocumentImageDeletionResult original, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (deletionCapture is null || original.OperationId != deletionCapture.OperationId || original.Backend != DocumentSaveBackend.SimulatorArchive)
            throw new InvalidOperationException("Original deletion capture unavailable.");
        return ShowDeletionAsync(deletionCapture, original, token);
    }
    private async Task<DocumentImageDeletionResult?> ShowDeletionAsync(DocumentImageDeletionRequest capture,
        DocumentImageDeletionResult? previous, CancellationToken token)
    {
        if (!IsAvailable || deletionWindow is not null) throw new InvalidOperationException("Standalone deletion unavailable.");
        var current = runtime!; DocumentImageDeletionWindow? window = null;
        var interaction = new DeletionInteraction(this, () => window ?? owner);
        var model = new DocumentImageDeletionViewModel(current.ImageDeletion, capture, interaction,
            logging.CreateLogger<DocumentImageDeletionViewModel>(), previous);
        void Retain()
        {
            if (model.Result is not { } result) return;
            if (deletionObservation is { IsComplete: false } old && old.OperationId != result.OperationId)
                throw new InvalidDataException("Unresolved deletion cannot be displaced.");
            if (deletionObservation is { IsComplete: true } complete && complete.OperationId == result.OperationId && !result.IsComplete) return;
            deletionCapture = capture; deletionObservation = result;
        }
        try
        {
            workflowDeletingOperation = capture.OperationId;
            window = new(model, logging, previous is not null) { Owner = owner }; deletionWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            Retain();
            if (model.Result?.IsComplete == true) await RefreshChosenContentAsync(capture.Original.Properties.DocumentId, CancellationToken.None);
            return model.Result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && model.Result is not null) { return model.Result; }
        finally
        {
            Retain();
            try { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
            finally { Retain(); deletionWindow = null; workflowDeletingOperation = null; }
        }
    }
    private sealed class DeletionInteraction(DocumentSaveStandDesktop desktop, Func<Window> parent) : IDocumentImageDeletionInteraction
    {
        public async Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token)
        {
            if (!await ReviewImageAsync(parent(), request.Original, request.ImageId, true, token)) return false;
            if (desktop.savedEditor is { } editor && editor.ViewModel.ArchiveKey?.Image.ImageId == request.ImageId)
            {
                if (!await editor.ViewModel.PrepareLeaveAsync(EditingLeaveReason.Navigation, token)) return false;
                await editor.CloseOwnedAsync(); if (ReferenceEquals(desktop.savedEditor, editor)) desktop.savedEditor = null;
            }
            return true;
        }
    }
    /// <summary>Дожидается только фактических собственных представлений; исходные данные и наблюдение удаления остаются для повторного открытия среды той же области.</summary>
    private async Task DrainImageWorkflowViewsAsync()
    {
        if (archiveReviewWindow is not null) { await archiveReviewWindow.CloseOwnedAsync(); archiveReviewWindow = null; }
        if (targetWindow is not null) { await targetWindow.CloseOwnedAsync(); targetWindow = null; }
        if (deletionWindow is not null) { await deletionWindow.CloseOwnedAsync(); deletionWindow = null; }
    }
}
