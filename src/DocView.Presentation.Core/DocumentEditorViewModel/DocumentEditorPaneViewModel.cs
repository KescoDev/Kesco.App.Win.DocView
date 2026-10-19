using System.ComponentModel;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимое время жизни одного встроенного редактора и защита перед переходом с заимствованием общего узла черновиков рабочего стола.</summary>
/// <remarks>Composition supplies acquisition, visual drain and resource release adapters. Every method is called on
/// the serialized presentation context. Entry owns its finite open command; this model observes opening/leave tasks,
/// cancels obsolete admission, and releases visuals before the shared lease. No UI object, persistence or codec enters
/// the model. External context invalidation hides the draft without discarding it; resolving that draft remains explicit.</remarks>
public sealed class DocumentEditorPaneViewModel : INotifyPropertyChanged, IContentTransitionGuard, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly Func<DocumentEditingOwnerKey, CancellationToken, Task<DocumentEditorViewModel>> acquire;
    private readonly Func<DocumentEditorViewModel, Task> drainVisual;
    private readonly Func<DocumentEditorViewModel, Task> release;
    private readonly ILogger logger;
    private CancellationTokenSource? openingCancellation;
    private Task? opening;
    private Task<bool>? leaving;
    private Task? disposal;
    private bool closed, suspended, resolving, interactionBlocked;
    private bool editorWasClosed;
    /// <summary>Текущий собственный редактор, включая конфликтующий черновик, временно скрытый из-за внешней недействительности контекста.</summary>
    public DocumentEditorViewModel? Editor { get; private set; }
    /// <summary>Зафиксированные происхождение и получаемая версия только для учёта уведомлений и завершения среды.</summary>
    public DocumentEditingOwnerKey? OpeningKey { get; private set; }
    /// <summary>Истина, пока вход или выход владеют асинхронными ресурсами; новый вход недоступен.</summary>
    public bool IsBusy => OpeningKey is not null || resolving;
    /// <summary>Допуск также учитывает собственное окно смены контекста; не предоставляет права редактирования.</summary>
    public bool CanEnterEditor => !closed && !suspended && !interactionBlocked && !IsBusy && Editor is null;
    /// <summary>Точное совпадение контекста чтения и версии; пиксели старого черновика не должны появляться под заголовком другого документа.</summary>
    public bool MatchesContext => Editor is { } editor && IsCurrent(editor.Key);
    /// <summary>Безопасные сообщения о сохранённом черновике и очистке без имён документов и путей.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Явный возврат к просмотру; отмена проверки сохраняет редактор и ресурсы.</summary>
    public AsyncUiCommand CloseCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Создаёт изначально пустую панель; получение и декодирование отложены до команды входа.</summary>
    public DocumentEditorPaneViewModel(PreviewViewModel preview,
        Func<DocumentEditingOwnerKey, CancellationToken, Task<DocumentEditorViewModel>> acquire,
        Func<DocumentEditorViewModel, Task> drainVisual, Func<DocumentEditorViewModel, Task> release, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(preview); ArgumentNullException.ThrowIfNull(acquire);
        ArgumentNullException.ThrowIfNull(drainVisual); ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(logger);
        this.preview = preview; this.acquire = acquire; this.drainVisual = drainVisual; this.release = release; this.logger = logger;
        CloseCommand = new(async (_, token) => { await PrepareNavigationAsync(token); }, logger,
            _ => !closed && !suspended && !IsBusy && Editor is not null,
            () => { Status = "Редактор не закрыт. Повторите действие после завершения обработки."; Changed(); });
        preview.PropertyChanged += PreviewChanged;
    }

    /// <summary>Допускает одно зафиксированное текущее изображение; позднее получение после перехода завершается без показа.</summary>
    public async Task OpenAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        if (closed || suspended || interactionBlocked || IsBusy) throw new InvalidOperationException("Editor pane is busy or closing.");
        if (Editor is not null)
        {
            if (Editor.Key == key && !Editor.IsClosed) return;
            if (!await PrepareNavigationAsync(token)) return;
        }
        token.ThrowIfCancellationRequested(); if (!IsCurrent(key)) throw new OperationCanceledException(token);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        openingCancellation = linked; OpeningKey = key; Status = ""; Changed();
        try { opening = OpenCoreAsync(key, linked.Token); await opening; }
        finally { openingCancellation = null; opening = null; OpeningKey = null; Changed(); }
    }

    private async Task OpenCoreAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        var editor = await acquire(key, token);
        if (closed || suspended || token.IsCancellationRequested || !IsCurrent(key))
        { await release(editor); throw new OperationCanceledException(token); }
        Editor = editor; editorWasClosed = editor.IsClosed; editor.PropertyChanged += EditorChanged; Changed();
    }

    /// <summary>Разрешает исходный редактор до очистки выделения и изображений рабочим пространством; перекрывающиеся вызовы ожидают один собственный выход.</summary>
    public Task<bool> PrepareNavigationAsync(CancellationToken token)
    {
        if (closed || suspended) return Task.FromResult(false);
        if (resolving) return leaving is { IsCompleted: false } pending ? pending.WaitAsync(token) : Task.FromResult(false);
        return leaving = LeaveOwnedAsync(token);
    }
    /// <inheritdoc />
    public Task<bool> CanLeaveAsync(ContentVariantTransition transition, CancellationToken token) =>
        transition.Context == preview.ContentContext && transition.DocumentId == preview.ContentDocumentId &&
        transition.Current == preview.SelectedVariant && transition.CurrentRevision == preview.SelectedImage
            ? PrepareNavigationAsync(token) : Task.FromResult(false);

    private async Task<bool> LeaveOwnedAsync(CancellationToken token)
    {
        resolving = true; Changed();
        try { return await LeaveAsync(token); }
        finally { resolving = false; Changed(); }
    }

    private async Task<bool> LeaveAsync(CancellationToken token)
    {
        // Открытие остаётся у команды входа. Отменяем и ожидаем её до решения, из какого опубликованного представления выходить.
        openingCancellation?.Cancel();
        if (opening is { } pending)
        {
            try { await pending; }
            catch (OperationCanceledException) { }
            catch (Exception error) { logger.LogWarning("Inline editor admission ended with {ExceptionType}", error.GetType().Name); }
        }
        token.ThrowIfCancellationRequested();
        if (Editor is not { } editor) return true;
        Changed();
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
            if (!await editor.PrepareLeaveAsync(EditingLeaveReason.Navigation, linked.Token)) return false;
            await ReleaseEditorAsync(editor); Status = ""; return true;
        }
        finally { Changed(); }
    }

    /// <summary>Останавливает вход при завершении рабочего стола до сбора общим узлом решений по всем черновикам.</summary>
    public void SetSuspended(bool value) { suspended = value; if (value) openingCancellation?.Cancel(); Changed(); }
    /// <summary>Запрещает повторный вход во время дочернего процесса смены контекста после исходной проверки черновика.</summary>
    public void SetInteractionBlocked(bool value)
    { if (interactionBlocked == value) return; interactionBlocked = value; if (value) openingCancellation?.Cancel(); Changed(); }
    /// <summary>Ожидает допущенное открытие до начала проверки завершения общего узла средой.</summary>
    public async Task DrainOpeningAsync()
    {
        if (opening is { } pending)
            try { await pending; }
            catch (OperationCanceledException) { }
            catch (Exception error) { logger.LogWarning("Inline editor admission ended with {ExceptionType}", error.GetType().Name); }
    }

    private bool IsCurrent(DocumentEditingOwnerKey key) => preview.ContentContext == key.Origin && preview.SelectedImage == key.Image && !preview.IsContentBusy;
    private void PreviewChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (OpeningKey is { } key && !IsCurrent(key)) openingCancellation?.Cancel();
        Status = Editor is not null && !MatchesContext ? "Черновик относится к прежнему изображению. Завершите работу с ним перед открытием другого редактора." : "";
        Changed();
    }
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        bool nowClosed = Editor?.IsClosed == true;
        if (editorWasClosed == nowClosed) return;
        editorWasClosed = nowClosed; Changed();
    }
    private void Changed() { PropertyChanged?.Invoke(this, new(null)); CloseCommand.NotifyCanExecuteChanged(); }
    private async Task ReleaseEditorAsync(DocumentEditorViewModel editor)
    {
        await drainVisual(editor); await release(editor);
        editor.PropertyChanged -= EditorChanged;
        if (ReferenceEquals(Editor, editor)) Editor = null;
    }

    /// <summary>Дожидается операций после общего одобрения завершения средой; обычное освобождение изменённой аренды по-прежнему отклоняет непроверенный черновик.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        closed = true; openingCancellation?.Cancel(); await CloseCommand.DisposeAsync();
        if (leaving is { } leave)
            try { await leave; }
            catch (Exception error) { logger.LogWarning("Inline editor leave ended with {ExceptionType}", error.GetType().Name); }
        await DrainOpeningAsync();
        if (Editor is { } editor) await ReleaseEditorAsync(editor);
        preview.PropertyChanged -= PreviewChanged; Changed();
    }
}
