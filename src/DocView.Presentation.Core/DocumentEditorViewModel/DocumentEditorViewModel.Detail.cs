using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Один принадлежащий представлению буфер подробного фрагмента источника; обзор и геометрия взаимодействия независимы.</summary>
public sealed partial class DocumentEditorViewModel
{
    private readonly LatestOperation detailSlot = new();
    private EditingRenderedPage? detailPage;
    private EditorDetailViewport? requestedDetail, publishedDetail;
    private long detailFilterRevision;
    private string detailError = "";
    /// <summary>Локальное поколение намерения детализации представления только для необязательной диагностики.</summary>
    public long DetailGeneration { get; private set; }
    /// <summary>Видимая ошибка текущего намерения детализации источника; обзор остаётся доступным.</summary>
    public string DetailError => detailError;
    /// <summary>Только текущий соответствующий фрагмент источника; устаревшие, закрытые и отозванные кадры не возвращаются.</summary>
    public EditingRenderedPage? CurrentRenderedDetail => CurrentRenderedPage is { } overview && detailPage is { } detail &&
        requestedDetail is not null && requestedDetail == publishedDetail && annotationViewRevision == detailFilterRevision &&
        detail.Page == overview.Page && detail.GraphRevision == overview.GraphRevision && detail.SourceRegion == requestedDetail.Source
        ? detail : null;
    /// <summary>Логическое размещение относится к геометрии полной страницы, а не ко второй системе координат наложения.</summary>
    public EditorDetailViewport? CurrentDetailViewport => CurrentRenderedDetail is null ? null : publishedDetail;

    /// <summary>Заменяет намерение детализации ёмкости один без запуска ввода-вывода в обработчике компоновки и прокрутки.</summary>
    public void SetDetailViewport(EditorDetailViewport? viewport)
    {
        if (requestedDetail == viewport) return;
        DetailGeneration++;
        detailSlot.Cancel(); requestedDetail = viewport; detailPage = null; publishedDetail = null; detailError = ""; Changed();
    }
    /// <summary>Наблюдаемый запрос очереди владельца с существующими новыми проверками полномочий и изолированной отрисовкой области интереса.</summary>
    public async Task LoadDetailAsync(EditorDetailViewport viewport, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (requestedDetail != viewport || CurrentRenderedPage is null || ActivePage is not { IsIncluded: true } page ||
            State is not { } state || IsClosed || resolving) return;
        long revision = state.Graph.Revision, filter = annotationViewRevision; var capturedView = annotationView;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, view.DraftOwner.Lifetime);
        await detailSlot.RunAsync(async ct =>
        {
            using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
            var result = await view.DraftOwner.ExecuteAsync(new RenderEditingPage(page.Id, revision, viewport.Width, viewport.Height, capturedView)
            { SourceRegion = viewport.Source }, ct);
            if (result.State is not null && !IsClosed) await ApplyAsync(new(result.StateVersion, result.State, result.Outcome == EditingRequestOutcome.Closed));
            return result;
        }, result =>
        {
            var published = view.Subscription.Current;
            if (requestedDetail != viewport || IsClosed || activePage != page.Id || annotationViewRevision != filter ||
                State?.Graph.Revision != revision || published.IsClosed || published.State.Availability != DocumentEditingAvailability.Available ||
                published.State.Graph.Revision != revision) return;
            if (result.Outcome == EditingRequestOutcome.Unchanged && result.Rendered is { } candidate &&
                candidate.Page == page.Id && candidate.GraphRevision == revision && candidate.SourceRegion == viewport.Source)
            { detailPage = candidate; publishedDetail = viewport; detailFilterRevision = filter; detailError = ""; Changed(); }
            else
            { detailError = "Не удалось загрузить детали страницы. Доступен общий вид; повторите загрузку."; Changed(); }
        }, error =>
        {
            if (requestedDetail != viewport || IsClosed || activePage != page.Id || State?.Graph.Revision != revision ||
                annotationViewRevision != filter) return;
            try { logger.LogWarning("Editor detail request failed with {ExceptionType}", error.GetType().Name); } catch { }
            detailError = "Не удалось загрузить детали страницы. Доступен общий вид; повторите загрузку."; Changed();
        }, _ => { }, linked.Token);
    }
    private void InvalidateDetail()
    { DetailGeneration++; detailSlot.Cancel(); detailPage = null; publishedDetail = null; requestedDetail = null; detailError = ""; }
}
