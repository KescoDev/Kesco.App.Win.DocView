using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Подготовка только печати поверх реального представления формы. Каждое чтение и страница заново проверяют зафиксированные полномочия источника независимо от Email.</summary>
/// <remarks>Legacy WebMode has no image LogPrint: this producer never fabricates an image or inserts an image audit.
/// Delivery borrows the existing actual artifact until release. Explicit same-intent resubmission is forbidden.</remarks>
public sealed class ElectronicFormPrintPreparation : IPrintPreparation, IAsyncDisposable
{
    private readonly ElectronicFormPrintFacts facts;
    private readonly ElectronicFormPrintTemplate template;
    private readonly IElectronicFormPrintFactsReader reader;
    private readonly IElectronicFormPrintArtifact artifact;
    private readonly IEditingArtifactRenderer renderer;
    private readonly IPrinterCatalog printers;
    private readonly bool enabled;
    private readonly ILogger log;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<Guid> attempted = [];
    private int borrows; private bool closing;
    private ElectronicFormPrintPreparation(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template,
        IElectronicFormPrintFactsReader reader, IElectronicFormPrintArtifact artifact, IEditingArtifactRenderer renderer,
        IPrinterCatalog printers, bool enabled, ILogger log)
    {
        this.facts = facts; this.template = template; this.reader = reader; this.artifact = artifact;
        this.renderer = renderer; this.printers = printers; this.enabled = enabled; this.log = log;
        var lease = artifact.Lease;
        var pages = lease.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), lease.Id, index, geometry, new(0), geometry.Bounds)).ToImmutableArray();
        var item = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(artifact.RegistrationId, OutputLocalProvenance.FreeFile),
            Guid.NewGuid(), 0, true, new(false, false, true), new(false, false, true));
        Selection = new(OutputTransport.Print, "", [new(item, true, new(template.Name, null, true, "form", true, 0, "tif"),
            OutputContentKind.Paged, new(0, pages, lease.PreferredOutput, false, false, false, false), [new(lease.Id, pages.Length)], OutputPageChoice.All, [])]);
    }
    /// <summary>Фактическое зарегистрированное закрытое представление с реальными страницами, сведениями только Print и без подставного архивного изображения.</summary>
    public OutputSelection Selection { get; }
    /// <summary>Фактические бумага и поля отчёта для типизированной настройки принтера; не заполняются значениями принтера по умолчанию и угаданной бумагой.</summary>
    public ImmutableArray<ElectronicFormRenderedPage> SourcePageSettings => artifact.RenderReceipt?.Pages ?? [];
    /// <summary>Исходные одинаковые поля отчёта для начального черновика печати; null, если реальная отрисовка не предоставила единый контракт.</summary>
    public PrintMargins? SourceMargins => SourcePageSettings.IsDefaultOrEmpty ? null : SourcePageSettings.All(p =>
        p.MarginLeftMm == SourcePageSettings[0].MarginLeftMm && p.MarginTopMm == SourcePageSettings[0].MarginTopMm &&
        p.MarginRightMm == SourcePageSettings[0].MarginRightMm && p.MarginBottomMm == SourcePageSettings[0].MarginBottomMm) &&
        SourcePageSettings[0] is { MarginLeftMm: { } left, MarginTopMm: { } top, MarginRightMm: { } right, MarginBottomMm: { } bottom }
        ? new(left, top, right, bottom) : null;
    private ImmutableArray<EditingPage> Pages => Selection.Items[0].Editing!.Pages;
    /// <summary>Проверяет доступ до отрисовки и после проверки артефакта. Ошибка дожидается освобождения фактического результата отрисовки.</summary>
    public static async Task<ElectronicFormPrintPreparation> OpenAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template,
        IElectronicFormPrintFactsReader reader, IElectronicFormPrintRenderer producer, IEditingArtifactRenderer renderer,
        IPrinterCatalog printers, bool submissionEnabled, CancellationToken token, ILogger? logger = null)
    {
        facts.Validate(); template.Validate(); if (!facts.Templates.Contains(template)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromMinutes(3));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        await RequireSourceAsync(facts, template, reader, deadline.Token).ConfigureAwait(false);
        var artifact = await producer.RenderAsync(facts, template, deadline.Token).ConfigureAwait(false);
        try
        {
            if (artifact is null || artifact.Lease is null || artifact.RegistrationId == Guid.Empty || artifact.Lease.Id == Guid.Empty ||
                artifact.VersionFingerprint != ElectronicFormPrintPolicy.Fingerprint(facts, template) || artifact.Lease.NativePages.IsDefaultOrEmpty ||
                artifact.Lease.NativePages.Length > 64 || artifact.Lease.NativePages.Any(p => p.DpiX is not > 0 || p.DpiY is not > 0))
                throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (artifact.RenderReceipt is { } observed && (observed.DocumentId != facts.Document.DocumentId || observed.FormId != template.FormId ||
                observed.ActorId != facts.Document.ActorId || observed.VersionFingerprint != artifact.VersionFingerprint || observed.Pages.IsDefaultOrEmpty ||
                observed.Pages.Length != artifact.Lease.NativePages.Length || observed.Bytes != artifact.Lease.Bytes ||
                !observed.Sha256.Equals(artifact.Lease.Sha256, StringComparison.OrdinalIgnoreCase))) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            await RequireSourceAsync(facts, template, reader, deadline.Token).ConfigureAwait(false);
            return new(facts, template, reader, artifact, renderer, printers, submissionEnabled, logger ?? NullLogger.Instance);
        }
        catch { if (artifact is not null) await artifact.DisposeAsync().ConfigureAwait(false); throw; }
    }
    private static async Task RequireSourceAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template,
        IElectronicFormPrintFactsReader reader, CancellationToken token)
    {
        var current = await reader.ReadAsync(facts.Origin, facts.Document.DocumentId, facts.Document.ActorId, token).ConfigureAwait(false);
        if (current is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (!facts.Matches(current, template)) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
    }
    private bool Matches(PrintRequest request) => !closing && request is not null && request.Form is null &&
        request.ActorId == facts.Document.ActorId && request.Selection == Selection;
    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadFactsAsync(PrintRequest request, CancellationToken token)
    {
        if (!Matches(request)) return OutputFactsReadResult.Unavailable();
        await RequireSourceAsync(facts, template, reader, token).ConfigureAwait(false);
        return OutputFactsReadResult.Completed([Selection.Items[0].CapturedFacts]);
    }
    private async Task RequireAsync(PrintRequest request, CancellationToken token)
    {
        if (!Matches(request) || !request.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        _ = FinishedLocalDeliveryArtifacts.RequireReview(Selection, await ReadFactsAsync(request, token).ConfigureAwait(false), true, token);
    }
    /// <inheritdoc />
    public async ValueTask<IPreparedPrint> PrepareAsync(PrintRequest request, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(45));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            if (!enabled) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (!SourcePageSettings.IsDefaultOrEmpty && SourceMargins is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (attempted.Contains(request.IntentId)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (attempted.Count >= 128) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            if (!(await printers.ListAsync(deadline.Token).ConfigureAwait(false)).Contains(request.Printer, StringComparer.Ordinal)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            for (int index = 0; index < Pages.Length; index++)
            {
                var page = Pages[index];
                var surface = await printers.ReadSurfaceAsync(request.Printer, Orientation(request, page), deadline.Token).ConfigureAwait(false);
                if (!surface.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable); _ = Dimensions(page, surface.DpiX, surface.DpiY);
                if (!SourcePageSettings.IsDefaultOrEmpty && SourcePageSettings[index] is { PaperWidthMm: { } paperWidth, PaperHeightMm: { } paperHeight })
                {
                    bool landscape = Orientation(request, page) == PrintOrientation.Landscape;
                    double expectedWidth = landscape ? Math.Max(paperWidth, paperHeight) : Math.Min(paperWidth, paperHeight);
                    double expectedHeight = landscape ? Math.Min(paperWidth, paperHeight) : Math.Max(paperWidth, paperHeight);
                    // Исходный отчёт может выбрать особый носитель; общий адаптер не может неявно подставлять другой размер бумаги.
                    if (Math.Abs(surface.Width / 96 * 25.4 - expectedWidth) > .254 || Math.Abs(surface.Height / 96 * 25.4 - expectedHeight) > .254)
                        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                }
            }
            await RequireAsync(request, deadline.Token).ConfigureAwait(false);
            attempted.Add(request.IntentId); borrows++;
            try { log.LogInformation("Electronic form print {OperationId} prepared for {DocumentId}/{FormId}; actor {ActorId}; pages {Pages}",
                request.IntentId, facts.Document.DocumentId, template.FormId, facts.Document.ActorId, Pages.Length); } catch { }
            return new Prepared(this, request);
        }
        catch (Exception error) { Failure(request?.IntentId ?? Guid.Empty, "Prepare", error); throw; }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async ValueTask<PageFrame> PreviewAsync(PrintRequest request, Guid pageId, CancellationToken token)
    {
        if (!await gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
        try
        {
            await RequireAsync(request, token).ConfigureAwait(false); int index = Array.FindIndex(Pages.ToArray(), page => page.Id == pageId);
            if (index < 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            var surface = await printers.ReadSurfaceAsync(request.Printer, Orientation(request, Pages[index]), token).ConfigureAwait(false);
            if (!surface.IsValid()) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return RasterPrintPreview.Create(request, surface, await RenderAsync(request, index, 72, 72, token).ConfigureAwait(false), token);
        }
        catch (Exception error) { Failure(request?.IntentId ?? Guid.Empty, "Preview", error); throw; }
        finally { gate.Release(); }
    }
    private async ValueTask<PrintRasterPage> RenderAsync(PrintRequest request, int index, int dpiX, int dpiY, CancellationToken token)
    {
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        if (index < 0 || index >= Pages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var page = Pages[index]; var dimensions = Dimensions(page, dpiX, dpiY);
        var frame = await renderer.RenderAsync(artifact.Lease, page, null, new(EditingAnnotationViewMode.Hidden), dimensions.Width, dimensions.Height, deadline.Token).ConfigureAwait(false);
        await RequireAsync(request, deadline.Token).ConfigureAwait(false);
        return new(page.Id, frame, page.Geometry.Width / page.Geometry.DpiX!.Value * 25.4, page.Geometry.Height / page.Geometry.DpiY!.Value * 25.4);
    }
    private static (int Width, int Height) Dimensions(EditingPage page, int dpiX, int dpiY)
    {
        if (dpiX is < 72 or > 2400 || dpiY is < 72 or > 2400) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        double width = Math.Ceiling(page.Geometry.Width / page.Geometry.DpiX!.Value * dpiX), height = Math.Ceiling(page.Geometry.Height / page.Geometry.DpiY!.Value * dpiY);
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension || width * height > PageProtocol.MaxPixels)
            throw new DeliveryRefusalException(DeliveryIssue.Capacity); return ((int)width, (int)height);
    }
    private static PrintOrientation Orientation(PrintRequest request, EditingPage page) => request.Orientation != PrintOrientation.Auto ? request.Orientation :
        page.Geometry.Width / page.Geometry.DpiX!.Value > page.Geometry.Height / page.Geometry.DpiY!.Value ? PrintOrientation.Landscape : PrintOrientation.Portrait;
    private sealed class Prepared(ElectronicFormPrintPreparation owner, PrintRequest request) : IPreparedRasterPrint
    {
        private bool released;
        public PrintRequest Request => request;
        public ImmutableArray<Guid> OrderedPageIds { get; } = owner.Pages.Select(p => p.Id).ToImmutableArray();
        public async ValueTask<PrintRasterPage> RenderAsync(int index, int dpiX, int dpiY, CancellationToken token)
        {
            if (!await owner.gate.WaitAsync(0, token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.Busy);
            try { if (released) throw new DeliveryRefusalException(DeliveryIssue.Unavailable); return await owner.RenderAsync(request, index, dpiX, dpiY, token).ConfigureAwait(false); }
            catch (Exception error) { owner.Failure(request.IntentId, "PageRender", error); throw; }
            finally { owner.gate.Release(); }
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        { await owner.gate.WaitAsync(token).ConfigureAwait(false); try { if (!released) { released = true; owner.borrows--; } } finally { owner.gate.Release(); } }
    }
    /// <summary>Вызывающая сторона сначала завершает представление и операцию печати. Действующее заимствование — наблюдаемый долг очистки, его нельзя освободить во время отправки.</summary>
    public async ValueTask DisposeAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45)); await gate.WaitAsync(deadline.Token).ConfigureAwait(false);
        try { if (borrows != 0) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); closing = true; await artifact.DisposeAsync().ConfigureAwait(false); }
        finally { gate.Release(); }
    }
    private void Failure(Guid operation, string stage, Exception error)
    {
        try { log.LogWarning("Electronic form print {OperationId} {DocumentId}/{FormId} failed at {Stage}; {Issue}; {ExceptionType}",
            operation, facts.Document.DocumentId, template.FormId, stage, error is DeliveryRefusalException refusal ? refusal.Issue : DeliveryIssue.Unavailable, error.GetType().Name); } catch { }
    }
}
