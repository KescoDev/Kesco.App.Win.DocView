using System.Windows;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Подключение приложения и ограниченный допуск представлений редактора; переносимый владелец сохраняет все решения о черновиках.</summary>
internal sealed partial class DocumentEditingRuntime
{
    private readonly Dictionary<DocumentEditingOwnerKey, DocumentEditorWindow> windows = [];
    private readonly Dictionary<DocumentEditingOwnerKey, Task> opening = [];
    private DocumentEditingHostService? host;
    private Window? applicationOwner;
    private Func<SelectedImageFileObserver?>? fileObserver;
    private bool reviewingShutdown;
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeSaveAs;
    private Func<Window, DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave;
    /// <summary>Связывает реальный маршрут фрагмента и SavePart без замены обычного контракта SaveAs.</summary>
    internal void ConfigureNativeSelectionSave(Func<Window, DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task> save) => nativeSelectionSave = save;
    /// <summary>Типизированная передача представлению; оно фиксирует метаданные до собственного выбора и сохраняет срок отмены и закрытия.</summary>
    internal Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocumentSaveSelection, CancellationToken, Task>? CreateSelectionSaveAction(Window owner) =>
        nativeSelectionSave is null ? null : (editor, capture, selection, token) => nativeSelectionSave(owner, editor, capture, selection, token);
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeDownload;
    private Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task>? nativeEditorMail, nativeEditorPrint;
    /// <summary>Связывает неизменных потребителей отредактированного Email/Print без изменения решений о правках черновика и владения редактором.</summary>
    internal void ConfigureNativeEditorMail(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> mail) => nativeEditorMail = mail;
    internal void ConfigureNativeEditorPrint(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> print) => nativeEditorPrint = print;
    /// <summary>Связывает зафиксированный вывод текущего редактора с независимыми реальными полномочиями Download и аудитом.</summary>
    internal void ConfigureNativeDownload(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> download) => nativeDownload = download;
    /// <summary>Подключает реальный SaveAs к существующим общему черновику и поставщику; замена на месте является отдельной возможностью.</summary>
    internal void ConfigureNativeSaveAs(Func<Window, DocumentEditorViewModel, bool, CancellationToken, Task> save) => nativeSaveAs = save;
    internal event EventHandler? ViewsChanged;
    /// <summary>Ограниченные зафиксированные источники подписок уведомлений; текущего доступа не дают.</summary>
    internal IEnumerable<DocumentEditingOwnerKey> ViewKeys => windows.Keys.Concat(opening.Keys).Concat(embedded.Keys.Select(model => model.Key))
        .Concat(panes.Select(pane => pane.OpeningKey).OfType<DocumentEditingOwnerKey>()).Distinct();

    /// <summary>Регистрирует заимствованный контекст приложения без запуска редактора до установки синхронизации Dispatcher.</summary>
    internal void ConfigureDesktop(Window owner, Func<SelectedImageFileObserver?> fileObserver)
    { applicationOwner = owner; this.fileObserver = fileObserver; }
    /// <summary>Каждой поверхности только для чтения принадлежит отдельный переносимый вход; открытые окна редактора принадлежат среде.</summary>
    internal DocumentEditorEntryViewModel CreateEntry(PreviewViewModel preview, Window owner) =>
        new(preview, (key, token) => OpenAsync(key, owner, token), logging.CreateLogger<DocumentEditorEntryViewModel>());
    /// <summary>Кнопки подписи просмотра обращаются к тому же общему владельцу, не обходя черновик другого окна.</summary>
    internal ISignatureDocumentPreparation CreateSignaturePreparation(PreviewViewModel preview) =>
        new EditorAwareSignaturePreparation(preview, PrepareScopeSignatureAsync);
    private Task<EditingHostDecision> PrepareScopeSignatureAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed || opening.Keys.Concat(panes.Select(pane => pane.OpeningKey).OfType<DocumentEditingOwnerKey>()).Any(key => key.Image.DocumentId == scope.DocumentId &&
            (scope.ImageId is null || key.Image.ImageId == scope.ImageId)))
            return Task.FromResult(new EditingHostDecision(false, "Сначала завершите открытие или закрытие редактора."));
        return host is null ? Task.FromResult(new EditingHostDecision(true)) : host.PrepareScopeSignatureAsync(scope, token);
    }
    private void VerifyDesktop()
    {
        if (applicationOwner is null) throw new InvalidOperationException("Editor desktop is not configured.");
        applicationOwner.Dispatcher.VerifyAccess();
    }
    private DocumentEditingHostService Host
    {
        get
        {
            VerifyDesktop();
            if (SynchronizationContext.Current is not DispatcherSynchronizationContext)
                throw new InvalidOperationException("Editor host requires the running desktop context.");
            return host ??= new(Owners, new EditingDraftInteraction(applicationOwner!.Dispatcher,
                review => review.Key is { } key && windows.GetValueOrDefault(key) is { IsVisible: true } editor ? editor : applicationOwner),
                logging.CreateLogger<DocumentEditingHostService>());
        }
    }
    /// <summary>Открывает точное зафиксированное изображение без дубликатов и без заимствования другого источника и версии.</summary>
    /// <remarks>Caller owns the finite open task. Repeated requests join a runtime-owned admitted opening;
    /// cancelling a joining caller does not orphan the original task. At most8 openings/windows are admitted.
    /// Native copy/access work belongs to the host/provider, and readonly navigation remains independent.</remarks>
    internal async Task OpenAsync(DocumentEditingOwnerKey key, Window owner, CancellationToken token)
    {
        VerifyDesktop(); token.ThrowIfCancellationRequested();
        if (reviewingShutdown || disposed) throw new InvalidOperationException("Editor runtime is closing.");
        if (windows.TryGetValue(key, out var displayed))
        {
            if (!displayed.ViewModel.IsClosed) { Activate(displayed); return; }
            await displayed.CloseOwnedAsync();
        }
        if (opening.TryGetValue(key, out var pending))
        { await pending.WaitAsync(token); if (windows.TryGetValue(key, out displayed)) Activate(displayed); return; }
        if (LocalWindowCount60 + windows.Count + opening.Count + embedded.Count + panes.Count(pane => pane.OpeningKey is not null) >= DocumentEditingOwnerRegistry.MaximumOwners)
            throw new DocumentContentException("Достигнут предел открытых редакторов.");
        var operation = OpenCoreAsync(key, owner, token); opening.Add(key, operation); ViewsChanged?.Invoke(this, EventArgs.Empty);
        try { await operation; }
        finally { opening.Remove(key); ViewsChanged?.Invoke(this, EventArgs.Empty); }
    }
    private async Task OpenCoreAsync(DocumentEditingOwnerKey key, Window owner, CancellationToken token)
    {
        var lease = await Host.AcquireAsync(key, token); DocumentEditorViewModel? model = null;
        DocumentEditorWindow? window = null;
        SelectedImageFileObserver? observer = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (reviewingShutdown) throw new OperationCanceledException(token);
            model = new(lease, logging.CreateLogger<DocumentEditorViewModel>()); observer = fileObserver?.Invoke();
            // Дочернее окно только для чтения может закрыться, пока этот независимый зафиксированный черновик ещё открыт.
            // Владение приложением не позволяет WPF принудительно закрыть изменённый редактор вместе с этим дочерним окном только для чтения.
            window = CreateOwnedEditorWindow60(model, observer);
            windows.Add(key, window);
            window.Closed += (_, _) => { windows.Remove(key); ViewsChanged?.Invoke(this, EventArgs.Empty); };
            window.Show(); ViewsChanged?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            windows.Remove(key);
            if (window is not null) await window.AbortOpeningAsync();
            else
            {
                if (observer is not null) await observer.DisposeAsync();
                if (model is not null) await model.DisposeAsync(); else await lease.DisposeAsync();
            }
            throw;
        }
    }
    private static void Activate(Window window)
    { if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }

    /// <summary>Проверяет все общие черновики до завершения основного окна; Cancel восстанавливает редактируемые окна и ресурсы.</summary>
    internal async Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token)
    {
        VerifyDesktop(); if (reviewingShutdown) return new(false, "Закрытие редакторов уже выполняется.");
        reviewingShutdown = true; bool approved = false;
        try
        {
            foreach (var pane in panes) pane.SetSuspended(true);
            await Task.WhenAll(panes.Select(pane => pane.DrainOpeningAsync()));
            try { await Task.WhenAll(opening.Values.Concat(localOpening60.Values).ToArray()).WaitAsync(token); }
            catch (Exception failure) when (!token.IsCancellationRequested)
            { logging.CreateLogger<DocumentEditingRuntime>().LogWarning("Editor opening ended during shutdown with {ExceptionType}", failure.GetType().Name); }
            token.ThrowIfCancellationRequested();
            foreach (var window in windows.Values) window.IsEnabled = false;
            foreach (var window in localWindows60.Values) window.IsEnabled = false;
            foreach (var window in localWindows60.Values.ToArray())
                if (!await window.ViewModel.PrepareLeaveAsync(EditingLeaveReason.WindowClose, token))
                    return new(false, "Закрытие редактора файла отменено.");
            var decision = host is null ? new EditingHostDecision(true) : await host.PrepareShutdownAsync(token);
            if (!decision.Allowed) return decision;
            foreach (var window in windows.Values.ToArray()) await window.CloseOwnedAsync();
            foreach (var window in localWindows60.Values.ToArray()) await window.CloseOwnedAsync();
            approved = true;
            return decision;
        }
        finally
        {
            // Принятое завершение сохраняет запрет приёма, пока главное окно освобождает другие ещё видимые дочерние окна.
            if (!approved) { reviewingShutdown = false; foreach (var pane in panes) pane.SetSuspended(false); foreach (var window in windows.Values.Concat(localWindows60.Values)) window.IsEnabled = true; }
        }
    }

    /// <summary>Существующая корневая очередь уведомлений вызывает последовательно; уведомления аннулируют состояние, но не разрешают черновик.</summary>
    internal async Task ReconcileAsync(NotificationBatch batch, CancellationToken token)
    {
        VerifyDesktop(); if (reviewingShutdown || disposed) return;
        foreach (var model in windows.Values.Select(window => window.ViewModel).Concat(embedded.Keys).ToArray())
        {
            var key = model.Key;
            var dependencies = DocumentNotificationDependencies.For(key.Origin, key.Image.DocumentId);
            if (batch.RequiresReconciliation || batch.Notifications.Any(value => value.DocumentId == 0 || dependencies.Contains(value.DocumentId)))
                await model.RevalidateAsync(token, refreshThumbnails: batch.RequiresReconciliation ||
                    batch.Notifications.Any(value => value.Kind == DatabaseNotificationKind.Document &&
                        (value.DocumentId == 0 || dependencies.Contains(value.DocumentId))));
        }
    }
}
