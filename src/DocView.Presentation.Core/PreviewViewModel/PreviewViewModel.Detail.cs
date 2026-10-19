using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    private readonly Channel<bool> detailWake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource detailLifetime = new();
    private CancellationTokenSource? activeDetail;
    private Task? detailConsumer;
    private EditorDetailViewport? detailIntent, detailPublished;
    private PageFrame? detailFrame, detailOverview;
    private string detailStatus = "";
    /// <summary>Локальное для представления поколение намерения для необязательного сопоставления публикации, не подтверждение полномочий.</summary>
    public long DetailGeneration { get; private set; }
    /// <summary>Одно текущее ограниченное детальное изображение источника; не заменяет идентичность общего вида.</summary>
    public PageFrame? DetailFrame => !detailLifetime.IsCancellationRequested && resources?.Lease.Lifetime.IsCancellationRequested != true &&
        ReferenceEquals(detailOverview, Frame) && detailIntent == detailPublished ? detailFrame : null;
    /// <summary>Размещение деталей в полной геометрии страницы общего вида в DIP.</summary>
    public EditorDetailViewport? DetailViewport => DetailFrame is null ? null : detailPublished;
    /// <summary>Безопасный текущий отказ детального просмотра источника, отдельный от доступности общего вида.</summary>
    public string DetailStatus => detailStatus;
    /// <summary>Текущие детали области просмотра приоритетнее миниатюр и предварительной загрузки.</summary>
    public bool IsDetailPending => detailIntent is not null && DetailFrame is null && detailStatus.Length == 0 && Frame is not null && !IsBusy;

    /// <summary>Чистое преобразование метаданных; исходные точки PDF не выводятся из пиксельной сетки штампа.</summary>
    public EditorDetailViewport? CalculateDetailViewport(double width, double height, EditorViewportMetrics metrics, double x, double y)
    {
        if (Frame is not { SourceGeometry: { } source } overview || IsBusy || selectedMetadata is null) return null;
        source.Validate();
        bool pdf = source.Space == "PdfPoints";
        var native = new EditingPageGeometry(source.Width, source.Height, pdf ? 72 : null, pdf ? 72 : null,
            pdf ? EditingCoordinateSpace.PdfPoints : EditingCoordinateSpace.Pixels);
        // Адаптер только геометрии к общему преобразованию обрезки и D4; эти идентификаторы не передаются владельцу правки или порту полномочий.
        var geometryPage = new EditingPage(Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c11"),
            Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c12"), source.PageIndex, native,
            new(source.QuarterTurns, false, false), native.Bounds);
        var output = geometryPage.Transform.OutputGeometry(native, native.Bounds);
        return EditorDetailGeometry.For(geometryPage, new(output, width, height, overview.Width, overview.Height, 1, 1), metrics, x, y);
    }

    /// <summary>Объединяемое намерение ёмкостью один; обработчики прокрутки и раскладки не выполняют ввод-вывод и декодирование.</summary>
    public void SetDetailViewport(EditorDetailViewport? viewport)
    {
        if (detailLifetime.IsCancellationRequested || detailIntent == viewport) return;
        DetailGeneration++;
        activeDetail?.Cancel(); detailIntent = viewport; detailFrame = null; detailPublished = null; detailStatus = "";
        // Изменения детализации не отменяют запрос базовых миниатюр. Последовательное средство отрисовки
        // принимает детализацию после текущего конечного декодирования без уничтожения общего обработчика.
        PropertyChanged?.Invoke(this, new(nameof(DetailFrame)));
        if (viewport is null) return;
        detailConsumer ??= ConsumeDetailsAsync(); detailWake.Writer.TryWrite(true);
    }
    private void InvalidatePreviewDetail()
    {
        DetailGeneration++;
        activeDetail?.Cancel(); detailIntent = detailPublished = null; detailFrame = detailOverview = null; detailStatus = "";
    }
    private async Task ConsumeDetailsAsync()
    {
        try
        {
            await foreach (var _ in detailWake.Reader.ReadAllAsync(detailLifetime.Token))
            {
                if (detailIntent is not { } intent || Frame is not { } overview || content is not { } catalog ||
                    folder is not { } context || selectedMetadata is not { } image || IsBusy) continue;
                int page = PageIndex, rotation = QuarterTurns; var resource = resources;
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(detailLifetime.Token,
                    resource?.Lease.Lifetime ?? CancellationToken.None);
                activeDetail = cancellation;
                try
                {
                    using var panelRoute = DatabaseActivity.RoutePanel(this, "Content");
                    // Обзор уже виден. Даём быстрым изменениям страницы, прокрутки и компоновки
                    // завершиться до нового цикла SQL, чтения и декодирования с проверкой доступа, вместо
                    // запуска области интереса, которая отменит и перезапустит общий неуправляемый обработчик.
                    await Task.Delay(120, cancellation.Token);
                    if (!Current()) continue;
                    var region = new PageRenderRegion(intent.Source.X, intent.Source.Y, intent.Source.Width, intent.Source.Height);
                    var result = await catalog.RenderRegionAsync(context, image, page, intent.Width, intent.Height, rotation, region, cancellation.Token);
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (overview.SourceEvidence is { } original && result.SourceEvidence != original)
                        throw new DocumentContentException("Исходное изображение изменилось. Обновите документ.");
                    if (Current()) { detailFrame = result; detailOverview = overview; detailPublished = intent; detailStatus = ""; }
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                catch (Exception) { if (Current()) detailStatus = "Не удалось загрузить исходные детали. Доступен общий вид страницы."; }
                finally { activeDetail = null; PropertyChanged?.Invoke(this, new(nameof(DetailFrame))); }
                bool Current() => !detailLifetime.IsCancellationRequested && !cancellation.IsCancellationRequested &&
                    detailIntent == intent && ReferenceEquals(Frame, overview) && folder == context && selectedMetadata == image &&
                    PageIndex == page && QuarterTurns == rotation && !IsBusy && ReferenceEquals(resources, resource);
            }
        }
        catch (OperationCanceledException) when (detailLifetime.IsCancellationRequested) { }
    }
    private async Task CloseDetailsAsync()
    {
        detailLifetime.Cancel(); activeDetail?.Cancel(); detailWake.Writer.TryComplete();
        if (detailConsumer is not null) await detailConsumer;
        InvalidatePreviewDetail();
    }
}
