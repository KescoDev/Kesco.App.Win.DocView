using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Одно зафиксированное реальное архивное изображение с независимыми правами Print и исходным единичным LogPrint.</summary>
/// <remarks>The window owns the immutable source lease. Prepared deliveries borrow it until awaited driver
/// completion; close must drain DeliveryCoordinator before disposal. No Download audit, source modification,
/// full-page cache, fabricated printer/job or automatic print retry. Each read/render has a finite deadline.
/// Current checks do not claim a server lock against external legacy changes.</remarks>
public sealed class ArchivePrintPreparation : IPrintPreparation, IAsyncDisposable
{
    private readonly IEditingArtifactRenderer renderer;
    private readonly IEditingArtifactCacheValidator validator;
    private readonly IDocumentContentReader content;
    private readonly DocumentPropertyService properties;
    private readonly DocumentReleaseAdmission admission;
    private readonly DocumentReadContext origin;
    private readonly DocumentImageMetadata image;
    private readonly DocumentPropertySnapshot baseline;
    private readonly IEditingArtifactLease lease;
    private readonly IPrintBusinessAudit audit;
    private readonly IPrinterCatalog printers;
    private readonly int actor;
    private readonly string machine;
    private readonly bool enabled;
    private readonly ILogger logger;
    private readonly Guid captureId = Guid.NewGuid();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<Guid> attempted = [];
    private int borrows;
    private bool closed;

    private ArchivePrintPreparation(IEditingArtifactRenderer renderer, IEditingArtifactCacheValidator validator, IDocumentContentReader content,
        DocumentPropertyService properties, DocumentReleaseAdmission admission, DocumentReadContext origin,
        DocumentImageMetadata image, DocumentPropertySnapshot baseline, IEditingArtifactLease lease,
        IPrintBusinessAudit audit, IPrinterCatalog printers, int actor, string machine, bool enabled, int? main, ILogger logger)
    {
        this.renderer = renderer; this.validator = validator; this.content = content; this.properties = properties; this.admission = admission;
        this.origin = origin; this.image = image; this.baseline = baseline; this.lease = lease;
        this.audit = audit; this.printers = printers; this.actor = actor; this.machine = machine; this.enabled = enabled;
        this.logger = logger;
        var pages = lease.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), lease.Id, index,
            geometry, new(0), geometry.Bounds)).ToImmutableArray();
        var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(image.DocumentId, image.ImageId),
            Guid.NewGuid(), 0, true, new(false, false, true), new(false, false, true));
        Selection = new(OutputTransport.Print, "", [new(facts, true,
            new(baseline.Values.Name, null, true, LocalImageDiskOutput.AutomaticName(baseline.Values.Name), main == image.ImageId, 0, image.Format.ToLowerInvariant()),
            OutputContentKind.Paged, new(0, pages, lease.PreferredOutput, false, false, false, false),
            [new(lease.Id, pages.Length)], OutputPageChoice.All, [])]);
    }

    /// <summary>Точный неизменный перечень страниц до открытия окна настроек; не транспортные полномочия.</summary>
    public OutputSelection Selection { get; }

    /// <summary>Читает текущее реальное изображение и передаёт удерживаемый источник владельцу; ошибка очищает только это удержание.</summary>
    public static async Task<ArchivePrintPreparation> OpenAsync(IEditingArtifactProvider provider,
        IEditingArtifactRenderer renderer, IEditingArtifactCacheValidator validator,
        IDocumentContentReader content, DocumentPropertyService properties, DocumentReleaseAdmission admission,
        DocumentReadContext origin, DocumentImageMetadata image, IPrintBusinessAudit audit, IPrinterCatalog printers,
        int actor, string machine, bool submissionEnabled, CancellationToken token, ILogger<ArchivePrintPreparation>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(provider); ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(renderer); ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(properties); ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(image); ArgumentNullException.ThrowIfNull(audit); ArgumentNullException.ThrowIfNull(printers);
        if (origin is null or SimulatorDocumentContext || actor <= 0 || string.IsNullOrWhiteSpace(machine))
            throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var before = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
        var current = await content.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
        var after = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
        var rights = await admission.ReadRightsAsync(image.DocumentId, deadline.Token).ConfigureAwait(false);
        if (before is null || after is null || after.ActorId != actor || !before.HasSameRevision(after) ||
            current is null || current.Images.SingleOrDefault(value => value.ImageId == image.ImageId) != image ||
            !rights.Succeeded || !rights.Value!.CanPrint) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var held = await provider.OpenSourceAsync(new(origin, image, after), deadline.Token).ConfigureAwait(false);
        try
        {
            if (held.Bytes != image.Bytes || held.NativePages.Length != image.Pages)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            deadline.Token.ThrowIfCancellationRequested();
            var final = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
            if (final is null || !after.HasSameRevision(final) || !await validator.IsCacheSourceCurrentAsync(held, deadline.Token).ConfigureAwait(false))
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return new(renderer, validator, content, properties, admission, origin, image, after, held, audit, printers,
                actor, machine, submissionEnabled, current.MainImageId, logger ?? NullLogger<ArchivePrintPreparation>.Instance);
        }
        catch { await held.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private bool Matches(PrintRequest request) => !closed && request is not null && request.ActorId == actor &&
        request.Form is null && request.Selection is { Transport: OutputTransport.Print } selection &&
        selection.Items.Length == 1 && ReferenceEquals(selection.Items[0], Selection.Items[0]);

    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token)
    {
        if (!Matches(request)) return OutputFactsReadResult.Unavailable();
        using var correlation = DiagnosticOperationScope.Begin(logger, request.IntentId);
        Stage(request.IntentId, NativeOutputDiagnosticStep.CurrentFacts);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            var current = await content.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
            var fresh = await properties.ReadAsync(origin, image.DocumentId, deadline.Token).ConfigureAwait(false);
            var rights = await admission.ReadRightsAsync(image.DocumentId, deadline.Token).ConfigureAwait(false);
            if (!rights.Succeeded || fresh is null || fresh.ActorId != actor) return OutputFactsReadResult.Unavailable();
            bool available = baseline.HasSameRevision(fresh) && current?.Images.SingleOrDefault(value => value.ImageId == image.ImageId) == image &&
                await validator.IsCacheSourceCurrentAsync(lease, deadline.Token).ConfigureAwait(false);
            return OutputFactsReadResult.Completed([Selection.Items[0].CapturedFacts with
            { Available = available, Rights = new(rights.Value!.CanDownload, rights.Value.CanEmail, rights.Value.CanPrint) }]);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return OutputFactsReadResult.TimedOut(); }
        catch (Exception error)
        { Failure(request.IntentId, NativeOutputDiagnosticStep.CurrentFacts, error); return OutputFactsReadResult.Unavailable(); }
    }

    private async Task RequireAsync(PrintRequest request, CancellationToken token)
    {
        if (!Matches(request) || !request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var review = OutputPlanReview.Review(request.Selection, await ReadFactsAsync(request, token).ConfigureAwait(false), token);
        if (review.Issue != OutputPlanIssue.PrintContractRequired)
            throw new DeliveryRefusalException(review.Issue is OutputPlanIssue.MixedRights or OutputPlanIssue.TransportDenied
                ? DeliveryIssue.Denied : review.Issue == OutputPlanIssue.SourceChanged ? DeliveryIssue.SourceChanged : DeliveryIssue.Unavailable);
    }

    /// <inheritdoc />
    public async ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, request.IntentId);
        Stage(request.IntentId, NativeOutputDiagnosticStep.PrintPrepare);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        try
        {
            if (!enabled) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            if (attempted.Contains(request.IntentId)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (attempted.Count >= 128) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var queues = await printers.ListAsync(deadline.Token).ConfigureAwait(false);
            if (!queues.Contains(request.Printer, StringComparer.Ordinal)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            foreach (var page in Selection.Items[0].Editing!.Pages)
            {
                var surface = await printers.ReadSurfaceAsync(request.Printer, Orientation(request, page), deadline.Token).ConfigureAwait(false);
                RequireRenderBudget(page, surface.DpiX, surface.DpiY);
            }
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            // Record before the original audit call: a lost audit reply never authorizes another INSERT.
            attempted.Add(request.IntentId);
            Stage(request.IntentId, NativeOutputDiagnosticStep.ReleaseAudit);
            int auditId = await audit.CreateAsync(image.ImageId, machine, request.Printer, request.Selection.RawReason, deadline.Token).ConfigureAwait(false);
            if (auditId <= 0) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            try { NativeOutputDiagnosticEvents.PrintAudit(logger, request.IntentId, Selection.Items[0].CapturedFacts.ItemId, auditId); } catch { }
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            borrows++; return new Prepared(this, request, auditId);
        }
        catch (Exception error) { Failure(request.IntentId, NativeOutputDiagnosticStep.PrintPrepare, error); throw; }
        finally { gate.Release(); }
    }

    /// <inheritdoc />
    public async ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, request.IntentId);
        Stage(request.IntentId, NativeOutputDiagnosticStep.PrintPreview);
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            await RequireAsync(request, token).ConfigureAwait(false);
            int index = Array.FindIndex(Selection.Items[0].Editing!.Pages.ToArray(), page => page.Id == pageId);
            if (index < 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            var orientation = Orientation(request, Selection.Items[0].Editing!.Pages[index]);
            var surface = await printers.ReadSurfaceAsync(request.Printer, orientation, token).ConfigureAwait(false);
            var page = await RenderCoreAsync(request, index, 72, 72, token, preview: true).ConfigureAwait(false);
            return RasterPrintPreview.Create(request, surface, page, token);
        }
        catch (Exception error) { Failure(request.IntentId, NativeOutputDiagnosticStep.PrintPreview, error); throw; }
        finally { gate.Release(); }
    }

    private async ValueTask<PrintRasterPage> RenderCoreAsync(PrintRequest request, int index, int dpiX, int dpiY, CancellationToken token, bool preview = false)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, request.IntentId);
        Stage(request.IntentId, NativeOutputDiagnosticStep.PrintRender);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        var pages = Selection.Items[0].Editing!.Pages;
        if (index < 0 || index >= pages.Length || dpiX is < 72 or > 2400 || dpiY is < 72 or > 2400)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var page = pages[index]; var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (geometry.DpiX is not { } x || geometry.DpiY is not { } y) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        double widthMm = geometry.Width / x * 25.4, heightMm = geometry.Height / y * 25.4;
        var (width, height) = RenderDimensions(page, dpiX, dpiY);
        if (!preview) RequireRenderBudget(page, dpiX, dpiY);
        var view = new EditingAnnotationView(!request.ShowAnnotations ? EditingAnnotationViewMode.Hidden : request.AnnotationGroups.IsEmpty
            ? EditingAnnotationViewMode.All : EditingAnnotationViewMode.SelectedGroups, Groups: request.AnnotationGroups.ToImmutableHashSet(StringComparer.Ordinal));
        var frame = await renderer.RenderAsync(lease, page, null, view, Math.Clamp(width, 1, PageProtocol.MaxDimension),
            Math.Clamp(height, 1, PageProtocol.MaxDimension), deadline.Token).ConfigureAwait(false);
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        return new(page.Id, frame, widthMm, heightMm);
    }

    private static PrintOrientation Orientation(PrintRequest request, EditingPage page)
    {
        if (request.Orientation != PrintOrientation.Auto) return request.Orientation;
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (geometry.DpiX is not { } x || geometry.DpiY is not { } y) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return geometry.Width / x > geometry.Height / y ? PrintOrientation.Landscape : PrintOrientation.Portrait;
    }
    private static (int Width, int Height) RenderDimensions(EditingPage page, int dpiX, int dpiY)
    {
        var geometry = page.Transform.OutputGeometry(page.Geometry, page.Crop);
        if (geometry.DpiX is not { } x || geometry.DpiY is not { } y) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        double width = Math.Ceiling(geometry.Width / x * dpiX), height = Math.Ceiling(geometry.Height / y * dpiY);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width > int.MaxValue || height > int.MaxValue)
            throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        return (Math.Max(1, (int)width), Math.Max(1, (int)height));
    }
    private static void RequireRenderBudget(EditingPage page, int dpiX, int dpiY)
    {
        if (dpiX is < 72 or > 2400 || dpiY is < 72 or > 2400) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var (width, height) = RenderDimensions(page, dpiX, dpiY);
        if (width > PageProtocol.MaxDimension || height > PageProtocol.MaxDimension || (long)width * height > PageProtocol.MaxPixels)
            throw new DeliveryRefusalException(DeliveryIssue.Capacity);
    }

    private sealed class Prepared(ArchivePrintPreparation owner, PrintRequest request, int auditId) : IPreparedRasterPrint
    {
        private bool released;
        public PrintRequest Request { get; } = request;
        public int AuditId { get; } = auditId;
        public ImmutableArray<Guid> OrderedPageIds { get; } = request.Selection.Items[0].Editing!.Pages.Select(page => page.Id).ToImmutableArray();
        public async ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token)
        {
            if (!await owner.gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
            try { if (released) throw new DeliveryRefusalException(DeliveryIssue.Unavailable); return await owner.RenderCoreAsync(Request, index, dpiX, dpiY, token).ConfigureAwait(false); }
            catch (Exception error) { owner.Failure(Request.IntentId, NativeOutputDiagnosticStep.PrintRender, error); throw; }
            finally { owner.gate.Release(); }
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        {
            await owner.gate.WaitAsync(token).ConfigureAwait(false);
            try { if (!released) { released = true; owner.borrows--; } }
            finally { owner.gate.Release(); }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, captureId);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            if (closed) return;
            if (borrows != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            await lease.DisposeAsync().ConfigureAwait(false); closed = true;
        }
        catch (Exception error) { Failure(captureId, NativeOutputDiagnosticStep.Close, error); throw; }
        finally { gate.Release(); }
    }

    private void Stage(Guid id, NativeOutputDiagnosticStep step)
    { try { NativeOutputDiagnosticEvents.Stage(logger, id, step); } catch { } }
    private void Failure(Guid id, NativeOutputDiagnosticStep step, Exception error)
    {
        try
        {
            if (error is DeliveryRefusalException refusal) NativeOutputDiagnosticEvents.Refused(logger, id, step, refusal.Issue);
            else if (error is OperationCanceledException) NativeOutputDiagnosticEvents.Refused(logger, id, step, DeliveryIssue.Cancelled);
            else NativeOutputDiagnosticEvents.Failed(logger, id, step, error.GetType().Name, error);
        }
        catch { }
    }
}
