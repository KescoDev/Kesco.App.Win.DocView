using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Исходный единичный LogPrint и подготовка растра точных готовых отредактированных страниц, а не исходных архивных байтов.</summary>
/// <remarks>Captured pages already contain order/crop/rotation/authored layers. Independent Print rights repeat
/// before preview, audit and every rendered page. No Download audit/mark, driver guess or automatic resubmission.
/// Delivery owns render borrows until actual adapter completion; parent close must drain before disposing capture.</remarks>
public sealed class EditorPrintPreparation(EditorOutputFactsOwner capture, IEditingArtifactRenderer renderer,
    IPrintBusinessAudit audit, IPrinterCatalog printers, string machine, bool submissionEnabled,
    ILogger? logger = null) : IPrintPreparation, IAsyncDisposable
{
    private readonly ILogger log = logger ?? NullLogger.Instance;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<Guid> attempted = [];
    private int borrows; private volatile bool closing;
    /// <summary>Точный порядок подготовленных страниц и исходные архивные идентификаторы только для аудита.</summary>
    public OutputSelection Selection => capture.Selection;
    private bool Matches(PrintRequest request) => !closing && request is not null && request.Form is null &&
        request.ActorId == capture.Source.Baseline.Properties.ActorId && capture.Matches(request.Selection) &&
        Selection.Transport == OutputTransport.Print;
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token) =>
        Matches(request) ? capture.ReadFactsAsync(token) : ValueTask.FromResult(OutputFactsReadResult.Unavailable());
    private async Task RequireAsync(PrintRequest request, CancellationToken token)
    {
        if (!Matches(request) || !request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        _ = FinishedLocalDeliveryArtifacts.RequireReview(request.Selection, await ReadFactsAsync(request, token).ConfigureAwait(false), true, token);
    }
    /// <inheritdoc />
    public async ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token)
    {
        if (request is null) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var scope = DiagnosticOperationScope.Begin(log, request.IntentId);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        try
        {
            if (!submissionEnabled || string.IsNullOrWhiteSpace(machine)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            if (attempted.Contains(request.IntentId)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (attempted.Count >= 128) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            if (!(await printers.ListAsync(deadline.Token).ConfigureAwait(false)).Contains(request.Printer, StringComparer.Ordinal))
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            foreach (var page in Pages)
            {
                var surface = await printers.ReadSurfaceAsync(request.Printer, Orientation(request, page), deadline.Token).ConfigureAwait(false);
                if (!surface.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                _ = Dimensions(page, surface.DpiX, surface.DpiY);
            }
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            attempted.Add(request.IntentId); // До исходного аудита с побочными эффектами: потерянный ответ не может повторить этот INSERT.
            int id = await audit.CreateAsync(capture.Source.Baseline.Image.ImageId, machine, request.Printer, request.Selection.RawReason, deadline.Token).ConfigureAwait(false);
            if (id <= 0) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            try { NativeOutputDiagnosticEvents.PrintAudit(log, request.IntentId, Selection.Items[0].CapturedFacts.ItemId, id); } catch { }
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            borrows++; return new Prepared(this, request);
        }
        catch (Exception error) { Failure(request.IntentId, NativeOutputDiagnosticStep.PrintPrepare, error); throw; }
        finally { gate.Release(); }
    }
    private ImmutableArray<EditingPage> Pages => Selection.Items[0].Editing!.Pages;
    /// <inheritdoc />
    public async ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            await RequireAsync(request, token).ConfigureAwait(false);
            int index = Array.FindIndex(Pages.ToArray(), page => page.Id == pageId);
            if (index < 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            var surface = await printers.ReadSurfaceAsync(request.Printer, Orientation(request, Pages[index]), token).ConfigureAwait(false);
            if (!surface.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return RasterPrintPreview.Create(request, surface, await RenderAsync(request, index, 72, 72, token).ConfigureAwait(false), token);
        }
        finally { gate.Release(); }
    }
    private async ValueTask<PrintRasterPage> RenderAsync(PrintRequest request, int index, int dpiX, int dpiY, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        if (index < 0 || index >= Pages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var page = Pages[index]; var dimensions = Dimensions(page, dpiX, dpiY);
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        var notes = new EditingAnnotationView(!request.ShowAnnotations ? EditingAnnotationViewMode.Hidden : request.AnnotationGroups.IsEmpty
            ? EditingAnnotationViewMode.All : EditingAnnotationViewMode.SelectedGroups, Groups: request.AnnotationGroups.ToImmutableHashSet(StringComparer.Ordinal));
        var frame = await renderer.RenderAsync(capture.Artifact, page, null, notes, dimensions.Width, dimensions.Height, deadline.Token).ConfigureAwait(false);
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        return new(page.Id, frame, geometry.Width / geometry.DpiX!.Value * 25.4, geometry.Height / geometry.DpiY!.Value * 25.4);
    }
    private static (int Width, int Height) Dimensions(EditingPage page, int dpiX, int dpiY)
    {
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (dpiX is < 72 or > 2400 || dpiY is < 72 or > 2400 || geometry.DpiX is not { } x || geometry.DpiY is not { } y)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        double width = Math.Ceiling(geometry.Width / x * dpiX), height = Math.Ceiling(geometry.Height / y * dpiY);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension || width * height > PageProtocol.MaxPixels)
            throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        return ((int)width, (int)height);
    }
    private static PrintOrientation Orientation(PrintRequest request, EditingPage page)
    {
        if (request.Orientation != PrintOrientation.Auto) return request.Orientation;
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (geometry.DpiX is not { } x || geometry.DpiY is not { } y) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return geometry.Width / x > geometry.Height / y ? PrintOrientation.Landscape : PrintOrientation.Portrait;
    }
    private sealed class Prepared(EditorPrintPreparation owner, PrintRequest request) : IPreparedRasterPrint
    {
        private bool released;
        public PrintRequest Request => request;
        public ImmutableArray<Guid> OrderedPageIds { get; } = owner.Pages.Select(page => page.Id).ToImmutableArray();
        public async ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token)
        {
            if (!await owner.gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
            try { if (released) throw new DeliveryRefusalException(DeliveryIssue.Unavailable); return await owner.RenderAsync(request, index, dpiX, dpiY, token).ConfigureAwait(false); }
            catch (Exception error) { owner.Failure(request.IntentId, NativeOutputDiagnosticStep.PrintRender, error); throw; }
            finally { owner.gate.Release(); }
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        { await owner.gate.WaitAsync(token).ConfigureAwait(false); try { if (!released) { released = true; owner.borrows--; } } finally { owner.gate.Release(); } }
    }
    /// <summary>Отклоняет освобождение до окончания доставки; затем дожидается освобождения того же зафиксированного готового артефакта.</summary>
    public async ValueTask DisposeAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1)); await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        { if (borrows != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); closing = true; await capture.DisposeAsync().ConfigureAwait(false); }
        finally { gate.Release(); }
    }
    private void Failure(Guid id, NativeOutputDiagnosticStep stage, Exception error)
    { try { NativeOutputDiagnosticEvents.Failed(log, id, stage, error.GetType().Name, error); } catch { } }
}
