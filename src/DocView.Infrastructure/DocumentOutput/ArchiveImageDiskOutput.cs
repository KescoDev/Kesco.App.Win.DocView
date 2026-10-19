using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;

namespace DocView.Infrastructure;

/// <summary>Реальный архивный дисковый вывод с существующими источниками, полномочиями Download, аудитом, отметкой и публикатором.</summary>
/// <remarks>Provider/content/property/admission ports are borrowed. This owner retains all original/finished leases,
/// publisher registrations and audit observations until observed cleanup. One captured inventory, at most sixteen
/// images, one submission; no fallback, source overwrite, full-file UI buffering or automatic audit replay.</remarks>
public sealed partial class ArchiveImageDiskOutput(ProcessEditingArtifactProvider provider, IDocumentContentReader content,
    DocumentPropertyService properties, DocumentReleaseAdmission admission, int employeeId, string machineName,
    IDocumentLinkTreeReader? links = null, EditingDownloadPreparation? editing = null,
    DocumentEditingOwnerRegistry? editingOwners = null, ILogger<DiskOutputWorkflow>? logger = null,
    string? networkWorkerExecutable = null) : IArchiveImageDiskOutput
{
    private readonly LocalDiskOutputPublisher publisher = new(logger: logger);
    private NetworkDiskOutputPublisher? networkPublisher;
    private DiskOutputRequest? capturedNetworkRequest;
    private readonly List<IEditingArtifactLease> originals = [];
    private ImmutableArray<ArchiveDiskOutputChoice> choices;
    private IAsyncDisposable? destination;
    private AuditedArchiveDiskOutputSource? source;
    private DiskOutputWorkflow? workflow;
    private bool submitted, disposed;
    private readonly SemaphoreSlim operation = new(1, 1);

    /// <inheritdoc />
    public async Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadChoicesAsync(DocumentReadContext origin, ImmutableArray<int> documentIds, CancellationToken token)
    {
        if (origin is null or SimulatorDocumentContext || documentIds.IsDefaultOrEmpty || documentIds.Length > 16 ||
            documentIds.Any(id => id <= 0) || documentIds.Distinct().Count() != documentIds.Length)
            throw new ArgumentException("Explicit native document inventory required.");
        await operation.WaitAsync(token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!choices.IsDefault || submitted) throw new InvalidOperationException("Inventory already captured.");
            var values = ImmutableArray.CreateBuilder<ArchiveDiskOutputChoice>();
            foreach (int documentId in documentIds)
            {
                var before = await properties.ReadAsync(origin, documentId, deadline.Token).ConfigureAwait(false);
                var catalog = await content.ReadAsync(origin, documentId, deadline.Token).ConfigureAwait(false);
                var after = await properties.ReadAsync(origin, documentId, deadline.Token).ConfigureAwait(false);
                if (before is null || after is null || catalog is null || before.ActorId != employeeId || !before.HasSameRevision(after))
                    throw new DocumentContentException("Документ недоступен или изменился.");
                if (catalog.DocumentId != documentId || catalog.Images.Any(image => image.DocumentId != documentId || image.ImageId <= 0) ||
                    catalog.Images.Select(image => image.ImageId).Distinct().Count() != catalog.Images.Count)
                    throw new DocumentContentException("Не удалось подтвердить список изображений.");
                if (catalog.Images.Count > 16 - values.Count) throw new DocumentContentException("Выберите не более 16 изображений за одно сохранение.");
                foreach (var image in catalog.Images)
                {
                    if (editing is not null && (editing.Source.Baseline.Origin != origin || editing.Source.Baseline.Image != image)) continue;
                    values.Add(new(Guid.NewGuid(), origin, image, catalog.MainImageId, after));
                }
            }
            if (editing is not null && (values.Count != 1 || editingOwners is null))
                throw new DocumentContentException("Редакция изображения недоступна.");
            choices = values.ToImmutable(); return choices;
        }
        finally { operation.Release(); }
    }

    /// <inheritdoc />
    public async Task<DiskOutputBatchResult> ExecuteAsync(ArchiveDiskOutputInput input, CancellationToken token)
    {
        Guid operationId = Guid.NewGuid();
        var diagnostics = logger ?? NullLogger<DiskOutputWorkflow>.Instance;
        using var correlation = DiagnosticOperationScope.Begin(diagnostics, operationId);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length < 2 || string.IsNullOrWhiteSpace(input.Directory) ||
            employeeId <= 0 || string.IsNullOrWhiteSpace(machineName) || machineName.Length > DocumentReleaseAuditRequest.MaximumMachineLength ||
            input.Selected.IsDefaultOrEmpty || input.Selected.Length > 16 || input.Selected.Distinct().Count() != input.Selected.Length ||
            input.Pages.IsDefault || input.Pages.Any(page => page <= 0) || input.Pages.Distinct().Count() != input.Pages.Length ||
            !input.Pages.IsEmpty && input.Selected.Length != 1 || input.Format is { } format && !Enum.IsDefined(format) ||
            !Enum.IsDefined(input.Collision) || input.Names is null || input.Names.Count > input.Selected.Length ||
            input.Names.Any(pair => !input.Selected.Contains(pair.Key) || !OutputPlanBuilder.IsRequestedBaseNameValid(pair.Value)))
            throw new ArgumentException("Invalid native output capture.");
        await operation.WaitAsync(token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            try { NativeOutputDiagnosticEvents.Stage(diagnostics, operationId, NativeOutputDiagnosticStep.CaptureSource); } catch { }
            ObjectDisposedException.ThrowIf(disposed, this);
            if (submitted || choices.IsDefault || input.Selected.Any(id => !choices.Any(choice => choice.Id == id)))
                throw new InvalidOperationException("Capture unavailable or already submitted.");
            submitted = true;
            if (input.Collision == DiskOutputCollisionIntent.Replace)
            {
                // Перезапись назначения не должна попадать в исходную архивную папку. Локальный издатель отклоняет
                // предков с точками повторного анализа; неизвестные и UNC-псевдонимы архива не позволяют безопасно установить это полномочие.
                if (content is not IArchiveLocationProvider locations) throw new DocumentContentException("Не удалось проверить расположение исходного архива.");
                string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(input.Directory));
                foreach (var choice in choices.Where(choice => input.Selected.Contains(choice.Id)))
                {
                    var copies = await locations.ReadAsync(choice.Origin, choice.Image.DocumentId, choice.Image.ImageId, deadline.Token).ConfigureAwait(false);
                    if (copies is null || copies.Count == 0) throw new DocumentContentException("Исходное изображение недоступно.");
                    foreach (var copy in copies)
                    {
                        if (!Path.IsPathFullyQualified(copy.Root) || copy.Root.StartsWith("\\\\", StringComparison.Ordinal))
                            throw new DocumentContentException("Замена файла недоступна для этого расположения архива. Выберите сохранение копии.");
                        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root));
                        if (target.Equals(root, StringComparison.OrdinalIgnoreCase) || target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            throw new DocumentContentException("Нельзя заменять файлы в папке исходного архива.");
                    }
                }
            }
            IDiskOutputPublisher activePublisher; DiskOutputDestination destinationId;
            if (input.Directory.StartsWith("\\\\", StringComparison.Ordinal))
            {
                networkPublisher ??= new(networkWorkerExecutable ?? Environment.ProcessPath ?? throw new DocumentContentException("Сетевой помощник недоступен."), logger: logger);
                var registered = await networkPublisher.RegisterDestinationAsync(input.Directory, input.ConfirmedNetwork, deadline.Token).ConfigureAwait(false);
                destination = registered; destinationId = registered.Destination; activePublisher = networkPublisher;
            }
            else
            {
                var registered = await publisher.RegisterDestinationAsync(input.Directory, input.ConfirmedLocal, deadline.Token).ConfigureAwait(false);
                destination = registered; destinationId = registered.Destination; activePublisher = publisher;
            }
            var items = ImmutableArray.CreateBuilder<OutputSelectionItem>();
            var fresh = new Dictionary<Guid, (DocumentImageMetadata Image, IEditingArtifactLease Lease)>();
            var leases = new Dictionary<Guid, IEditingArtifactLease>();
            var prepared = editing is null ? null : new Dictionary<Guid, (long Revision, IEditingArtifactLease Lease)>();
            foreach (Guid id in input.Selected)
            {
                var choice = choices.Single(value => value.Id == id);
                var rights = await admission.ReadRightsAsync(choice.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                if (!rights.Succeeded || !rights.Value!.CanDownload) throw new DocumentContentException("Нет права сохранения из архива.");
                var current = await content.ReadAsync(choice.Origin, choice.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                var currentProperties = await properties.ReadAsync(choice.Origin, choice.Image.DocumentId, deadline.Token).ConfigureAwait(false);
                if (current is null || current.Images.SingleOrDefault(image => image.ImageId == choice.Image.ImageId) != choice.Image || current.MainImageId != choice.MainImageId)
                    throw new DocumentContentException("Выбранное изображение изменилось.");
                if (currentProperties is null || !choice.Properties.HasSameRevision(currentProperties))
                    throw new DocumentContentException("Реквизиты выбранного документа изменились.");
                // Поставщик использует это как точное описание чтения, а не разрешение редактирования. Скачивание остаётся отдельным.
                var lease = await provider.OpenSourceAsync(new(choice.Origin, choice.Image, choice.Properties), deadline.Token).ConfigureAwait(false);
                originals.Add(lease); fresh.Add(id, (choice.Image, lease));
                long revision = 0;
                if (editing is not null)
                {
                    if (input.Selected.Length != 1 || editing.Source.Baseline.Image != choice.Image ||
                        !editing.Source.Baseline.Properties.HasSameRevision(currentProperties))
                        throw new DocumentContentException("Редакция изображения изменилась.");
                    lease = await editing.PrepareAsync(editingOwners!, deadline.Token).ConfigureAwait(false);
                    revision = editing.Source.GraphRevision;
                    prepared!.Add(id, (revision, lease));
                }
                leases.Add(id, lease);
                var pages = Enumerable.Range(0, lease.NativePages.Length).Select(index => new EditingPage(Guid.NewGuid(), lease.Id,
                    index, lease.NativePages[index], new(0), lease.NativePages[index].Bounds)).ToImmutableArray();
                var selectedPages = input.Pages.IsEmpty ? pages : input.Pages.Select(page => page <= pages.Length ? pages[page - 1] :
                    throw new DocumentContentException("Номер страницы вне изображения.")).ToImmutableArray();
                var targetFormat = input.Format ?? lease.PreferredOutput;
                bool supported = targetFormat != EditingOutputFormat.Pdf || selectedPages.Length <= 1024;
                var facts = new OutputItemFacts(id, new ArchiveOutputSource(choice.Image.DocumentId, choice.Image.ImageId), Guid.NewGuid(),
                    revision, true, new(true, rights.Value.CanEmail, rights.Value.CanPrint), new(supported, false, false));
                var graph = new DocumentEditingSnapshot(revision, selectedPages, targetFormat, false, false, false, false);
                string automatic = LocalImageDiskOutput.AutomaticName(choice.Properties.Values.Name);
                input.Names.TryGetValue(id, out string? requestedName);
                items.Add(new(facts, true, new(choice.Properties.Values.Name, requestedName, string.IsNullOrEmpty(requestedName), automatic,
                    choice.MainImageId == choice.Image.ImageId, current.Images.ToList().FindIndex(image => image.ImageId == choice.Image.ImageId), choice.Image.Format.ToLowerInvariant()),
                    OutputContentKind.Paged, graph, [new(lease.Id, lease.NativePages.Length)], OutputPageChoice.All, []));
            }
            var selection = new OutputSelection(OutputTransport.Download, input.Reason, items.ToImmutable());
            var built = OutputPlanBuilder.Build(selection, selection.Items.Select(item => item.CapturedFacts).ToImmutableArray());
            if (built.Plan is not { } plan) throw new DocumentContentException("Проверьте причину, страницы и параметры сохранения.");
            var request = new DiskOutputRequest(operationId, plan, destinationId, input.Collision);
            if (networkPublisher is not null) capturedNetworkRequest = request;
            var factsReader = new ArchiveDiskReleaseFacts(provider, content, admission, choices.Single(choice => choice.Id == input.Selected[0]).Origin, fresh,
                choices.Where(choice => input.Selected.Contains(choice.Id)).ToDictionary(choice => choice.Id, choice => choice.Origin), prepared);
            source = new(provider, request, factsReader, admission, leases, employeeId, machineName, input.Directory, diagnostics);
            workflow = new(source, activePublisher, factsReader, logger: logger);
            var result = await workflow.ExecuteAsync(request, deadline.Token).ConfigureAwait(false);
            outcome = result.Items.Any(item => item.Publication.Status == DiskOutputStatus.Unknown) ? "Unconfirmed" : "Observed";
            return result;
        }
        catch (OperationCanceledException) { outcome = token.IsCancellationRequested ? "Cancelled" : "TimedOut"; throw; }
        catch (Exception error)
        {
            try { NativeOutputDiagnosticEvents.Failed(diagnostics, operationId, NativeOutputDiagnosticStep.CaptureSource, error.GetType().Name, error); } catch { }
            throw;
        }
        finally
        {
            operation.Release();
            try { NativeOutputDiagnosticEvents.Ended(diagnostics, operationId, NativeOutputDiagnosticStep.CaptureSource, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }

    /// <inheritdoc />
    public async Task<bool> RecoverCleanupAsync(CancellationToken token)
    {
        await operation.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (workflow is null) return true;
            token.ThrowIfCancellationRequested();
            if (networkPublisher is not null && capturedNetworkRequest is { } capture)
                foreach (var item in capture.Plan.Items)
                    _ = await networkPublisher.ReconcileAsync(capture.OperationId, item.ReviewedFacts.ItemId, token).ConfigureAwait(false);
            var result = await workflow.RecoverCleanupAsync().ConfigureAwait(false);
            return result.Issue == DiskOutputIssue.None;
        }
        finally { operation.Release(); }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await operation.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            if (workflow is not null) await workflow.DisposeAsync().ConfigureAwait(false);
            if (source is not null) await source.DisposeAsync().ConfigureAwait(false);
            if (editing is not null) await editing.DisposeAsync().ConfigureAwait(false);
            foreach (var lease in originals.ToArray()) { await lease.DisposeAsync().ConfigureAwait(false); originals.Remove(lease); }
            if (destination is not null) await destination.DisposeAsync().ConfigureAwait(false);
            if (networkPublisher is not null) await networkPublisher.DisposeAsync().ConfigureAwait(false);
            await publisher.DisposeAsync().ConfigureAwait(false); disposed = true;
        }
        finally { operation.Release(); }
    }
}
