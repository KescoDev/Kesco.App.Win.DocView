using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

public sealed partial class ImageOutputWorkspace
{
    private LocalDiskOutputPublisher? publisher;
    private NetworkDiskOutputPublisher? network;
    private IAsyncDisposable? destination;
    private string? preparedDirectory;
    private DiskOutputDestination? preparedTarget;
    private IDiskOutputPublisher? preparedPublisher;
    private DiskOutputCollisionIntent preparedCollision;
    private OutputSelection? preparedSelection;
    private DiskOutputWorkflow? diskWorkflow;
    private IAsyncDisposable? diskSource;
    private readonly List<IArchiveMailFinishedHold> mailHolds = [];
    private readonly List<IEditingArtifactLease> outputs = [];
    private readonly List<IDiskOutputArtifactLease> diskHolds = [];
    /// <inheritdoc />
    public async Task PrepareDestinationAsync(string directory, OutputSelection selection, DiskOutputCollisionIntent collision, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireEditable();
            if (selection.Transport != OutputTransport.Download || selection.Items.IsDefault || !Enum.IsDefined(collision)) throw new DocumentContentException("Проверьте выбранные файлы.");
            if (collision == DiskOutputCollisionIntent.Replace)
                await ValidateReplaceSourceExclusionAsync(directory, selection, token).ConfigureAwait(false);
            if (preparedDirectory == directory && destination is not null) { preparedCollision = collision; preparedSelection = selection; return; }
            if (destination is not null) { await destination.DisposeAsync().ConfigureAwait(false); destination = null; preparedTarget = null; preparedPublisher = null; }
            if (directory.StartsWith("\\\\", StringComparison.Ordinal))
            {
                network ??= new(Environment.ProcessPath ?? throw new DocumentContentException("Сетевой помощник недоступен."), logger: logs.CreateLogger<DiskOutputWorkflow>());
                var registered = await network.RegisterDestinationAsync(directory, true, token).ConfigureAwait(false);
                destination = registered; preparedTarget = registered.Destination; preparedPublisher = network;
            }
            else
            {
                await Task.Run(() => ValidateLocalDestination(directory), token).ConfigureAwait(false);
                publisher ??= new(logger: logs.CreateLogger<DiskOutputWorkflow>());
                var registered = await publisher.RegisterDestinationAsync(directory, true, token).ConfigureAwait(false);
                destination = registered; preparedTarget = registered.Destination; preparedPublisher = publisher;
            }
            preparedDirectory = directory; preparedCollision = collision; preparedSelection = selection;
        }
        catch (DiskOutputFilesystemException) { throw new DocumentContentException("Папка недоступна или не поддерживается. Выберите существующую папку."); }
        finally { gate.Release(); }
    }
    private async Task ValidateReplaceSourceExclusionAsync(string directory, OutputSelection selection, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new DocumentContentException("Укажите полный путь к папке.");
        if (directory.StartsWith("\\\\", StringComparison.Ordinal)) throw new DocumentContentException("Замена в сетевой папке недоступна. Сохраните копию под новым именем.");
        if (content is not IArchiveLocationProvider locations) throw new DocumentContentException("Не удалось проверить расположение исходного архива.");
        string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        foreach (var item in selection.Items.Where(x => x.IsSelected))
        {
            if (!sources.TryGetValue(item.CapturedFacts.ItemId, out var source) || source.Archive is not { } archive)
                throw new DocumentContentException("Для внешних файлов выберите сохранение копии под новым именем.");
            var copies = await locations.ReadAsync(archive.Origin, archive.Image.DocumentId, archive.Image.ImageId, token).ConfigureAwait(false);
            if (copies is null || copies.Count == 0 || copies.Count > DocumentContentCatalog.MaximumCopies) throw new DocumentContentException("Исходное изображение недоступно.");
            foreach (var copy in copies)
            {
                if (!Path.IsPathFullyQualified(copy.Root) || copy.Root.StartsWith("\\\\", StringComparison.Ordinal))
                    throw new DocumentContentException("Не удалось безопасно проверить папку исходного архива. Сохраните копию под новым именем.");
                string sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(copy.Root));
                string descendants = Path.EndsInDirectorySeparator(sourceRoot) ? sourceRoot : sourceRoot + Path.DirectorySeparatorChar;
                if (target.Equals(sourceRoot, StringComparison.OrdinalIgnoreCase) || target.StartsWith(descendants, StringComparison.OrdinalIgnoreCase))
                    throw new DocumentContentException("Нельзя заменять файлы в папке исходного архива.");
            }
        }
    }
    /// <inheritdoc />
    public async Task<DiskOutputBatchResult> SaveAsync(string directory, DiskOutputCollisionIntent collision, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closing || submitted || sealedSelection is not { Transport: OutputTransport.Download } selection)
                throw new DocumentContentException("Набор уже обработан или недоступен.");
            var review = OutputPlanReview.Review(selection, await ReadFactsCoreAsync(selection, token).ConfigureAwait(false), token);
            if (review.Plan is not { } plan) throw new DocumentContentException("Права или исходные изображения изменились.");
            if (preparedDirectory != directory || preparedTarget is null || preparedPublisher is null || destination is null || preparedCollision != collision ||
                !ReferenceEquals(preparedSelection, selection))
                throw new DocumentContentException("Выберите существующую папку назначения.");
            submitted = true;
            var request = new DiskOutputRequest(Guid.NewGuid(), plan, preparedTarget.Value, collision);
            IDiskOutputArtifactSource preparation;
            if (plan.Items.All(x => x.ReviewedFacts.Source is ArchiveOutputSource))
            {
                var audited = new AuditedArchiveDiskOutputSource(provider, request, this, admission,
                    plan.Items.ToDictionary(x => x.ReviewedFacts.ItemId, x => sources[x.ReviewedFacts.ItemId].Lease),
                    actor, machine, directory, logs.CreateLogger<DiskOutputWorkflow>(), OverlaysFor);
                diskSource = audited; preparation = audited;
            }
            else preparation = new MixedDiskSource(this, request, directory);
            diskWorkflow = new(preparation, preparedPublisher, this, logger: logs.CreateLogger<DiskOutputWorkflow>());
            return await diskWorkflow.ExecuteAsync(request, token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    private static void ValidateLocalDestination(string directory)
    {
        if (!Path.IsPathFullyQualified(directory)) throw new DocumentContentException("Укажите полный путь к существующей папке.");
        string target = Path.GetFullPath(directory);
        var drive = new DriveInfo(Path.GetPathRoot(target)!);
        if (drive.DriveType != DriveType.Fixed || !drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
            throw new DocumentContentException("Выберите папку на поддерживаемом локальном диске.");
        foreach (string variable in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } sync && Path.IsPathFullyQualified(sync))
            {
                string syncRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sync));
                if (target.Equals(syncRoot, StringComparison.OrdinalIgnoreCase) || target.StartsWith(syncRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new DocumentContentException("Выберите папку вне облачной синхронизации.");
            }
    }
    private static DocumentEditingSnapshot Graph(OutputPlanItem item) => new(item.ReviewedFacts.EditingRevision,
        item.Pages, item.Format!.Value, false, false, false, false, item.Annotations);
    private static DocumentSaveArtifact Descriptor(IEditingArtifactLease lease) => new(lease.Id, lease.PreferredOutput,
        lease.NativePages.Length, lease.Bytes, lease.Sha256);
    /// <inheritdoc />
    public async ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (closing || submitted || request.Draft.ActorId != actor || !Matches(request.Draft.Attachments))
                throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            var reviewed = await ReviewMailAsync(request.Draft, token).ConfigureAwait(false);
            if (reviewed.Plan is null || System.Text.Json.JsonSerializer.Serialize(request.Plan) != System.Text.Json.JsonSerializer.Serialize(reviewed.Plan))
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            submitted = true;
            ImmutableArray<MailAuditRow> rows = [];
            var archiveSelection = request.Draft.Attachments with { Items = [.. request.Draft.Attachments.Items.Where(x => x.IsSelected && x.CapturedFacts.Source is ArchiveOutputSource)] };
            if (!archiveSelection.Items.IsEmpty)
            {
                if (mailAudit is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                var archiveReview = OutputPlanReview.Review(archiveSelection, await ReadFactsCoreAsync(archiveSelection, token).ConfigureAwait(false), token);
                if (archiveReview.Plan is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
                rows = await mailAudit.CreateAsync(new(request.Draft with { Attachments = archiveSelection }, archiveReview.Plan), token).ConfigureAwait(false);
            }
            else if (mailAudit is not null) await mailAudit.CaptureLocalOnlyAsync(request, token).ConfigureAwait(false);
            if (request.Plan.Items.IsEmpty) return new PreparedEmptyMail(request);
            var bindings = ImmutableArray.CreateBuilder<(Guid, DocumentSaveArtifact)>();
            foreach (var item in request.Plan.Items)
            {
                var before = await ReviewMailAsync(request.Draft, token).ConfigureAwait(false);
                if (before.Plan is null) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                var source = sources[item.ReviewedFacts.ItemId]; IEditingArtifactLease output;
                if (item.ReviewedFacts.Source is ArchiveOutputSource archive)
                {
                    int logId = rows.Where(x => x.ItemId == item.ReviewedFacts.ItemId).OrderBy(x => x.RecipientIndex).Last().LogEmailId;
                    output = await provider.PrepareMarkedNativeOutputAsync(Graph(item), [source.Lease], new(logId, archive.ImageId, actor, "E"), OverlaysFor(item), token).ConfigureAwait(false);
                }
                else output = await provider.PrepareNativeOutputAsync(Graph(item), [source.Lease], token).ConfigureAwait(false);
                outputs.Add(output); bindings.Add((item.ReviewedFacts.ItemId, Descriptor(output)));
            }
            var final = await ReviewMailAsync(request.Draft, token).ConfigureAwait(false);
            if (final.Plan is null) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var hold = await provider.AcquireMailFinishedAsync(bindings.ToImmutable(), token).ConfigureAwait(false);
            mailHolds.Add(hold); return new PreparedMail(request, hold);
        }
        finally { gate.Release(); }
    }
    private async ValueTask<OutputPlanResult> ReviewMailAsync(MailDraft draft, CancellationToken token)
    {
        var facts = await ReadFactsCoreAsync(draft.Attachments, token).ConfigureAwait(false);
        return draft.ConfirmedWithoutAttachments && facts.Status == OutputFactsReadStatus.Completed && facts.Facts.IsEmpty
            ? OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(draft.Attachments) : OutputPlanReview.Review(draft.Attachments, facts, token);
    }
    private sealed class PreparedEmptyMail(MailPreparationRequest request) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ImmutableArray<MailAttachmentRead> Attachments => [];
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
    private sealed class PreparedMail(MailPreparationRequest request, IArchiveMailFinishedHold hold) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public DeliveryIssue PreparationIssue => hold.Issue;
        public ImmutableArray<MailAttachmentRead> Attachments { get; } = [.. hold.Artifacts.Select(x => new MailAttachmentRead(x.ItemId, x.Content, x.Length, x.ContentType))];
        public ValueTask ReleaseAsync(CancellationToken token) => hold.ReleaseAsync(token);
    }
    private sealed class MixedDiskSource(ImageOutputWorkspace owner, DiskOutputRequest request, string directory) : IDiskOutputArtifactSource
    {
        private readonly HashSet<Guid> attempted = [];
        public async ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(DiskOutputPreparationRequest preparation, CancellationToken token)
        {
            if (!ReferenceEquals(preparation.Request, request) || !request.Plan.Items.Any(x => ReferenceEquals(x, preparation.Item)) ||
                !attempted.Add(preparation.Item.ReviewedFacts.ItemId)) return DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(DiskOutputIssue.ProtocolViolation);
            var item = preparation.Item;
            var current = await owner.ReadAsync(item, token).ConfigureAwait(false);
            if (current.Status != OutputFactsReadStatus.Completed || current.Facts.Length != 1)
                return DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(DiskOutputIssue.FactsUnavailable);
            var issue = DiskOutputReleaseReview.Check(item, current.Facts[0]);
            if (issue != DiskOutputIssue.None) return DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(issue);
            DiskArchivePreparation? audit = null; IEditingArtifactLease output;
            var source = owner.sources[item.ReviewedFacts.ItemId].Lease;
            if (item.ReviewedFacts.Source is ArchiveOutputSource archive)
            {
                var admitted = await owner.ReleaseAdmission.AdmitArchiveAsync(archive.DocumentId, archive.ImageId,
                    owner.MachineName, directory, request.Plan.RawReason, token).ConfigureAwait(false);
                if (admitted.Status != DocumentReleaseAuditStatus.Admitted) return DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(DiskOutputIssue.AuditAdmissionMissing);
                audit = new(archive.DocumentId, archive.ImageId, admitted.AdmissionId!.Value);
                output = await owner.ArtifactProvider.PrepareMarkedNativeOutputAsync(Graph(item), [source], new(audit.LogDownloadId, archive.ImageId, owner.ActorId), owner.OverlaysFor(item), token).ConfigureAwait(false);
            }
            else output = await owner.ArtifactProvider.PrepareNativeOutputAsync(Graph(item), [source], token).ConfigureAwait(false);
            owner.outputs.Add(output);
            await using var borrow = await owner.ArtifactProvider.BorrowFinishedSaveArtifactAsync(Descriptor(output), token).ConfigureAwait(false);
            var lease = borrow.Transfer((stream, length, release) => audit is null ? FinishedDiskOutputArtifact.BorrowLocal(preparation, stream, length, release)
                : FinishedDiskOutputArtifact.BorrowArchive(preparation, stream, length, audit, release));
            owner.diskHolds.Add(lease); return DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(lease);
        }
    }
    // Primary-constructor dependencies remain encapsulated; nested technical bridges never receive UI/path authority.
    private ProcessEditingArtifactProvider ArtifactProvider => provider;
    private DocumentReleaseAdmission ReleaseAdmission => admission;
    private int ActorId => actor;
    private string MachineName => machine;
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        closing = true;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (diskWorkflow is not null) await diskWorkflow.DisposeAsync().ConfigureAwait(false);
            if (diskSource is not null) await diskSource.DisposeAsync().ConfigureAwait(false);
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            foreach (var hold in diskHolds.ToArray()) { await hold.ReleaseAsync(deadline.Token).ConfigureAwait(false); diskHolds.Remove(hold); }
            foreach (var hold in mailHolds.ToArray()) { await hold.ReleaseAsync(deadline.Token).ConfigureAwait(false); mailHolds.Remove(hold); }
            foreach (var output in outputs.ToArray()) { await output.DisposeAsync().ConfigureAwait(false); outputs.Remove(output); }
            foreach (var item in items) if (item.Editor is not null) await item.Editor.DisposeAsync().ConfigureAwait(false);
            foreach (var capture in captures.ToArray()) { await capture.DisposeAsync().ConfigureAwait(false); captures.Remove(capture); }
            foreach (var lease in leases.ToArray()) { await lease.DisposeAsync().ConfigureAwait(false); leases.Remove(lease); }
            overlayBytes = 0; sources.Clear(); items.Clear();
            if (destination is not null) await destination.DisposeAsync().ConfigureAwait(false);
            if (network is not null) await network.DisposeAsync().ConfigureAwait(false);
            if (publisher is not null) await publisher.DisposeAsync().ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
}
