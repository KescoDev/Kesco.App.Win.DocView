using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Ограниченный просмотр черновика в пределах окна; владение собственными ресурсами и источником остаётся у редактора Application.</summary>
public sealed partial class DocumentEditorViewModel
{
    private readonly LatestOperation renderSlot = new();
    private EditingRenderedPage? renderedPage;
    private bool rendering;
    private string renderError = "";

    /// <summary>Заимствованные неизменяемые ограниченные пиксели активной включённой страницы или null после недействительности из-за выбора, изменения, доступа или закрытия.</summary>
    /// <remarks>Managed frame ownership belongs to this view until replacement. A late publication is checked against
    /// the owner's current immutable state even before asynchronous metadata projection reaches this view. This is
    /// neither the original full-resolution page nor serialized output. WPF/Avalonia owns only its display copy.</remarks>
    public PageFrame? Frame => CurrentRenderedPage?.Frame;
    /// <summary>Обрезка и ориентация собственного механизма и постоянный идентификатор черновика, связанные с отображаемым буфером.</summary>
    public EditingRenderedPage? CurrentRenderedPage
    {
        get
        {
            if (renderedPage is not { } candidate || IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested ||
                activePage != candidate.Page || State?.Graph.Revision != candidate.GraphRevision) return null;
            var published = view.Subscription.Current;
            return published.IsClosed || published.State.Availability != DocumentEditingAvailability.Available ||
                published.State.Graph.Revision != candidate.GraphRevision ? null : candidate;
        }
    }
    /// <summary>Одно активное запрошенное представление; физические команды используют собственные наблюдаемые задачи и допускают отмену.</summary>
    public bool IsRendering => rendering;
    /// <summary>Безопасный отказ или ошибка отрисовки; исходные пути, текст исключения собственного механизма и содержимое файлов никогда не попадают в это состояние.</summary>
    public string RenderError => renderError;

    /// <summary>Запрашивает только активную включённую страницу в ограниченных размерах отображения, а не все страницы документа.</summary>
    /// <remarks>View calls and awaits this on its serialized presentation context when its active viewport needs
    /// pixels. One latest-operation slot cancels obsolete selection/size requests; the shared queue rechecks exact
    /// graph revision and authority before/after the isolated native render. Publication rejects later edits/close
    /// from another view without relying on notification timing. Caller cancellation, view lifetime and owner
    /// lifetime are linked; Application supplies a finite dependency deadline. No auto fire-and-forget reloads,
    /// native calls, database access, Dispatcher or cache policy live in this ViewModel.</remarks>
    public async Task LoadActivePageAsync(int maxWidth, int maxHeight, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (maxWidth is < 1 or > PageProtocol.MaxDimension || maxHeight is < 1 or > PageProtocol.MaxDimension)
            throw new ArgumentOutOfRangeException(nameof(maxWidth));
        if (IsClosed || resolving || projecting || ActivePage is not { IsIncluded: true } page || State is not { Availability: DocumentEditingAvailability.Available } state)
        { InvalidateRenderedPage(); Changed(); return; }
        long revision = state.Graph.Revision;
        long filterRevision = annotationViewRevision; var capturedView = annotationView;
        // Сохраняем всё ещё разрешённый обзор, пока ожидается другое разрешение изображения.
        renderSlot.Cancel(); renderError = ""; Changed();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime);
        await renderSlot.RunAsync(async ct =>
        {
            using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
            var result = await view.DraftOwner.ExecuteAsync(new RenderEditingPage(page.Id, revision, maxWidth, maxHeight, capturedView), ct);
            if (result.State is not null && !IsClosed)
                await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
            return result;
        }, result =>
        {
            var published = view.Subscription.Current;
            if (IsClosed || annotationViewRevision != filterRevision || activePage != page.Id || State?.Graph.Revision != revision || published.IsClosed ||
                published.State.Availability != DocumentEditingAvailability.Available || published.State.Graph.Revision != revision) return;
            if (result.Rendered is { } candidate && result.Outcome == EditingRequestOutcome.Unchanged &&
                candidate.Page == page.Id && candidate.GraphRevision == revision)
                renderedPage = candidate;
            else renderError = result.Error ?? result.Outcome switch
            {
                EditingRequestOutcome.Busy => "Очередь просмотра заполнена. Повторите загрузку страницы.",
                EditingRequestOutcome.StateChanged => "Страница изменена. Повторите загрузку текущего состояния.",
                EditingRequestOutcome.TimedOut => "Время загрузки страницы истекло. Черновик сохранён.",
                EditingRequestOutcome.Cancelled => "Загрузка страницы отменена.",
                _ => "Не удалось отобразить страницу. Черновик сохранён."
            };
            Changed();
        }, error =>
        {
            try { logger.LogWarning("Editor page request failed with {ExceptionType}", error.GetType().Name); } catch { }
            renderError = "Не удалось загрузить страницу. Черновик сохранён."; Changed();
        },
            value => { rendering = value; Changed(); }, linked.Token);
    }

    /// <summary>Немедленно делает принадлежащую модели работу отображения недействительной; неизменяемые исходные артефакты и общие черновик и история сохраняются.</summary>
    private void InvalidateRenderedPage()
    { renderSlot.Cancel(); renderedPage = null; renderError = ""; InvalidateDetail(); }
}
