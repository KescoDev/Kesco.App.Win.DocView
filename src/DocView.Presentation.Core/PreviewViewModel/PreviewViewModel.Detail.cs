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
    /// <summary>View-local intent generation for optional publication correlation, never an authorization receipt.</summary>
    public long DetailGeneration { get; private set; }
    /// <summary>One current bounded source-detail frame; never substitutes for the overview's identity.</summary>
    public PageFrame? DetailFrame => !detailLifetime.IsCancellationRequested && resources?.Lease.Lifetime.IsCancellationRequested != true &&
        ReferenceEquals(detailOverview, Frame) && detailIntent == detailPublished ? detailFrame : null;
    /// <summary>Detail placement in the overview's full-page DIP geometry.</summary>
    public EditorDetailViewport? DetailViewport => DetailFrame is null ? null : detailPublished;
    /// <summary>Safe current source-detail refusal, separate from overview availability.</summary>
    public string DetailStatus => detailStatus;
    /// <summary>Current viewport details take priority over thumbnail/prefetch work.</summary>
    public bool IsDetailPending => detailIntent is not null && DetailFrame is null && detailStatus.Length == 0 && Frame is not null && !IsBusy;

    /// <summary>Pure metadata mapping; source PDF points are never inferred from a stamp bitmap grid.</summary>
    public EditorDetailViewport? CalculateDetailViewport(double width, double height, EditorViewportMetrics metrics, double x, double y)
    {
        if (Frame is not { SourceGeometry: { } source } overview || IsBusy || selectedMetadata is null) return null;
        source.Validate();
        bool pdf = source.Space == "PdfPoints";
        var native = new EditingPageGeometry(source.Width, source.Height, pdf ? 72 : null, pdf ? 72 : null,
            pdf ? EditingCoordinateSpace.PdfPoints : EditingCoordinateSpace.Pixels);
        // Geometry-only adapter to the shared crop/D4 mapper; these IDs never enter an editing owner or authorization port.
        var geometryPage = new EditingPage(Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c11"),
            Guid.Parse("44a7e970-06ef-47ac-b3b0-152dd7957c12"), source.PageIndex, native,
            new(source.QuarterTurns, false, false), native.Bounds);
        var output = geometryPage.Transform.OutputGeometry(native, native.Bounds);
        return EditorDetailGeometry.For(geometryPage, new(output, width, height, overview.Width, overview.Height, 1, 1), metrics, x, y);
    }

    /// <summary>Capacity-one coalesced intent; no IO or decode in scroll/layout callbacks.</summary>
    public void SetDetailViewport(EditorDetailViewport? viewport)
    {
        if (detailLifetime.IsCancellationRequested || detailIntent == viewport) return;
        DetailGeneration++;
        activeDetail?.Cancel(); detailIntent = viewport; detailFrame = null; detailPublished = null; detailStatus = "";
        // Detail changes do not revoke base-thumbnail demand. The serialized renderer
        // admits detail after the current finite decode without killing its shared worker.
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
                    // The overview is already visible. Let rapid page/scroll/layout input
                    // settle before another authorized SQL/read/decode cycle, rather than
                    // starting an ROI that will cancel and restart the shared native worker.
                    await Task.Delay(120, cancellation.Token);
                    if (!Current()) continue;
                    var region = new PageRenderRegion(intent.Source.X, intent.Source.Y, intent.Source.Width, intent.Source.Height);
                    using var authority = CancellationTokenSource.CreateLinkedTokenSource(detailLifetime.Token,
                        resource?.Lease.Lifetime ?? CancellationToken.None);
                    var result = await catalog.RenderBackgroundRegionAsync(context, image, page, intent.Width, intent.Height, rotation, region,
                        cancellation.Token, authority.Token);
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
