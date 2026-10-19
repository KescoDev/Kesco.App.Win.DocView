using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Закрытое описание остатка после независимого подтверждения завершения сохранения выбранных страниц.</summary>
/// <remarks>The Application owner retains the actual lease. This descriptor grants no file path,
/// current source revision, replacement, checkpoint or cleanup authority. A second save is a separate action.</remarks>
public sealed record DocumentSaveRemainder(Guid FirstOperationId, EditingDocumentSaveSource Source,
    DocumentSaveArtifact Artifact, DocumentSaveBackend Backend)
{
    /// <summary>Исключает закрытые метаданные и отпечатки источника из случайной диагностики.</summary>
    public override string ToString() => nameof(DocumentSaveRemainder);
}

/// <summary>Ограниченное независимое владение результатом остатка SavePart, отдельное от очистки первого сохранения.</summary>
/// <remarks>Created by the save composition with its actual durable journal. The editing queue registers
/// every new remainder candidate before validation. Sixteen retained slots include failed candidates; no
/// eviction or automatic replay. One active journal/discard action and sixteen waiting calls, with a
/// two-minute read/copy deadline and five-minute second-save deadline. Calls capture no UI context; callers own the returned tasks. Unknown first/second outcomes
/// retain their lease. A normal runtime must refuse provider shutdown until explicit discard/transfer.
/// Optional stand persistence transfers sealed companions independently of temporary leases. Restart imports
/// observation-only captures, never executable requests; concrete desktop decisions remain separate.</remarks>
public sealed partial class DocumentSaveRemainders(IDocumentSaveJournal journal, ILogger<DocumentSaveRemainders> logger,
    IEditingArtifactOutputPreparer? copyPreparer = null, IEditingArtifactRenderer? copyRenderer = null,
    IDocumentSaveRemainderPersistence? persistence = null) : IAsyncDisposable
{
    private const int MaximumSlots = 16;
    private readonly IDocumentSaveJournal evidence = journal ?? throw new ArgumentNullException(nameof(journal));
    private readonly ILogger diagnostics = logger ?? throw new ArgumentNullException(nameof(logger));
    // Protects ownership admission and candidate publication; no dependency calls execute under this lock.
    private readonly object sync = new();
    private readonly Dictionary<Guid, Slot> slots = [];
    private readonly Dictionary<Guid, DocumentDetachedCopy> openCopies = [];
    private readonly HashSet<Task> observations = [];
    private readonly CancellationTokenSource lifetime = new();
    private Task? shutdown;
    // Serializes journal-backed user decisions and disposal; encoding registers under sync independently.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int admitted;
    /// <summary>Владеет одной действующей подготовкой либо восстановленными данными только для наблюдения; восстановленное место не содержит исполняемого первого запроса.</summary>
    private sealed class Slot
    {
        internal Slot(DocumentSaveRequest request)
        {
            Request = request; Source = (EditingDocumentSaveSource)request.Source;
            ExpectedFirst = new(request.OperationId, 0, request.ActorId, request.Intent.Mode, request.Intent.ArchiveId,
                request.Intent.DocumentId, request.Intent.ImageId, DocumentSavePhase.Accepted, null, null, null,
                request.Required, DocumentSaveRequiredSteps.None)
            {
                Backend = Source.Baseline.Origin is SimulatorDocumentContext ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive,
                ExpectedImage = new(request.Intent.PrintedFormId, request.Intent.OriginalStorageId ?? 0,
                    request.Intent.MakeMain || request.Intent.Mode == DocumentSaveMode.NewDocument)
            };
        }
        internal Slot(DocumentSaveRemainderPersistenceRecord record)
        {
            Source = record.Capture.Source; ExpectedFirst = record.Capture.First; Selected = ExpectedFirst.Artifact;
            Remainder = record.Capture.Remainder; DurableCapture = record.Capture; DurableState = record.State;
            SecondCapture = record.Second; ReplacementSubmitted = record.Second is not null; PreparationEnded = true;
            ReplacementResult = record.Second?.PreAdmissionRejection; ReplacementNoEffects = ReplacementResult is not null;
        }
        internal DocumentSaveRequest? Request { get; }
        internal EditingDocumentSaveSource Source { get; }
        internal DocumentSaveJournalEntry ExpectedFirst { get; set; }
        internal DocumentSaveRemainderPersistenceCapture? DurableCapture { get; set; }
        internal DocumentSaveRemainderPersistenceState? DurableState { get; set; }
        internal DocumentSaveRemainderSecondCapture? SecondCapture { get; set; }
        internal bool WorkingVerified { get; set; }
        internal IEditingArtifactLease? Lease { get; set; }
        internal DocumentSaveArtifact? Selected { get; set; }
        internal DocumentSaveArtifact? Remainder { get; set; }
        internal bool PreparationEnded { get; set; }
        internal List<IEditingArtifactLease> CopyCandidates { get; } = [];
        internal DocumentSaveRequest? ReplacementRequest { get; set; }
        internal bool ReplacementSubmitted { get; set; }
        internal bool ReplacementNoEffects { get; set; }
        internal DocumentSaveResult? ReplacementResult { get; set; }
    }

    /// <summary>Число неосвобождённых ресурсов во владении; завершение среды не должно освобождать поставщика артефактов, пока оно ненулевое.</summary>
    public int PendingCount { get { lock (sync) return slots.Values.Count(OwnsTemporaryFiles) + openCopies.Count; } }
    /// <summary>Признак способности данной сборки зависимостей закодировать и отложенно отобразить независимо принадлежащую копию в поддерживаемом формате.</summary>
    public bool CanOpenCopy { get { lock (sync) return shutdown is null && copyPreparer is not null && copyRenderer is not null; } }

    /// <summary>Возвращает отделённые метаданные только после подтверждения точной квитанции завершения первого сохранения в журнале.</summary>
    public Task<DocumentSaveRemainder> ReadConfirmedAsync(Guid operationId, CancellationToken token) => RunAsync(operationId,
        "ReadRemainder", async ct =>
        {
            var slot = Find(operationId);
            var entry = await evidence.ReadAsync(operationId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); CheckJournal(slot, entry, completed: true);
            lock (sync)
            {
                if (slot.Remainder is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                return new DocumentSaveRemainder(operationId, slot.Source,
                    slot.Remainder, entry!.Backend);
            }
        }, token);

    /// <summary>Явно отбрасывает только этот закрытый остаток после завершения первого сохранения или доказанного прерывания до отправки.</summary>
    /// <remarks>Unknown outcomes, active encoding and failed disposal retain the slot. Once actual disposal
    /// begins it is observed to completion despite late cancellation, avoiding a lost cleanup task. No source,
    /// canonical saved file, editor history or database data is changed.</remarks>
    public async Task DiscardAsync(Guid operationId, CancellationToken token)
    {
        await RunAsync(operationId, "DiscardRemainder", async ct =>
        {
            var slot = Find(operationId);
            var entry = await evidence.ReadAsync(operationId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested(); CheckJournal(slot, entry, completed: false);
            await CheckReplacementDispositionAsync(slot, ct).ConfigureAwait(false);
            IEditingArtifactLease? lease; IEditingArtifactLease[] copies;
            lock (sync)
            {
                if (!slot.PreparationEnded) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                lease = slot.Lease;
                copies = slot.CopyCandidates.AsEnumerable().Reverse().ToArray();
            }
            if (slot.DurableCapture is { } capture)
            {
                await DurableOwner.ReleaseAsync(capture, ct).ConfigureAwait(false);
                lock (sync) slot.DurableState = DocumentSaveRemainderPersistenceState.Released;
            }
            foreach (var copy in copies)
            {
                await copy.DisposeAsync().ConfigureAwait(false);
                lock (sync) slot.CopyCandidates.Remove(copy);
            }
            if (lease is not null)
            {
                await lease.DisposeAsync().ConfigureAwait(false);
                lock (sync) slot.Lease = null;
            }
            lock (sync) slots.Remove(operationId);
            return true;
        }, token).ConfigureAwait(false);
    }

    /// <summary>Резервирует ограниченное владение до кодирования; отсутствие владельца вызывает отказ до отправки первого сохранения.</summary>
    internal void Reserve(DocumentSaveRequest request)
    {
        request.Validate();
        if (!request.Selection.RetainPageRemainder || request.Source is not EditingDocumentSaveSource)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        lock (sync)
        {
            if (shutdown is not null) throw new ObjectDisposedException(nameof(DocumentSaveRemainders));
            if (slots.TryGetValue(request.OperationId, out var existing))
            {
                if (existing.Request != request) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return;
            }
            if (slots.Count >= MaximumSlots) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            slots.Add(request.OperationId, new(request));
        }
    }

    /// <summary>Принимает исключительное владение сразу после кодирования, до проверки кандидата.</summary>
    internal void Retain(Guid operationId, IEditingArtifactLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        lock (sync)
        {
            var slot = Find(operationId);
            if (slot.Lease is not null || slots.Values.Any(other => ReferenceEquals(other.Lease, lease)))
                throw new InvalidDataException("Remainder ownership alias.");
            slot.Lease = lease;
        }
    }

    /// <summary>Выдаёт точные подтверждения выбранного результата и остатка только после проверки обоих результатов и доступа к источнику.</summary>
    internal void Seal(Guid operationId, IEditingArtifactLease lease, DocumentSaveArtifact selected, DocumentSaveArtifact remainder)
    {
        selected.Validate(); remainder.Validate();
        lock (sync)
        {
            var slot = Find(operationId);
            if (!ReferenceEquals(slot.Lease, lease) || slot.Selected is not null || slot.Remainder is not null ||
                selected.Token == remainder.Token || remainder.Token != lease.Id || remainder.Bytes != lease.Bytes ||
                remainder.Sha256 != lease.Sha256 || remainder.Pages != lease.NativePages.Length || remainder.Format != lease.PreferredOutput)
                throw new InvalidDataException("Remainder differs from its owned inspected output.");
            slot.Selected = selected; slot.Remainder = remainder;
            slot.ExpectedFirst = slot.ExpectedFirst with { Phase = DocumentSavePhase.Prepared, Artifact = selected };
            slot.WorkingVerified = true;
        }
    }

    /// <summary>Завершает только владение подготовкой; уже переданный остаток удерживается отдельно.</summary>
    internal void PreparationReleased(Guid operationId)
    {
        lock (sync)
        {
            if (!slots.TryGetValue(operationId, out var slot)) return;
            if (slot.Lease is null) slots.Remove(operationId);
            else slot.PreparationEnded = true;
        }
    }

    private Slot Find(Guid operationId)
    {
        lock (sync)
            return slots.TryGetValue(operationId, out var slot) ? slot :
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
    }

    /// <summary>Доверяет только закреплённым операции журнала, исполнителю, режиму, цели, маске, происхождению и выбранному результату.</summary>
    private void CheckJournal(Slot slot, DocumentSaveJournalEntry? entry, bool completed)
    {
        if (entry is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        DocumentSaveJournalRules.Validate(entry);
        var expected = slot.ExpectedFirst;
        lock (sync)
        {
            if (entry.OperationId != expected.OperationId || entry.ActorId != expected.ActorId || entry.Mode != expected.Mode ||
                entry.ArchiveId != expected.ArchiveId || entry.TargetDocumentId != expected.TargetDocumentId ||
                entry.TargetImageId != expected.TargetImageId || entry.Required != expected.Required || entry.Backend != expected.Backend ||
                entry.ExpectedImage != expected.ExpectedImage)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (!completed && entry.Phase == DocumentSavePhase.Aborted) return;
            if (entry.Phase != DocumentSavePhase.Completed || entry.Completed != entry.Required || slot.Selected is null ||
                slot.Remainder is null || entry.Artifact != slot.Selected)
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        }
    }

    /// <summary>Управляет допуском, сроком и последовательной работой зависимостей; записывает только идентификаторы операций, время и типы ошибок.</summary>
    private async Task<T> RunAsync<T>(Guid operationId, string action, Func<CancellationToken, Task<T>> run, CancellationToken token,
        TimeSpan? timeout = null, bool namespaceObservation = false)
    {
        // Восстановление при запуске наблюдает всё пространство имён; каждое действие сохранения всё равно требует своего точного идентификатора.
        if (operationId == Guid.Empty && !namespaceObservation) throw new ArgumentException("Missing remainder operation identity.");
        if (Interlocked.Increment(ref admitted) > MaximumSlots + 1)
        { Interlocked.Decrement(ref admitted); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        TaskCompletionSource completion;
        lock (sync)
        {
            if (shutdown is not null)
            { Interlocked.Decrement(ref admitted); throw new ObjectDisposedException(nameof(DocumentSaveRemainders)); }
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); observations.Add(completion.Task);
        }
        using var deadline = new DocView.Application.DatabaseAwareDeadline(timeout ?? TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token, lifetime.Token);
        bool acquired = false; var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); acquired = true;
            try { diagnostics.LogDebug("{Operation} started for {OperationId}", action, operationId); } catch { }
            var result = await run(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) { outcome = token.IsCancellationRequested ? "Cancelled" : "TimedOut"; throw; }
        catch (Exception error)
        { try { diagnostics.LogWarning("{Operation} failed for {OperationId} with {ExceptionType}", action, operationId, error.GetType().Name); } catch { } throw; }
        finally
        {
            if (acquired) gate.Release(); Interlocked.Decrement(ref admitted);
            try { diagnostics.LogInformation("{Operation} ended for {OperationId} with {Outcome} in {ElapsedMs} ms", action, operationId, outcome, watch.ElapsedMilliseconds); } catch { }
            lock (sync) observations.Remove(completion.Task);
            completion.TrySetResult();
        }
    }

    /// <summary>Отказывает при удерживаемых результатах и открытых копиях; иначе отменяет принятые наблюдения и дожидается их перед освобождением координации.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion; Task[] pending;
        lock (sync)
        {
            if (shutdown is not null) return new(shutdown);
            if (slots.Values.Any(OwnsTemporaryFiles) || openCopies.Count != 0) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
            pending = observations.ToArray();
        }
        _ = DrainObservedAsync(completion, pending); return new(completion.Task);
    }
    private async Task DrainObservedAsync(TaskCompletionSource completion, Task[] pending)
    {
        try
        {
            try { lifetime.Cancel(); }
            catch (Exception error)
            { try { diagnostics.LogWarning("Remainder cancellation callback failed with {ExceptionType}", error.GetType().Name); } catch { } }
            await Task.WhenAll(pending).ConfigureAwait(false); gate.Dispose(); lifetime.Dispose(); completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
