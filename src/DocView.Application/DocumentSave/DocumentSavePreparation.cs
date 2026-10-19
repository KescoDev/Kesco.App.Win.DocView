using System.Collections.Immutable;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Подготавливает явно выбранный локальный файл, зарегистрированный факс или точный общий черновик через управляемые изолированные кодеки вывода.</summary>
/// <remarks>Called by DocumentSaveCoordinator after admission and journal creation. The picker token is consumed
/// once; source/output leases remain owned until ReleaseAsync after a proven abort or required completion.
/// An unknown dispatch retains them until recovery or an independently verified stand-only durable handoff.
/// Sixteen operations bound retained metadata/leases; the injected artifact
/// provider independently bounds files, bytes and native processes. This adapter never touches SQL or clears dirty.
/// Composition must keep the provider alive while unresolved operations remain, and provide durable recovery
/// transfer before enabling desktop/native Save. Shared drafts use their existing queue/registry reservation;
/// no borrowed PreparedOutput, graph mutation or late revision is treated as the captured source.</remarks>
/// <remarks>Explicit page remainders transfer to a separate bounded owner while the same editing consumer
/// borrows source leases. This preparer's cleanup never disposes that output; the composition must resolve
/// it explicitly before artifact-provider shutdown. A missing remainder owner rejects preparation.</remarks>
public sealed class DocumentSavePreparation(IEditingArtifactProvider artifacts, IEditingArtifactOutputPreparer outputs,
    ILogger<DocumentSavePreparation> logger, DocumentEditingOwnerRegistry? editingOwners = null,
    DocumentSaveRemainders? remainders = null, IDocumentSaveFaxSourceReader? faxSources = null,
    DocumentAcquisitionEditingOwners? acquisitionOwners = null) : IDocumentSavePreparation
{
    private const int MaximumOperations = 16;
    private readonly IEditingArtifactProvider artifactProvider = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
    private readonly IEditingArtifactOutputPreparer outputPreparer = outputs ?? throw new ArgumentNullException(nameof(outputs));
    private readonly ILogger<DocumentSavePreparation> diagnostics = logger ?? throw new ArgumentNullException(nameof(logger));
    // Protects operation admission, cleanup ownership and alias detection; no IO or callbacks execute under this lock.
    private readonly object sync = new();
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly HashSet<IEditingArtifactLease> owned = new(ReferenceEqualityComparer.Instance);

    private sealed class Entry(DocumentSavePreparation owner, DocumentSaveRequest request) : IDocumentSaveArtifactReceiver
    {
        internal DocumentSaveRequest Request { get; } = request;
        internal TaskCompletionSource<DocumentSaveArtifact> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<IEditingArtifactLease> Leases { get; } = [];
        internal Task Execution { get; set; } = Task.CompletedTask;
        internal Task? Cleanup { get; set; }
        internal bool Releasing { get; set; }
        public void Retain(IEditingArtifactLease lease) => owner.Register(this, lease);
        public void RetainRemainder(IEditingArtifactLease lease) => owner.RemainderOwner.Retain(Request.OperationId, lease);
        public void SealRemainder(IEditingArtifactLease lease, DocumentSaveArtifact selected, DocumentSaveArtifact remainder) =>
            owner.RemainderOwner.Seal(Request.OperationId, lease, selected, remainder);
    }
    private DocumentSaveRemainders RemainderOwner => remainders ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);

    /// <inheritdoc />
    public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); token.ThrowIfCancellationRequested();
        if (request.Source is EditingDocumentSaveSource && editingOwners is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        if (request.Source is AcquiredFaxDocumentSaveSource && faxSources is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        if (request.Source is EditedAcquiredFaxDocumentSaveSource && acquisitionOwners is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        lock (sync)
        {
            if (entries.TryGetValue(request.OperationId, out var previous))
            {
                if (previous.Request != request) throw new ArgumentException("Save identity belongs to another captured request.", nameof(request));
                if (previous.Releasing) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                return previous.Completion.Task;
            }
            if (entries.Count >= MaximumOperations) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            if (request.Selection.RetainPageRemainder) RemainderOwner.Reserve(request);
            var entry = new Entry(this, request); entries.Add(request.OperationId, entry);
            // Собственная задача также строит потенциально 100,000 записей метаданных страниц вне контекста интерфейса вызывающего.
            // Она всегда выполняет обработчик завершения, включая отмену до первого запроса неуправляемого кода.
            entry.Execution = Task.Run(() => PrepareOwnedAsync(entry, token));
            return entry.Completion.Task;
        }
    }

    /// <summary>Дожидается подготовки перед освобождением источников только этой операции; отменённый наблюдатель не оставляет очистку бесхозной.</summary>
    /// <remarks>The coordinator calls this only after no dispatch or confirmed required completion. Stand shutdown
    /// may also call it after TransferStandSubsetsForShutdownAsync verifies an independent durable stage;
    /// that handoff preserves the journal, stage and unresolved result. Cleanup has one
    /// owned task shared by callers; failed disposal retains each failed lease and can be explicitly observed/retried.
    /// Provider disposal itself has a finite worker deadline. No source user file or archive object is deleted.</remarks>
    public Task ReleaseAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An operation identity is required.", nameof(operationId));
        token.ThrowIfCancellationRequested(); Task cleanup;
        lock (sync)
        {
            if (!entries.TryGetValue(operationId, out var entry)) return Task.CompletedTask;
            entry.Releasing = true;
            if (entry.Cleanup is null || entry.Cleanup.IsFaulted)
                entry.Cleanup = Task.Run(() => ReleaseOwnedAsync(entry));
            cleanup = entry.Cleanup;
        }
        return cleanup.WaitAsync(token);
    }

    /// <summary>Перед завершением среды передаёт завершившие работу подготовки общего редактирования стенда их независимо проверенным устойчивым промежуточным файлам.</summary>
    /// <remarks>Only StandDocumentSaveRuntime calls this after desktop commands and views drain. The first
    /// result remains unknown/partial: no journal, dispatch, finalization or stage cleanup is performed.
    /// Native and other preparations are untouched. The historical method name also covers full-page captures.
    /// Exact journal/artifact/target/backend agreement and
    /// physical stage verification are required before temporary output leases can be released. The separate
    /// remainder owner still verifies/transfers its own durable companion. Active encoding, missing evidence
    /// and failed disposal retain ownership for explicit retry. Caller owns the task; no UI context is required.</remarks>
    public async Task TransferStandSubsetsForShutdownAsync(IDocumentSaveJournal journal, IDocumentSaveStageVerifier staging, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(journal); ArgumentNullException.ThrowIfNull(staging);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var requestScope = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var transferToken = requestScope.Token;
        Entry[] retained;
        lock (sync) retained = entries.Values.Where(entry =>
            entry.Request.Source is EditingDocumentSaveSource { Baseline.Origin: SimulatorDocumentContext }).ToArray();
        foreach (var entry in retained)
        {
            transferToken.ThrowIfCancellationRequested();
            if (!entry.Execution.IsCompleted || !entry.Completion.Task.IsCompletedSuccessfully)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            var artifact = await entry.Completion.Task.ConfigureAwait(false);
            var request = entry.Request;
            var observed = await journal.ReadAsync(request.OperationId, transferToken).ConfigureAwait(false) ??
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            DocumentSaveJournalRules.Validate(observed);
            var expected = request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Source.CapturedEditingBaseline() is { } baseline
                ? new DocumentSaveExpectedImage(baseline.Image.PrintedFormId, baseline.Image.OriginalStorageId, false)
                : new DocumentSaveExpectedImage(request.Intent.PrintedFormId, request.Intent.OriginalStorageId ?? 0,
                    request.Intent.MakeMain || request.Intent.Mode == DocumentSaveMode.NewDocument);
            if (observed.OperationId != request.OperationId || observed.ActorId != request.ActorId ||
                observed.ArchiveId != request.Intent.ArchiveId || observed.Mode != request.Intent.Mode ||
                observed.TargetDocumentId != request.Intent.DocumentId || observed.TargetImageId != request.Intent.ImageId ||
                observed.Required != request.Required || observed.Artifact != artifact || observed.Backend != DocumentSaveBackend.SimulatorArchive ||
                observed.ExpectedImage != expected)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (observed.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted))
            {
                if (observed.StageToken is null || observed.Phase is not (DocumentSavePhase.Staged or DocumentSavePhase.DispatchIntent or
                    DocumentSavePhase.ServerReturned or DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                await staging.VerifyAsync(request.OperationId, new(observed.StageToken.Value, observed.ArchiveId, artifact), transferToken).ConfigureAwait(false);
            }
            await ReleaseAsync(request.OperationId, transferToken).ConfigureAwait(false);
        }
    }

    /// <summary>Перед остановкой поставщика передаёт завершившие работу реальные подготовки исходному владельцу устойчивого артефакта.</summary>
    /// <remarks>Composition first drains the coordinator and views. Unknown dispatch requires an exact durable
    /// journal and independently sealed source. Only temporary leases are released, never archive files, durable
    /// evidence, dirty state or replay authority. A server move of Temp does not invalidate the private source.
    /// Remainders need their separate owner and are refused here. Failure retains ownership for explicit retry.</remarks>
    public async Task TransferNativeForShutdownAsync(IDocumentSaveJournal journal, IDurableDocumentSaveArtifactVerifier durable, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(journal); ArgumentNullException.ThrowIfNull(durable);
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        Entry[] retained;
        lock (sync) retained = entries.Values.Where(entry => entry.Request.DestinationOrigin is not SimulatorDocumentContext &&
            entry.Request.Source.CapturedEditingBaseline()?.Origin is not SimulatorDocumentContext).ToArray();
        foreach (var entry in retained)
        {
            var request = entry.Request;
            if (!entry.Execution.IsCompleted || request.Selection.RetainPageRemainder && remainders is null)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            var observed = await journal.ReadAsync(request.OperationId, deadline.Token).ConfigureAwait(false) ??
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
            DocumentSaveJournalRules.Validate(observed);
            var expected = request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Source.CapturedEditingBaseline() is { } baseline
                ? new DocumentSaveExpectedImage(baseline.Image.PrintedFormId, baseline.Image.OriginalStorageId, false)
                : new DocumentSaveExpectedImage(request.Intent.PrintedFormId, request.Intent.OriginalStorageId ?? 0,
                    request.Intent.MakeMain || request.Intent.Mode == DocumentSaveMode.NewDocument);
            if (observed.Backend != DocumentSaveBackend.NativeArchive || observed.ActorId != request.ActorId ||
                observed.ArchiveId != request.Intent.ArchiveId || observed.Mode != request.Intent.Mode ||
                observed.TargetDocumentId != request.Intent.DocumentId || observed.TargetImageId != request.Intent.ImageId ||
                observed.Required != request.Required || observed.ExpectedImage != expected)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (observed.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted))
            {
                if (!entry.Completion.Task.IsCompletedSuccessfully || observed.Artifact != await entry.Completion.Task.ConfigureAwait(false))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                await durable.VerifyAsync(request.OperationId, observed.Artifact!, deadline.Token).ConfigureAwait(false);
            }
            await ReleaseAsync(request.OperationId, deadline.Token).ConfigureAwait(false);
        }
    }

    /// <summary>Владеет локальным импортом и подготовкой средствами формата; выдаёт проверенное подтверждение только после совпадения всей ожидаемой геометрии.</summary>
    private async Task PrepareOwnedAsync(Entry entry, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (entry.Request.Source is PreparedRemainderDocumentSaveSource)
            {
                // Заимствование у отдельного владельца остатка; entry.Leases не должен освобождать этот заимствованный файл.
                var borrowed = RemainderOwner.LendReplacementArtifact(entry.Request);
                token.ThrowIfCancellationRequested(); entry.Completion.TrySetResult(borrowed); return;
            }
            if (entry.Request.Source is EditingDocumentSaveSource or EditedAcquiredFaxDocumentSaveSource)
            {
                var sharedOutput = entry.Request.Source is EditedAcquiredFaxDocumentSaveSource
                    ? await acquisitionOwners!.PrepareSaveOutputAsync(entry.Request, entry, token).ConfigureAwait(false)
                    : await editingOwners!.PrepareSaveOutputAsync(entry.Request, entry, token).ConfigureAwait(false);
                Validate(sharedOutput, token);
                var artifact = new DocumentSaveArtifact(sharedOutput.Id, sharedOutput.PreferredOutput, sharedOutput.NativePages.Length, sharedOutput.Bytes, sharedOutput.Sha256);
                artifact.Validate();
                if (entry.Request.Selection.RetainPageRemainder)
                    await RemainderOwner.PersistPreparedAsync(entry.Request.OperationId, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); entry.Completion.TrySetResult(artifact); return;
            }
            var source = entry.Request.Source is AcquiredFaxDocumentSaveSource acquisition
                ? await faxSources!.OpenAsync(acquisition, token).ConfigureAwait(false)
                : await artifactProvider.OpenImportAsync(((LocalDocumentSaveSource)entry.Request.Source).Selection, token).ConfigureAwait(false);
            Register(entry, source); Validate(source, token);
            if (entry.Request.Source is AcquiredFaxDocumentSaveSource captured &&
                (source.NativePages.Length != captured.Artifact.Pages || source.PreferredOutput != captured.Artifact.Format ||
                source.Bytes != captured.Artifact.Bytes || !string.Equals(source.Sha256, captured.Artifact.Sha256, StringComparison.OrdinalIgnoreCase)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            var graph = CreateGraph(entry.Request.Selection, source, token);
            var expected = graph.Pages.Select(page => EditingOutputGeometryPolicy.For(page, graph.Format)).ToImmutableArray();
            var output = await outputPreparer.PrepareNativeOutputAsync(graph, [source], token).ConfigureAwait(false);
            Register(entry, output); Validate(output, token);
            if (output.Id == source.Id || output.PreferredOutput != graph.Format || output.NativePages.Length != graph.Pages.Length)
                throw new InvalidDataException("Prepared output differs from the captured local selection.");
            for (int index = 0; index < expected.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                if (!EditingOutputGeometry.MatchesPrepared(output.NativePages[index], expected[index], graph.Format))
                    throw new InvalidDataException("Prepared output geometry differs from the captured local selection.");
            }
            var result = new DocumentSaveArtifact(output.Id, graph.Format, output.NativePages.Length, output.Bytes, output.Sha256);
            result.Validate(); token.ThrowIfCancellationRequested(); entry.Completion.TrySetResult(result);
        }
        catch (OperationCanceledException)
        {
            entry.Completion.TrySetCanceled(token.IsCancellationRequested ? token : new CancellationToken(true));
        }
        catch (Exception error)
        {
            // Координатор владеет наблюдением и классификацией. Не журналируем путь импорта и непроверенное сообщение ошибки.
            entry.Completion.TrySetException(error);
        }
    }

    /// <summary>Регистрирует переданное владение до проверки метаданных, отклоняя повторные ссылки без освобождения другого источника.</summary>
    private void Register(Entry entry, IEditingArtifactLease lease)
    {
        if (lease is null) throw new InvalidDataException("Native preparation returned no owned artifact.");
        lock (sync)
        {
            if (!owned.Add(lease)) throw new InvalidDataException("Native preparation returned an already owned artifact.");
            entry.Leases.Add(lease);
        }
    }

    /// <summary>Проверяет ограниченные неизменные метаданные источника и результата без открытия файлов; предпочтительный формат не считает кодировкой источника.</summary>
    private static void Validate(IEditingArtifactLease lease, CancellationToken token)
    {
        if (lease.Id == Guid.Empty || lease.NativePages.IsDefaultOrEmpty || lease.NativePages.Length > DocumentEditingState.MaximumPages ||
            !Enum.IsDefined(lease.PreferredOutput) || lease.Bytes is <= 0 or > 1024L * 1024 * 1024 ||
            lease.Sha256 is null || lease.Sha256.Length != 64 || lease.Sha256.Any(c => !char.IsAsciiHexDigit(c)))
            throw new InvalidDataException("Invalid inspected local save artifact.");
        foreach (var page in lease.NativePages) { token.ThrowIfCancellationRequested(); page.Validate(); }
    }

    /// <summary>Сохраняет зафиксированный порядок страниц и применяет общие правила обрезки и вывода только к метаданным.</summary>
    private static DocumentEditingSnapshot CreateGraph(DocumentSaveSelection selection, IEditingArtifactLease source, CancellationToken token)
    {
        var indices = selection.ClientPageIndices.IsEmpty ? Enumerable.Range(0, source.NativePages.Length) : selection.ClientPageIndices;
        var pages = ImmutableArray.CreateBuilder<EditingPage>();
        foreach (int index in indices)
        {
            token.ThrowIfCancellationRequested();
            if (index < 0 || index >= source.NativePages.Length) throw new ArgumentException("Selected page is outside the inspected local source.");
            var geometry = source.NativePages[index];
            pages.Add(new(Guid.NewGuid(), source.Id, index, geometry, new(0), geometry.Bounds));
        }
        var graph = new DocumentEditingState(pages, selection.Format);
        if (selection.Fragment is { } crop) graph.Crop(pages[0].Id, crop);
        if (selection.Options is { } options) graph.ApplyOutputOptions(pages.Select(page => page.Id), options);
        return graph.Snapshot();
    }

    /// <summary>Дожидается своего исполнителя и освобождает ресурсы в обратном порядке передачи; неуспешная очистка сохраняет занятое место и владение.</summary>
    private async Task ReleaseOwnedAsync(Entry entry)
    {
        await entry.Execution.ConfigureAwait(false);
        // Наблюдаем ошибку подготовки, даже если исходный вызывающий сразу перешёл к собственной очистке.
        if (entry.Completion.Task.IsFaulted) _ = entry.Completion.Task.Exception;
        IEditingArtifactLease[] leases;
        lock (sync) leases = entry.Leases.AsEnumerable().Reverse().ToArray();
        bool failed = false;
        foreach (var lease in leases)
        {
            try
            {
                await lease.DisposeAsync().ConfigureAwait(false);
                lock (sync) { entry.Leases.Remove(lease); owned.Remove(lease); }
            }
            catch (Exception error)
            {
                failed = true;
                try { diagnostics.LogWarning("Save preparation cleanup deferred for {OperationId} after {ExceptionType}", entry.Request.OperationId, error.GetType().Name); }
                catch { }
            }
        }
        if (failed) throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        if (entry.Request.Selection.RetainPageRemainder) RemainderOwner.PreparationReleased(entry.Request.OperationId);
        lock (sync) entries.Remove(entry.Request.OperationId);
    }
}
