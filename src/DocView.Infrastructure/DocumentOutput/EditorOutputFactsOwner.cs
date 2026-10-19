using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Один готовый снимок редактора с независимыми исходными сведениями Email/Print, общий для исполнителей передачи.</summary>
/// <remarks>Reads metadata/rights only from the archive, never reacquires its original bytes. The source revision
/// observer and physical finished lease remain owned through transport drain. Facts are current observations,
/// not a new DB lock or substitute for original business audit. Does not call Download admission/audit.</remarks>
public sealed class EditorOutputFactsOwner : IAsyncDisposable
{
    private readonly EditorTransportOutputCapture capture;
    private readonly IEditingArtifactCacheValidator validator;
    private readonly IDocumentContentReader content;
    private readonly DocumentPropertyService properties;
    private readonly DocumentReleaseAdmission rights;
    private readonly ILogger logger;
    private bool disposed;
    private readonly Guid correlation = Guid.NewGuid();
    private EditorOutputFactsOwner(EditorTransportOutputCapture capture, IEditingArtifactLease artifact,
        IEditingArtifactCacheValidator validator, IDocumentContentReader content, DocumentPropertyService properties,
        DocumentReleaseAdmission rights, bool isMain, ILogger logger)
    {
        this.capture = capture; Artifact = artifact; this.validator = validator; this.content = content;
        this.properties = properties; this.rights = rights; this.logger = logger;
        var original = capture.CapturedGraph ?? throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (original.Pages.Length != artifact.NativePages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var pages = artifact.NativePages.Select((geometry, index) => new EditingPage(original.Pages[index].Id, artifact.Id,
            index, geometry, new(0), geometry.Bounds)).ToImmutableArray();
        var image = capture.Source.Baseline.Image;
        var allowed = capture.Transport == OutputTransport.Email ? new OutputRights(false, true, false) : new OutputRights(false, false, true);
        var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(image.DocumentId, image.ImageId), Guid.NewGuid(),
            capture.Source.GraphRevision, true, allowed, allowed);
        var baseline = capture.Source.Baseline.Properties;
        Selection = new(capture.Transport, "", [new(facts, true,
            new(baseline.Values.Name, null, true, LocalImageDiskOutput.AutomaticName(baseline.Values.Name), isMain, 0,
                artifact.PreferredOutput == EditingOutputFormat.Pdf ? "pdf" : "tif"),
            OutputContentKind.Paged, new(capture.Source.GraphRevision, pages, artifact.PreferredOutput, false, false, false, false),
            [new(artifact.Id, pages.Length)], OutputPageChoice.All, [])]);
    }
    /// <summary>Заимствованные фактические готовые байты; родитель владеет снимком до завершения каждой доставки.</summary>
    public IEditingArtifactLease Artifact { get; }
    /// <summary>Точные нормализованные идентификаторы и порядок готовых страниц; исходные архивные идентификаторы сохраняются только для аудита.</summary>
    public OutputSelection Selection { get; }
    /// <summary>Исходные неизменные сведения редактора без предоставления текущих прав.</summary>
    public EditingDocumentSaveSource Source => capture.Source;
    /// <summary>Открывает через существующую очередь редактора и передаёт ответственность очистки до любой проверки.</summary>
    public static async Task<EditorOutputFactsOwner> OpenAsync(EditorTransportOutputCapture capture, DocumentEditingOwnerRegistry owners,
        IEditingArtifactCacheValidator validator, IDocumentContentReader content, DocumentPropertyService properties,
        DocumentReleaseAdmission rights, CancellationToken token, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(capture); ArgumentNullException.ThrowIfNull(owners); ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(content); ArgumentNullException.ThrowIfNull(properties); ArgumentNullException.ThrowIfNull(rights);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var baseline = capture.Source.Baseline;
            if (baseline.Origin is SimulatorDocumentContext || baseline.Properties.ActorId <= 0) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            var allowed = await rights.ReadRightsAsync(baseline.Image.DocumentId, deadline.Token).ConfigureAwait(false);
            if (!allowed.Succeeded || (capture.Transport == OutputTransport.Email ? !allowed.Value!.CanEmail : !allowed.Value!.CanPrint))
                throw new DeliveryRefusalException(DeliveryIssue.Denied);
            var current = await content.ReadAsync(baseline.Origin, baseline.Image.DocumentId, deadline.Token).ConfigureAwait(false);
            if (current?.Images.SingleOrDefault(image => image.ImageId == baseline.Image.ImageId) != baseline.Image)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var artifact = await capture.PrepareAsync(owners, deadline.Token).ConfigureAwait(false);
            var owner = new EditorOutputFactsOwner(capture, artifact, validator, content, properties, rights,
                current.MainImageId == baseline.Image.ImageId, logger ?? NullLogger.Instance);
            var fresh = await owner.ReadFactsAsync(deadline.Token).ConfigureAwait(false);
            if (fresh.Status != OutputFactsReadStatus.Completed || fresh.Facts.Length != 1) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (!fresh.Facts[0].Rights.Allows(capture.Transport)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (!fresh.Facts[0].Available) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            return owner;
        }
        catch (Exception error)
        {
            if (error is DeliveryRefusalException refusal)
            {
                try { (logger ?? NullLogger.Instance).LogWarning("Editor transport capture refused: {IssueCode}, step {Step}", refusal.Issue, "EditorCapture"); }
                catch { /* Preserve the refusal and cleanup even if diagnostic collection fails. */ }
            }
            await capture.DisposeAsync().ConfigureAwait(false); throw;
        }
    }
    /// <summary>Перепроверяет исходные изображение и свойства, точную действующую версию графа, готовый источник и независимую маску выдачи.</summary>
    public async ValueTask<OutputFactsReadResult> ReadFactsAsync(CancellationToken token)
    {
        if (Volatile.Read(ref disposed)) return OutputFactsReadResult.Unavailable();
        using var scope = DiagnosticOperationScope.Begin(logger, correlation);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var baseline = Source.Baseline;
            var current = await content.ReadAsync(baseline.Origin, baseline.Image.DocumentId, deadline.Token).ConfigureAwait(false);
            var fresh = await properties.ReadAsync(baseline.Origin, baseline.Image.DocumentId, deadline.Token).ConfigureAwait(false);
            var access = await rights.ReadRightsAsync(baseline.Image.DocumentId, deadline.Token).ConfigureAwait(false);
            if (!access.Succeeded || fresh is null || fresh.ActorId != baseline.Properties.ActorId) return OutputFactsReadResult.Unavailable();
            bool available = capture.IsCurrent && baseline.Properties.HasSameRevision(fresh) &&
                current?.Images.SingleOrDefault(image => image.ImageId == baseline.Image.ImageId) == baseline.Image &&
                await validator.IsCacheSourceCurrentAsync(Artifact, deadline.Token).ConfigureAwait(false) && capture.IsCurrent;
            try
            {
                logger.LogDebug("Editor transport facts {Transport} document {DocumentId} image {ImageId} draft {DraftId} revision {GraphRevision}: available {Available}, current graph {CurrentGraph}, transport permitted {Permitted}",
                    capture.Transport, baseline.Image.DocumentId, baseline.Image.ImageId, capture.Source.DraftId, capture.Source.GraphRevision,
                    available, capture.IsCurrent, capture.Transport == OutputTransport.Email ? access.Value!.CanEmail : access.Value!.CanPrint);
            }
            catch { }
            return OutputFactsReadResult.Completed([Selection.Items[0].CapturedFacts with
            { Available = available, Rights = new(access.Value!.CanDownload, access.Value.CanEmail, access.Value.CanPrint) }]);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return OutputFactsReadResult.TimedOut(); }
        catch (Exception error)
        {
            try { NativeOutputDiagnosticEvents.Failed(logger, correlation, NativeOutputDiagnosticStep.CurrentFacts, error.GetType().Name, error); } catch { }
            return OutputFactsReadResult.Unavailable();
        }
    }
    /// <summary>Допускает названия и параметры проверки, но отклоняет другой источник, версию, граф, идентификатор и подготовленный артефакт.</summary>
    public bool Matches(OutputSelection selection)
    {
        if (disposed || selection is null || selection.Transport != Selection.Transport || selection.Items.IsDefault || selection.Items.Length != 1) return false;
        var item = selection.Items[0]; var original = Selection.Items[0];
        return item.CapturedFacts == original.CapturedFacts && item.Editing is { } graph && original.Editing is { } expected &&
            graph.Revision == expected.Revision && graph.Pages.SequenceEqual(expected.Pages) &&
            graph.Annotations is null or { Count: 0 } && !graph.IsDirty && item.ContentKind == OutputContentKind.Paged &&
            item.Artifacts.SequenceEqual(original.Artifacts) && item.PageChoice == OutputPageChoice.All && item.SelectedPageIds.IsEmpty && item.Fragment is null;
    }
    /// <summary>Вызывающая сторона сначала завершает все заимствования результата; ошибка очистки сохраняет тот же собственный снимок.</summary>
    public async ValueTask DisposeAsync()
    { if (disposed) return; await capture.DisposeAsync().ConfigureAwait(false); Volatile.Write(ref disposed, true); }
}
