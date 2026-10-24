using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Owns the same inspected source inventory and private drafts for both release transports.</summary>
/// <remarks>Archive origins are retained for every current-facts check and audit. Output editing grants no
/// archive mutation permission. A sealed capture is immutable; failure/Unknown never creates a second attempt.</remarks>
public sealed partial class ImageOutputWorkspace(ProcessEditingArtifactProvider provider, IDocumentContentReader content,
    DocumentPropertyService properties, DocumentReleaseAdmission admission, IEditingAnnotationAuthorReader authors,
    int actor, string machine, ILoggerFactory logs, FileMailAuditIntentStore? mailAudit = null,
    IDocumentImageStampReader? stampReader = null) : IImageOutputWorkspace, IDiskOutputReleaseFacts
{
    private sealed record Source(IEditingArtifactLease Lease, DocumentEditingAccess? Archive, Func<bool>? Current = null, FrozenImageOverlays? Overlays = null);
    private readonly List<ImageOutputWorkspaceItem> items = [];
    private readonly List<string> refusals = [];
    private readonly Dictionary<Guid, Source> sources = [];
    private readonly List<IEditingArtifactLease> leases = [];
    private readonly List<IAsyncDisposable> captures = [];
    private readonly SemaphoreSlim gate = new(1, 1);
    private OutputSelection? sealedSelection;
    private bool closing, submitted;
    /// <inheritdoc />
    public IReadOnlyList<ImageOutputWorkspaceItem> Items => items;
    /// <inheritdoc />
    public IReadOnlyList<string> Refusals => refusals;

    /// <summary>Adds an exact local editor revision, retaining original local provenance and caller lifetime.</summary>
    public async Task AddLocalCaptureAsync(EditingOutputCopyCapture capture, string name, OutputLocalProvenance provenance, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable(); captures.Add(capture);
            if (!capture.IsCurrent) throw new DocumentContentException("Редакция файла изменилась.");
            OutputRights rights = new(true, true, false);
            if (provenance == OutputLocalProvenance.ScanFolder)
            {
                var allowed = await admission.ReadRightsAsync(null, token).ConfigureAwait(false);
                if (!allowed.Succeeded) throw new DocumentContentException("Права на сканированные изображения недоступны.");
                rights = new(allowed.Value!.CanDownload, allowed.Value.CanEmail, false);
            }
            var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), provenance), Guid.NewGuid(), 0, true, rights, new(true, true, false));
            await AddInspectedAsync(facts, new(name, null, true, LocalImageDiskOutput.AutomaticName(name), true, 0, ""), true,
                capture.Artifact, null, () => capture.IsCurrent, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    /// <summary>Admits an exact already-prepared editor revision without reopening its archive original.</summary>
    public async Task AddCapturedAsync(DocumentEditingAccess baseline, IEditingArtifactLease artifact, IAsyncDisposable capture,
        Func<bool> current, bool mainImage, OutputTransport mode, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable(); captures.Add(capture);
            var access = await admission.ReadRightsAsync(baseline.Image.DocumentId, token).ConfigureAwait(false);
            if (!access.Succeeded || !(mode == OutputTransport.Email ? access.Value!.CanEmail : access.Value!.CanDownload) || !current())
                throw new DocumentContentException("Редакция изображения или право выпуска недоступны.");
            var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(baseline.Image.DocumentId, baseline.Image.ImageId), Guid.NewGuid(),
                0, true, new(access.Value.CanDownload, access.Value.CanEmail, access.Value.CanPrint), new(true, true, false));
            await AddInspectedAsync(facts, new(baseline.Properties.Values.Name, null, true, LocalImageDiskOutput.AutomaticName(baseline.Properties.Values.Name),
                mainImage, 0, artifact.PreferredOutput == EditingOutputFormat.Pdf ? "pdf" : "tif"), true, artifact, baseline, current, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    /// <inheritdoc />
    public async Task AddArchiveAsync(DocumentReadContext origin, ImmutableArray<int> documents, int? selectedImage, OutputTransport mode, CancellationToken token)
    {
        if (origin is null or SimulatorDocumentContext || documents.IsDefaultOrEmpty || documents.Length > 16 ||
            documents.Any(id => id <= 0) || documents.Distinct().Count() != documents.Length || mode is not (OutputTransport.Email or OutputTransport.Download))
            throw new ArgumentException("Explicit original archive selection required.");
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable();
            foreach (int document in documents)
            {
                var before = await properties.ReadAsync(origin, document, token).ConfigureAwait(false);
                var inventory = await content.ReadAsync(origin, document, token).ConfigureAwait(false);
                var after = await properties.ReadAsync(origin, document, token).ConfigureAwait(false);
                var rights = await admission.ReadRightsAsync(document, token).ConfigureAwait(false);
                if (before is null || after is null || inventory is null || after.ActorId != actor || !before.HasSameRevision(after))
                { refusals.Add($"Документ {document}: недоступен или изменился."); continue; }
                if (inventory.Images.Count == 0) { refusals.Add($"Документ {document}: нет доступных изображений."); continue; }
                foreach (var image in inventory.Images)
                {
                    if (items.Any(item => item.Initial.CapturedFacts.Source == new ArchiveOutputSource(document, image.ImageId))) continue;
                    if (items.Count >= 16) throw new DocumentContentException("Выберите не более 16 изображений.");
                    bool allowed = rights.Succeeded && (mode == OutputTransport.Email ? rights.Value!.CanEmail : rights.Value!.CanDownload);
                    var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(document, image.ImageId), Guid.NewGuid(), 0,
                        allowed, rights.Succeeded ? new(rights.Value!.CanDownload, rights.Value.CanEmail, rights.Value.CanPrint) : new(), new(true, true, false));
                    var name = new OutputNameSelection(after.Values.Name, null, true, LocalImageDiskOutput.AutomaticName(after.Values.Name),
                        image.ImageId == inventory.MainImageId, inventory.Images.ToList().IndexOf(image), image.Format.ToLowerInvariant());
                    bool included = allowed && (selectedImage is { } selected ? selected == image.ImageId : image.ImageId == inventory.MainImageId);
                    if (!allowed)
                    {
                        items.Add(new(new(facts, false, name, OutputContentKind.Paged, null, [], OutputPageChoice.All, []), null,
                            after.Values.Name, "Нет права " + (mode == OutputTransport.Email ? "отправки по почте." : "выгрузки на диск.")));
                        continue;
                    }
                    var access = new DocumentEditingAccess(origin, image, after);
                    var lease = await provider.OpenOutputSourceAsync(access, token).ConfigureAwait(false); leases.Add(lease);
                    bool admitted = false;
                    try
                    {
                        if (!await provider.IsCacheSourceCurrentAsync(lease, token).ConfigureAwait(false))
                            throw new DocumentContentException("Исходное изображение изменилось.");
                        if (lease.Bytes != image.Bytes || lease.NativePages.Length != image.Pages)
                            refusals.Add($"Изображение {image.ImageId}: размер или число страниц в архивных данных устарели; просмотр копии доступен, выпуск требует подтверждения источника.");
                        var confirmed = await properties.ReadAsync(origin, document, token).ConfigureAwait(false);
                        if (confirmed is null || !after.HasSameRevision(confirmed)) throw new DocumentContentException("Документ изменился при подготовке.");
                        IReadOnlyDictionary<int, int> rotations;
                        if (content is IDocumentImageRotationReader imageRotations)
                            rotations = await imageRotations.ReadImageRotationsAsync(origin, image, token).ConfigureAwait(false);
                        else if (content is IDocumentPageRotationReader pageRotations)
                        {
                            var batch = new Dictionary<int, int>();
                            foreach (var chunk in Enumerable.Range(0, lease.NativePages.Length).Chunk(ThumbnailImageLoad.MaximumBatch))
                                foreach (var rotation in await pageRotations.ReadRotationsAsync(image.ImageId, chunk, token).ConfigureAwait(false)) batch.Add(rotation.Key, rotation.Value);
                            rotations = batch;
                        }
                        else throw new DocumentContentException("Не подключено чтение исходных поворотов изображения.");
                        rotations = rotations.Where(x => x.Key < lease.NativePages.Length).ToDictionary(x => x.Key, x => x.Value);
                        var overlays = await CaptureOverlaysAsync(access, lease, rotations, token).ConfigureAwait(false);
                        var final = await properties.ReadAsync(origin, document, token).ConfigureAwait(false);
                        if (final is null || !after.HasSameRevision(final)) throw new DocumentContentException("Документ изменился при подготовке штампов.");
                        await AddInspectedAsync(facts, name, included, lease, access, null, token, rotations, overlays).ConfigureAwait(false);
                        admitted = true;
                    }
                    finally
                    {
                        if (!admitted) { await lease.DisposeAsync().ConfigureAwait(false); leases.Remove(lease); }
                    }
                }
            }
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public async Task AddLocalAsync(EditingImportSelection source, string name, OutputLocalProvenance provenance, CancellationToken token)
    {
        if (provenance is not (OutputLocalProvenance.FreeFile or OutputLocalProvenance.ImageFolder or OutputLocalProvenance.ScanFolder))
            throw new ArgumentException("Explicit supported local provenance required.");
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable();
            if (items.Any(item => item.Initial.CapturedFacts.Source is LocalOutputSource local && local.RegistrationId == source.Id)) return;
            if (items.Count >= 16) throw new DocumentContentException("Выберите не более 16 изображений.");
            OutputRights rights = new(true, true, false);
            if (provenance == OutputLocalProvenance.ScanFolder)
            {
                var observed = await admission.ReadRightsAsync(null, token).ConfigureAwait(false);
                if (!observed.Succeeded) throw new DocumentContentException("Права на сканированные изображения недоступны.");
                rights = new(observed.Value!.CanDownload, observed.Value.CanEmail, false);
            }
            var lease = await provider.OpenImportAsync(source, token).ConfigureAwait(false); leases.Add(lease);
            var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(source.Id, provenance), Guid.NewGuid(), 0, true, rights, new(true, true, false));
            await AddInspectedAsync(facts, new(name, null, true, LocalImageDiskOutput.AutomaticName(name), true, 0, ""), true,
                lease, null, null, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    private async Task AddInspectedAsync(OutputItemFacts facts, OutputNameSelection name, bool included, IEditingArtifactLease lease,
        DocumentEditingAccess? archive, Func<bool>? current, CancellationToken token, IReadOnlyDictionary<int, int>? rotations = null, FrozenImageOverlays? overlays = null)
    {
        var owner = await OutputEditingOwner.OpenAsync(lease, archive, archive is null ? ((LocalOutputSource)facts.Source).RegistrationId : null,
            () => !closing && (current?.Invoke() ?? true), provider, overlays is null ? provider : new OutputOverlayRenderer(provider, overlays), provider, authors,
            logs.CreateLogger<DocumentEditingSession>(), token, rotations).ConfigureAwait(false);
        var state = await owner.ExecuteAsync(new ReadEditingState(), token).ConfigureAwait(false);
        if (state.State is null) { await owner.DisposeAsync().ConfigureAwait(false); throw new DocumentContentException("Копия изображения недоступна."); }
        sources.Add(facts.ItemId, new(lease, archive, current, overlays));
        items.Add(new(new(facts, included, name, OutputContentKind.Paged, state.State.Graph, [new(lease.Id, lease.NativePages.Length)], OutputPageChoice.All, []),
            owner, name.RawDisplayName, ""));
        if (overlays is not null) overlayBytes = checked(overlayBytes + overlays.EncodedBytes);
    }
    /// <inheritdoc />
    public async Task SealAsync(OutputSelection selection, CancellationToken token, bool confirmedWithoutAttachments = false)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable();
            int admitted = items.Count(x => x.Editor is not null);
            if (selection is null || selection.Items.IsDefault || selection.Items.Length != admitted ||
                selection.Items.Select(x => x.CapturedFacts.ItemId).Distinct().Count() != admitted ||
                selection.Items.Any(x => !items.Any(original => original.Editor is not null && original.Initial.CapturedFacts.ItemId == x.CapturedFacts.ItemId)))
                throw new DocumentContentException("Выбор изображений изменился.");
            if (selection.Transport == OutputTransport.Download && !ReferenceEquals(selection, preparedSelection))
                throw new DocumentContentException("Набор файлов изменился после проверки папки. Повторите проверку.");
            foreach (var item in selection.Items)
            {
                var original = items.SingleOrDefault(x => x.Initial.CapturedFacts.ItemId == item.CapturedFacts.ItemId)
                    ?? throw new DocumentContentException("Изображение недоступно.");
                if (!item.IsSelected) continue;
                if (original.Editor is null || item.CapturedFacts != original.Initial.CapturedFacts with { EditingRevision = item.CapturedFacts.EditingRevision } ||
                    !item.Artifacts.SequenceEqual(original.Initial.Artifacts)) throw new DocumentContentException("Исходное изображение изменилось.");
                var state = (await original.Editor.ExecuteAsync(new ReadEditingState(), token).ConfigureAwait(false)).State;
                if (state?.Availability != DocumentEditingAvailability.Available || item.Editing != state.Graph)
                    throw new DocumentContentException("Редакция изображения изменилась. Повторите подготовку.");
            }
            var review = confirmedWithoutAttachments ? OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(selection)
                : OutputPlanReview.Review(selection, await ReadFactsCoreAsync(selection, token).ConfigureAwait(false), token);
            if (review.Plan is null) throw new DocumentContentException("Проверьте выбранные изображения, имена, страницы и параметры.");
            sealedSelection = selection;
        }
        finally { gate.Release(); }
    }
    private void RequireEditable()
    { if (closing || sealedSelection is not null || submitted) throw new DocumentContentException("Подготовленный набор уже зафиксирован."); }
    private bool Matches(OutputSelection selection) => !closing && sealedSelection is not null && selection == sealedSelection;
    private async ValueTask<OutputFactsReadResult> ReadFactsCoreAsync(OutputSelection selection, CancellationToken token)
    {
        if (selection.Transport == OutputTransport.Download && preparedCollision == DiskOutputCollisionIntent.Replace && preparedDirectory is { } directory)
        {
            try { await ValidateReplaceSourceExclusionAsync(directory, selection, token).ConfigureAwait(false); }
            catch (DocumentContentException) { return OutputFactsReadResult.Unavailable(); }
        }
        var results = ImmutableArray.CreateBuilder<OutputItemFacts>();
        foreach (var item in selection.Items.Where(x => x.IsSelected))
        {
            if (!sources.TryGetValue(item.CapturedFacts.ItemId, out var source)) return OutputFactsReadResult.Unavailable();
            bool available = !closing && (source.Current?.Invoke() ?? true) && await provider.IsCacheSourceCurrentAsync(source.Lease, token).ConfigureAwait(false);
            var owner = items.Single(x => x.Initial.CapturedFacts.ItemId == item.CapturedFacts.ItemId).Editor!;
            var graph = (await owner.ExecuteAsync(new ReadEditingState(), token).ConfigureAwait(false)).State;
            available &= graph?.Availability == DocumentEditingAvailability.Available && graph.Graph.Revision == item.CapturedFacts.EditingRevision;
            OutputRights rights = item.CapturedFacts.Rights;
            if (source.Archive is { } baseline)
            {
                var inventory = await content.ReadAsync(baseline.Origin, baseline.Image.DocumentId, token).ConfigureAwait(false);
                var fresh = await properties.ReadAsync(baseline.Origin, baseline.Image.DocumentId, token).ConfigureAwait(false);
                var access = await admission.ReadRightsAsync(baseline.Image.DocumentId, token).ConfigureAwait(false);
                if (!access.Succeeded || fresh is null || fresh.ActorId != actor) return OutputFactsReadResult.Unavailable();
                available &= baseline.Properties.HasSameRevision(fresh) && inventory?.Images.SingleOrDefault(x => x.ImageId == baseline.Image.ImageId) == baseline.Image;
                if (source.Overlays is not null) available &= source.Lease.Bytes == baseline.Image.Bytes && source.Lease.NativePages.Length == baseline.Image.Pages;
                rights = new(access.Value!.CanDownload, access.Value.CanEmail, access.Value.CanPrint);
            }
            else if (item.CapturedFacts.Source is LocalOutputSource { Provenance: OutputLocalProvenance.ScanFolder })
            {
                var access = await admission.ReadRightsAsync(null, token).ConfigureAwait(false);
                if (!access.Succeeded) return OutputFactsReadResult.Unavailable();
                rights = new(access.Value!.CanDownload, access.Value.CanEmail, false);
            }
            results.Add(item.CapturedFacts with { Available = available, Rights = rights });
        }
        return OutputFactsReadResult.Completed(results.ToImmutable());
    }
    /// <inheritdoc />
    public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) =>
        draft.ActorId == actor && Matches(draft.Attachments) ? ReadFactsCoreAsync(draft.Attachments, token) : ValueTask.FromResult(OutputFactsReadResult.Unavailable());
    /// <inheritdoc />
    public async ValueTask<OutputFactsReadResult> ReadAsync(OutputPlanItem item, CancellationToken token)
    {
        if (sealedSelection is null || !sealedSelection.Items.Any(x => x.IsSelected && x.CapturedFacts == item.ReviewedFacts)) return OutputFactsReadResult.Unavailable();
        var all = await ReadFactsCoreAsync(sealedSelection, token).ConfigureAwait(false);
        return all.Status == OutputFactsReadStatus.Completed ? OutputFactsReadResult.Completed([.. all.Facts.Where(x => x.ItemId == item.ReviewedFacts.ItemId)]) : all;
    }
}
