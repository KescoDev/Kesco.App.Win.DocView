using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Ограниченная граница реальных документов, форм и объединения поверх исходного SQL и существующего закрытого журнала.</summary>
/// <remarks>Normal original replies are scoped server-boundary confirmation, not a client transfer-inventory proof.
/// Earlier property/COM/cross-database effects may survive later failure. Unknown never repeats effects, including
/// across restart. Local registry reservations preserve existing drafts without implying cross-client SQL CAS.</remarks>
public sealed class NativeArchiveMutationBoundary(INativeArchiveMutationRepository repository, INativeArchiveMutationJournal journal,
    int actorId, ILogger<NativeArchiveMutationBoundary> logger, DocumentEditingOwnerRegistry? owners = null)
    : INativeArchiveMutationWorkflow, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly object sync = new();
    private readonly HashSet<Task> pending = [];
    private Task? shutdown;
    /// <inheritdoc />
    public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) => OwnedAsync(async ct =>
    {
        if (origin is SimulatorDocumentContext) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var facts = await repository.ReadAsync(origin, documentId, ct).ConfigureAwait(false);
        if (facts is not null && (facts.Origin != origin || facts.Properties.DocumentId != documentId || facts.Properties.ActorId != actorId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return facts;
    }, token);
    /// <inheritdoc />
    public async Task<NativeArchiveMutationResult> ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token)
    {
        request.Validate();
        bool effectsPossible = true; // Историческая запись ещё не прочитана; не понижаем её неопределённость.
        try { return await OwnedAsync(ct => ExecuteCoreAsync(request, ct, possible => effectsPossible = possible), token).ConfigureAwait(false); }
        catch (Exception error)
        {
            Trace(request, effectsPossible ? "Unknown" : "Rejected", error,
                error is DocumentSaveOperationException knownFailure ? knownFailure.Issue :
                error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed);
            return new(request.OperationId, effectsPossible ? NativeArchiveMutationOutcome.Unknown : NativeArchiveMutationOutcome.Rejected, error is DocumentSaveOperationException known ? known.Issue :
                error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed);
        }
    }
    private async Task<NativeArchiveMutationResult> ExecuteCoreAsync(NativeArchiveMutationRequest request, CancellationToken token, Action<bool> markEffects)
    {
        if (request.First.Properties.ActorId != actorId) return Result(NativeArchiveMutationOutcome.Rejected, DocumentSaveIssue.Denied);
        var prior = await journal.ReadMutationAsync(request.OperationId, token).ConfigureAwait(false);
        if (prior is not null)
        {
            var retained = Capture(prior);
            if (ProtectedNativeMutationCapture.Fingerprint(request) != prior.Fingerprint) return Result(NativeArchiveMutationOutcome.Unknown, DocumentSaveIssue.InvalidReceipt);
            if (prior.Phase == "Aborted") return Result(NativeArchiveMutationOutcome.Rejected, AbortIssue(retained));
            return prior.Phase == "Confirmed" ? Result(NativeArchiveMutationOutcome.ServerConfirmed, DocumentSaveIssue.None, retained.Receipt)
                : Result(NativeArchiveMutationOutcome.Unknown, DocumentSaveIssue.ReconciliationRequired);
        }
        markEffects(false);
        await using var reservation = owners is null ? null : await owners.ReserveNativeArchiveMutationAsync(request, token).ConfigureAwait(false);
        var issue = await repository.CheckAsync(request, token).ConfigureAwait(false);
        if (issue != DocumentSaveIssue.None) return Result(NativeArchiveMutationOutcome.Rejected, issue);
        var capture = new Retained(request, null);
        var entry = new NativeArchiveMutationEntry(request.OperationId, 0, actorId, request.First.Properties.DocumentId, request.Kind,
            ProtectedNativeMutationCapture.Fingerprint(request), ProtectedNativeMutationCapture.Protect(capture), "Accepted");
        await journal.WriteMutationAsync(entry, null, token).ConfigureAwait(false);
        issue = await repository.CheckAsync(request, token).ConfigureAwait(false);
        if (issue != DocumentSaveIssue.None)
        {
            using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await journal.WriteMutationAsync(entry with { Revision = 1, Phase = "Aborted",
                ProtectedState = ProtectedNativeMutationCapture.Protect(capture with { AbortIssue = issue }) }, 0, observation.Token).ConfigureAwait(false);
            return Result(NativeArchiveMutationOutcome.Rejected, issue);
        }
        entry = entry with { Revision = 1, Phase = "DispatchIntent" };
        markEffects(true); // Неопределённый долговременный барьер отправки должен оставаться неповторяемым.
        await journal.WriteMutationAsync(entry, 0, token).ConfigureAwait(false); Trace(request, "DispatchIntent");
        await repository.ExecuteAsync(request, token).ConfigureAwait(false);
        // Подтверждение SQL переживает позднюю отмену вызывающего или владельца и использует общий срок ожидания команды.
        DocumentMergeFacts? remaining;
        if (request.Kind == NativeArchiveMutationKind.Merge)
        {
            var survivor = request.Merge!.SurvivingDocumentId == request.First.Properties.DocumentId ? request.First : request.Second!;
            var removed = ReferenceEquals(survivor, request.First) ? request.Second! : request.First;
            if (await repository.ReadAsync(removed.Origin, removed.Properties.DocumentId, CancellationToken.None).ConfigureAwait(false) is not null)
                throw new InvalidDataException("Removed merge target still visible after original response.");
            remaining = await repository.ReadAsync(survivor.Origin, survivor.Properties.DocumentId, CancellationToken.None).ConfigureAwait(false);
        }
        else remaining = await repository.ReadAsync(request.First.Origin, request.First.Properties.DocumentId, CancellationToken.None).ConfigureAwait(false);
        var receipt = new NativeArchiveMutationReceipt(request, remaining); receipt.Validate();
        // Сохранение журнала — локальный ввод-вывод рабочего процесса: оставляем отдельный конечный срок, начинающийся после SQL.
        using var receiptDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await journal.WriteMutationAsync(entry with { Revision = 2, Phase = "Confirmed", ProtectedState = ProtectedNativeMutationCapture.Protect(capture with { Receipt = receipt }) },
            entry.Revision, receiptDeadline.Token).ConfigureAwait(false);
        return Result(NativeArchiveMutationOutcome.ServerConfirmed, DocumentSaveIssue.None, receipt);
        NativeArchiveMutationResult Result(NativeArchiveMutationOutcome outcome, DocumentSaveIssue reason, NativeArchiveMutationReceipt? receipt = null)
        { Trace(request, outcome.ToString(), issue: reason); return new(request.OperationId, outcome, reason, receipt); }
    }
    /// <inheritdoc />
    public Task<NativeArchiveMutationRequest?> ReadRetainedRequestAsync(Guid operationId, CancellationToken token) => OwnedAsync<NativeArchiveMutationRequest?>(async ct =>
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An exact retained operation is required.");
        var entry = await journal.ReadMutationAsync(operationId, ct).ConfigureAwait(false);
        return entry is null ? null : Capture(entry).Request;
    }, token);
    /// <inheritdoc />
    public Task<NativeArchiveMutationResult?> RecoverAsync(Guid operationId, CancellationToken token) => OwnedAsync<NativeArchiveMutationResult?>(async ct =>
    {
        var entry = await journal.ReadMutationAsync(operationId, ct).ConfigureAwait(false); if (entry is null) return null;
        var capture = Capture(entry);
        Trace(capture.Request, "HistoricalRecovery:" + entry.Phase);
        if (entry.Phase == "Aborted") return new(operationId, NativeArchiveMutationOutcome.Rejected, AbortIssue(capture));
        return new(operationId, entry.Phase == "Confirmed" ? NativeArchiveMutationOutcome.ServerConfirmed : NativeArchiveMutationOutcome.Unknown,
            entry.Phase == "Confirmed" ? DocumentSaveIssue.None : DocumentSaveIssue.ReconciliationRequired, capture.Receipt);
    }, token);
    private Retained Capture(NativeArchiveMutationEntry entry)
    {
        entry.Validate(); if (entry.ActorId != actorId) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var capture = ProtectedNativeMutationCapture.Recover<Retained>(entry.ProtectedState); capture.Request.Validate(); capture.Receipt?.Validate();
        if (!Enum.IsDefined(capture.AbortIssue) || entry.Phase != "Aborted" && capture.AbortIssue != DocumentSaveIssue.None)
            throw new InvalidDataException("Mismatched mutation refusal phase.");
        if (capture.Request.OperationId != entry.OperationId || capture.Request.Kind != entry.Kind || capture.Request.First.Properties.ActorId != entry.ActorId ||
            capture.Request.First.Properties.DocumentId != entry.DocumentId || ProtectedNativeMutationCapture.Fingerprint(capture.Request) != entry.Fingerprint ||
            (entry.Phase == "Confirmed") != (capture.Receipt is not null) || capture.Receipt is { } receipt &&
            ProtectedNativeMutationCapture.Fingerprint(receipt.Request) != entry.Fingerprint) throw new InvalidDataException("Mismatched mutation capture.");
        return capture;
    }
    private async Task<T> OwnedAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(shutdown is not null, this);
            if (pending.Count >= 17) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            pending.Add(done.Task);
        }
        using var deadline = new DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token, lifetime.Token);
        bool entered = false;
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; return await action(linked.Token).ConfigureAwait(false); }
        finally { if (entered) gate.Release(); lock (sync) pending.Remove(done.Task); done.TrySetResult(); }
    }
    private void Trace(NativeArchiveMutationRequest request, string phase, Exception? error = null, DocumentSaveIssue issue = DocumentSaveIssue.None)
    {
        try { logger.Log(error is null && issue == DocumentSaveIssue.None ? LogLevel.Information : LogLevel.Warning,
            "Native archive mutation {OperationId}: {Phase}; {Kind}; {DocumentId}/{SecondDocumentId}; actor {ActorId}; survivor {SurvivorId}; removed {RemovedId}; {Issue}; {ExceptionType}; HResult {HResult}",
            request.OperationId, phase, request.Kind, request.First.Properties.DocumentId, request.Second?.Properties.DocumentId,
            actorId, request.Merge?.SurvivingDocumentId, request.Merge?.RemovedDocumentId, issue, error?.GetType().Name, error?.HResult); } catch { }
    }
    /// <summary>Отменяет все принятые запросы и дожидается их до освобождения синхронизации; восстановительные операции не воспроизводятся повторно.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource done; Task[] tasks;
        lock (sync) { if (shutdown is not null) return new(shutdown); done = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = done.Task; tasks = pending.ToArray(); }
        _ = DrainAsync(); return new(shutdown);
        async Task DrainAsync()
        {
            try { await lifetime.CancelAsync().ConfigureAwait(false); await Task.WhenAll(tasks).ConfigureAwait(false); lifetime.Dispose(); gate.Dispose(); done.TrySetResult(); }
            catch (Exception error) { done.TrySetException(error); }
        }
    }
    private static DocumentSaveIssue AbortIssue(Retained capture) => capture.AbortIssue == DocumentSaveIssue.None
        ? DocumentSaveIssue.CapabilityUnavailable : capture.AbortIssue; // Historical captures did not retain the precise refusal reason.
    private sealed record Retained(NativeArchiveMutationRequest Request, NativeArchiveMutationReceipt? Receipt,
        DocumentSaveIssue AbortIssue = DocumentSaveIssue.None);
}
