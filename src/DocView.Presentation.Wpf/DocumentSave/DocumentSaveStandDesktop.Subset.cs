using System.Collections.Immutable;
using System.ComponentModel;
using System.Windows.Automation;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Подключает существующие отдельные протоколы подмножества и остатка к собственным представлениям приложения без включения реального адаптера.</summary>
internal sealed partial class DocumentSaveStandDesktop : IDocumentSaveRemainderCopyHost, IDocumentSaveRemainderReplacementInteraction
{
    private DocumentEditorWindow? savedEditor;
    private DocumentSavePageSelectionWindow? pageChooser;
    private DocumentSaveRemainderWindow? remainderWindow;
    private readonly List<DocumentDetachedCopyWindow> copyWindows = [];
    private DocumentSaveResult? subsetResult;
    private bool remainderResolved;
    private readonly string? subsetScope = ReadSubsetScope();
    private readonly SubsetResponseLoss subsetResponseLoss = ReadSubsetResponseLoss();
    private bool subsetFirstActive, subsetSecondActive;
    private enum SubsetResponseLoss { None, First, Second }
    /// <summary>Явная тестовая область только отдельного стенда, а не произвольный файловый корень и реальный контекст.</summary>
    private static string? ReadSubsetScope()
    {
        var value = Environment.GetEnvironmentVariable("DOCVIEW_SAVE_SUBSET_SCOPE");
        if (string.IsNullOrEmpty(value)) return null;
        return Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty ? id.ToString("N") :
            throw new ArgumentException("Invalid standalone subset scope.");
    }
    /// <summary>Замкнутый явно включаемый выбор ошибок существующей точки CatalogPublished стенда; обычный запуск этот адаптер не создаёт.</summary>
    private static SubsetResponseLoss ReadSubsetResponseLoss()
    {
        var value = Environment.GetEnvironmentVariable("DOCVIEW_SAVE_SUBSET_RESPONSE_LOSS");
        return value switch
        {
            null or "" or "None" => SubsetResponseLoss.None,
            "First" => SubsetResponseLoss.First,
            "Second" => SubsetResponseLoss.Second,
            _ => throw new ArgumentException("Invalid standalone subset fault selector.")
        };
    }

    /// <inheritdoc />
    public bool CanSavePart => IsAvailable && savedEditor is { IsVisible: true, ViewModel.CanEdit: true } current &&
        current.ViewModel.Pages.Count(page => page.IsIncluded) > 1 && (subsetResult is null || remainderResolved ||
            subsetResult is { Outcome: DocumentSaveOutcome.Rejected, Phase: DocumentSavePhase.Accepted, Identities: null, Completed: DocumentSaveRequiredSteps.None });
    /// <inheritdoc />
    public bool CanOpenRemainder => IsAvailable && (subsetResult?.IsComplete == true || subsetResult?.Phase == DocumentSavePhase.Aborted) && !remainderResolved;
    /// <inheritdoc />
    public DocumentSaveResult? SubsetResult => subsetResult;
    /// <inheritdoc />
    public bool HasPendingRemainder => subsetResult is not null && !remainderResolved &&
        !(subsetResult is
        {
            Outcome: DocumentSaveOutcome.NotStarted or DocumentSaveOutcome.Rejected,
            Phase: DocumentSavePhase.Accepted, Identities: null, Completed: DocumentSaveRequiredSteps.None
        });
    /// <inheritdoc />
    public bool CanCompleteSecond => IsAvailable;
    /// <inheritdoc />
    public async Task CompleteSecondAsync(DocumentSaveResult original, CancellationToken token)
    {
        if (remainderWindow is not { IsVisible: true } || original.OperationId == subsetResult?.OperationId)
            throw new InvalidOperationException("Pinned second completion owner is unavailable.");
        _ = await RecoverAsync(original, token);
    }

    /// <inheritdoc />
    public async Task<bool> OpenSavedAsync(DocumentSaveResult original, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable || !original.IsComplete || original.Backend != DocumentSaveBackend.SimulatorArchive || original.Identities is null)
            throw new InvalidOperationException("Complete standalone source receipt is required.");
        var current = runtime!;
        var confirmed = await current.Saves.RecoverAsync(original.OperationId, token);
        if (!confirmed.IsComplete || confirmed.Identities != original.Identities || confirmed.Backend != original.Backend || confirmed.Required != original.Required)
            throw new InvalidOperationException("Saved source is no longer confirmed.");
        var content = await ((IDocumentContentReader)current.Boundary).ReadAsync(current.Context, original.Identities.DocumentId, token);
        var image = content?.Images.SingleOrDefault(value => value.ImageId == original.Identities.ImageId) ??
            throw new DocumentContentException("Сохранённое изображение недоступно.");
        return await OpenArchivedEditorAsync(image, token);
    }

    /// <summary>Разделяет точного текущего владельца редактора и окна между открытием квитанции и свежим выбором каталога.</summary>
    private async Task<bool> OpenArchivedEditorAsync(DocumentImageMetadata image, CancellationToken token)
    {
        var current = runtime ?? throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
        if (savedEditor is { IsVisible: true } existing && existing.ViewModel.ArchiveKey == new DocumentEditingOwnerKey(current.Context, image))
        { existing.Activate(); return true; }
        if (savedEditor is { } previous)
        {
            if (!await previous.ViewModel.PrepareLeaveAsync(EditingLeaveReason.Navigation, token)) return false;
            await previous.CloseOwnedAsync(); if (ReferenceEquals(savedEditor, previous)) savedEditor = null;
        }
        if (pendingEditors.Count >= 8) throw new DocumentContentException("Завершите закрытие ранее открытых редакторов.");
        var lease = await host!.AcquireAsync(new(current.Context, image), token);
        var model = new DocumentEditorViewModel(lease, logging.CreateLogger<DocumentEditorViewModel>());
        pendingEditors.Add(model);
        try
        {
            savedEditor = new(model, logging, null, current.Artifacts.RegisterImport,
                editor => new EditorAnnotationGroupsViewModel(editor, current.Boundary, logging.CreateLogger<EditorAnnotationGroupsViewModel>()),
                new WindowsPhysicalDisplayReader(logging.CreateLogger<WindowsPhysicalDisplayReader>()))
            { Owner = owner };
            AutomationProperties.SetAutomationId(savedEditor, "Save.Subset.Editor.Window");
            var window = savedEditor; model.PropertyChanged += SavedEditorChanged;
            window.Closed += (_, _) =>
            {
                model.PropertyChanged -= SavedEditorChanged;
                if (ReferenceEquals(savedEditor, window)) savedEditor = null;
                Changed?.Invoke(this, EventArgs.Empty);
            };
            window.Show(); pendingEditors.Remove(model);
        }
        catch
        {
            if (savedEditor?.ViewModel == model) pendingEditors.Remove(model);
            else { await model.DisposeAsync(); pendingEditors.Remove(model); }
            throw;
        }
        Changed?.Invoke(this, EventArgs.Empty); return true;
    }
    private void SavedEditorChanged(object? sender, PropertyChangedEventArgs args) => Changed?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc />
    public async Task<DocumentSaveResult?> SavePartAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        RequireWriteAdmission();
        if (!CanSavePart) throw new InvalidOperationException("A current multi-page editor with no pending remainder is required.");
        subsetResult = null; remainderResolved = false;
        var editor = savedEditor!.ViewModel;
        var state = editor.State ?? throw new InvalidOperationException("Editor has no current publication.");
        var page = editor.ActivePage ?? throw new InvalidOperationException("Editor has no active page.");
        var model = new DocumentSavePageSelectionViewModel(state.Graph, page.Id,
            state.Graph.Pages.Where(value => value.IsIncluded && editor.SelectedPages.Contains(value.Id)).Select(value => value.Id).ToImmutableArray());
        var window = new DocumentSavePageSelectionWindow(model, state.Graph.Format) { Owner = savedEditor };
        pageChooser = window;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { await OwnedWindowRequest.ObserveAsync(window, window.ChooseAsync(), request.Token); }
        finally { await window.CloseOwnedAsync(); pageChooser = null; }
        token.ThrowIfCancellationRequested(); if (window.Selection is null) return null;
        var key = editor.ArchiveKey ?? throw new InvalidOperationException("Original archived owner was closed.");
        var access = await runtime!.EditingAccess.ReadAsync(key.Origin, key.Image, token);
        var baseline = access.Access ?? throw new DocumentContentException("Исходное изображение больше недоступно для сохранения.");
        var capture = editor.CaptureArchiveSubset(baseline, model.SourceRevision, window.Selection);
        subsetFirstActive = true;
        try { return await ShowSaveAsync(null, null, token, capture, ObserveSubsetResult); }
        finally { subsetFirstActive = false; }
    }
    private void ObserveSubsetResult(DocumentSaveResult? result)
    { if (result is not null) subsetResult = result; Changed?.Invoke(this, EventArgs.Empty); }
    private void ObserveSubsetRecovery(DocumentSaveResult original, DocumentSaveResult? observed)
    {
        if (subsetResult?.OperationId != original.OperationId || observed is null) return;
        if (observed.OperationId != original.OperationId || observed.Backend != original.Backend || observed.Required != original.Required ||
            original.Identities is not null && observed.Identities != original.Identities || (observed.Completed & original.Completed) != original.Completed)
            throw new InvalidOperationException("Subset recovery escaped its originating result.");
        subsetResult = observed; Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public async Task OpenRemainderAsync(CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!CanOpenRemainder || remainderWindow is not null) throw new InvalidOperationException("Confirmed retained remainder is unavailable.");
        var current = runtime!;
        var model = new DocumentSaveRemainderViewModel(subsetResult!.OperationId, current.Remainders,
            logging.CreateLogger<DocumentSaveRemainderViewModel>(), this, current.RemainderReplacement, this,
            subsetResult.Phase == DocumentSavePhase.Aborted ? subsetResult : null);
        DocumentSaveRemainderWindow? window = null;
        try
        {
            window = new(model, logging) { Owner = owner }; remainderWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
        }
        finally
        {
            remainderResolved = model.Resolved;
            if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync();
            remainderWindow = null; subsetSecondActive = false; Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (remainderWindow is not { IsVisible: true } parent || review.Remainder.FirstOperationId != subsetResult?.OperationId)
            throw new InvalidOperationException("Remainder decision owner is unavailable.");
        var window = new DocumentSaveRemainderConfirmationWindow(review) { Owner = parent };
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), request.Token);
            if (!window.Accepted) return false;
            // Существующая проверка изменений и отмены обязательна: подтверждение сохранения не создаёт контрольную точку общего редактора.
            if (savedEditor is not null) { await savedEditor.CloseOwnedAsync(); savedEditor = null; }
            request.Token.ThrowIfCancellationRequested(); subsetSecondActive = parent.IsVisible; return subsetSecondActive;
        }
        finally { await window.CloseOwnedAsync(); }
    }

    /// <inheritdoc />
    public async Task<bool> OpenAsync(DocumentDetachedCopy copy, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        if (!IsAvailable || copyWindows.Count >= 8 || copy.FirstOperationId != subsetResult?.OperationId)
            throw new InvalidOperationException("Independent copy host is unavailable.");
        var model = new DocumentDetachedCopyViewModel(copy, logging.CreateLogger<DocumentDetachedCopyViewModel>());
        DocumentDetachedCopyWindow? window = null; bool transferred = false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            window = new(model, logging) { Owner = owner }; copyWindows.Add(window);
            var captured = window; window.Closed += (_, _) => copyWindows.Remove(captured);
            await OwnedWindowRequest.ObserveAsync(window, window.ShowReadyAsync(), request.Token);
            request.Token.ThrowIfCancellationRequested(); model.AcceptOwnership(); transferred = true; return true;
        }
        finally
        {
            if (!transferred)
            { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
        }
    }
    /// <summary>Дожидается дочерних окон, пока среда и поставщик доступны; неуспешное закрытие сохраняет соответствующего владельца для повтора.</summary>
    private async Task DrainSubsetViewsAsync()
    {
        if (pageChooser is not null) { await pageChooser.CloseOwnedAsync(); pageChooser = null; }
        if (remainderWindow is not null) { await remainderWindow.CloseOwnedAsync(); remainderWindow = null; }
        foreach (var window in copyWindows.ToArray()) await window.CloseOwnedAsync();
        if (savedEditor is not null) { await savedEditor.CloseOwnedAsync(); savedEditor = null; }
    }
}
