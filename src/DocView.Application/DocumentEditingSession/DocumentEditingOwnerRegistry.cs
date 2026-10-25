using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Exact source/origin identity; image ID alone never merges different captured authorities or revisions.</summary>
public sealed record DocumentEditingOwnerKey(DocumentReadContext Origin, DocumentImageMetadata Image);

/// <summary>Borrowed shared editing owner; ViewModels own their request tasks, never its artifact/session disposal.</summary>
/// <remarks>Main and separate windows borrow the same owner. The portable editor host resolves save/discard/cancel
/// and calls the registry's conditional CloseAsync; disposing a single View must not silently discard this draft.</remarks>
public sealed class DocumentEditingOwner : IDocumentEditingDraftOwner
{
    internal DocumentEditingSession Session { get; }
    /// <summary>Current acknowledged archive baseline; possession never proves present access or permits a write.</summary>
    public DocumentEditingOwnerKey Key => new(Session.Baseline.Origin, Session.Baseline.Image);
    /// <summary>Shared owner lifetime for borrowed visible render requests; presentation also links its own view lifetime.</summary>
    public CancellationToken Lifetime => Session.Lifetime;
    /// <summary>Stable private draft identity for exact B13 capture, without exposing graph/resource ownership.</summary>
    public Guid DraftId => Session.DraftId;
    internal DocumentEditingOwner(DocumentEditingOwnerKey key, DocumentEditingSession session) { Session = session; }
    /// <summary>Runs a captured typed action through the shared permission-checking queue; caller observes completion.</summary>
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token) => Session.ExecuteAsync(request, token);
    /// <summary>Lends a latest-state stream; only its registration belongs to the requesting view.</summary>
    public DocumentEditingSubscription Subscribe() => Session.Subscribe();
}

/// <summary>Opening availability; only Available lends one registry-owned shared draft.</summary>
public sealed record DocumentEditingOwnerOpenResult(DocumentEditingAvailability Availability, DocumentEditingOwner? Owner = null);

/// <summary>Application-lifetime single-writer registry shared by all presentation hosts/windows.</summary>
/// <remarks>One draft per DB image ID, at most eight opening/published/retiring owners. Published owners remain until
/// explicit conditional close; the portable host must close clean owners when its last View leaves and resolve dirty
/// drafts before application shutdown. No automatic eviction/discard. Other origins/revisions cannot borrow or create
/// a second owner for the same image. Creation/retirement tasks are stored/observed, never detached; no IO holds the
/// registration gate. Canceled unpublished opening is retired when its last waiter leaves. Default disposal refuses
/// dirty/unknown state, allowing a later retry after explicit user decisions. No WPF/timers/provider code here.</remarks>
public sealed partial class DocumentEditingOwnerRegistry(DocumentEditingSessionFactory factory, ILogger<DocumentEditingOwnerRegistry> logger) : IAsyncDisposable
{
    private DocumentAcquisitionEditingOwners? acquisitionOwners;
    /// <summary>Current compound root admission barrier; acquisition actions must also verify actual group binding.</summary>
    internal bool AcquisitionAdmissionClosed => Volatile.Read(ref closing) != 0;
    internal bool IsAcquisitionGroupBound(DocumentAcquisitionEditingOwners value) => ReferenceEquals(Volatile.Read(ref acquisitionOwners), value);

    /// <summary>Binds the actual acquisition child group once before root exposure, without transferring its queue ownership.</summary>
    /// <remarks>Root shutdown asks this group to close clean drafts before disposing the combined registry.
    /// A refusal leaves both admissions/dependencies reusable. Runtime stops the child's empty queue afterwards.</remarks>
    public void ConfigureAcquisitionOwners(DocumentAcquisitionEditingOwners value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!ReferenceEquals(value.Parent, this) || AcquisitionAdmissionClosed)
            throw new InvalidOperationException("Acquisition group has a different or closing parent.");
        var prior = Interlocked.CompareExchange(ref acquisitionOwners, value, null);
        if (prior is not null && !ReferenceEquals(prior, value)) throw new InvalidOperationException("Acquisition group is already bound.");
    }
    /// <summary>Opening and retiring owners still occupy a resource slot until their cleanup is observed.</summary>
    public const int MaximumOwners = 8;
    private readonly Dictionary<int, Entry> owners = [];
    // Protects identity publication, waiter counts and retiring markers; dependency/cleanup awaits run outside it.
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private int closing;
    private bool disposed;
    // Concurrent shutdown calls observe the same task; a refused dirty close can be retried after its decision resolves.
    private readonly object shutdownSync = new();
    private Task? shutdown;

    /// <summary>Returns the same exact-origin owner to every window; cancellation never abandons an unpublished creation.</summary>
    /// <remarks>Caller owns the task; cleanup after cancelled opening is awaited before it completes.
    /// Opening inherits registry/entry lifetime, not the first window's token while other waiters remain.</remarks>
    public async Task<DocumentEditingOwnerOpenResult> GetOrOpenAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        ValidateKey(key);
        while (true)
        {
            Entry entry; Task? retiring = null;
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0 || disposed, this);
                if (archiveMutationReservations.ContainsKey(key.Image.ImageId))
                    throw new DocumentContentException("Удаление изображения ещё выполняется. Редактор пока недоступен.");
                if (stampReservations.ContainsKey(key.Image.ImageId) || uncertainStamps.ContainsKey(key.Image.ImageId))
                    throw new DocumentContentException("Установка штампа ещё выполняется или требует проверки результата. Редактор пока недоступен.");
                if (owners.TryGetValue(key.Image.ImageId, out var existing))
                {
                    if ((existing.Handle?.Key ?? existing.Key) != key) throw new DocumentContentException("Изображение уже открыто в редакторе для другой версии или области доступа. Разрешите существующий черновик.");
                    entry = existing; retiring = entry.Retiring?.Task;
                }
                else
                {
                    if (owners.Count >= MaximumOwners) throw new DocumentContentException("Закройте один из открытых редакторов изображений.");
                    entry = new(key, lifetime.Token); owners.Add(key.Image.ImageId, entry);
                    // Stored bounded task owns source preparation even if every caller cancels while awaiting it.
                    entry.Opening = Task.Run(() => factory.OpenAsync(key.Origin, key.Image, entry.Lifetime.Token));
                }
                if (retiring is null)
                {
                    if (entry.Waiters >= 16) throw new DocumentContentException("Достигнут предел ожидающих окон редактора.");
                    entry.Waiters++;
                }
            }
            finally { gate.Release(); }
            if (retiring is not null) { await retiring.WaitAsync(token).ConfigureAwait(false); continue; }
            try
            {
                var result = await entry.Opening!.WaitAsync(token).ConfigureAwait(false);
                if (result.Availability != DocumentEditingAvailability.Available)
                {
                    if (result.Session is not null) throw new InvalidDataException("Unavailable opening returned an owner.");
                    return new(result.Availability);
                }
                var session = result.Session ?? throw new InvalidDataException("Available opening omitted its owner.");
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    token.ThrowIfCancellationRequested();
                    ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0 || disposed || entry.Retiring is not null ||
                        owners.GetValueOrDefault(key.Image.ImageId) != entry || session.Lifetime.IsCancellationRequested, this);
                    if (!entry.OpenedKeys.Contains(key) && entry.OpenedKeys.Count >= 128)
                        throw new DocumentContentException("Закройте старые окна редактора перед открытием нового.");
                    entry.OpenedKeys.Add(key);
                    entry.Published = true; entry.Handle ??= new(key, session); return new(DocumentEditingAvailability.Available, entry.Handle);
                }
                finally { gate.Release(); }
            }
            finally { await ReleaseWaiterAsync(entry).ConfigureAwait(false); }
        }
    }

    /// <summary>Closes only this exact owner's captured graph revision, with explicit discard intent for a dirty draft.</summary>
    /// <remarks>The close comparison runs in the mutation queue. StateChanged/DraftDecisionRequired/Busy retains
    /// the owner; success observes request drain/artifact disposal before removing its identity. The shared host
    /// must inform all its Views about the owner's lifetime cancellation. No database save occurs here.</remarks>
    public async Task<EditingRequestResult> CloseAsync(DocumentEditingOwnerKey key, long expectedRevision, bool discardDraft, CancellationToken token)
    {
        ValidateKey(key); ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        while (true)
        {
            Entry? entry; Task? retiring;
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (stampReservations.ContainsKey(key.Image.ImageId) || savePreparations.ContainsKey(key.Image.ImageId) ||
                    archiveMutationReservations.ContainsKey(key.Image.ImageId)) return new(EditingRequestOutcome.Busy);
                if (!owners.TryGetValue(key.Image.ImageId, out entry)) return new(EditingRequestOutcome.Closed);
                if (entry.Key != key && entry.Handle?.Key != key && !entry.OpenedKeys.Contains(key)) throw new DocumentContentException("Редактор принадлежит другой версии или области доступа.");
                retiring = entry.Retiring?.Task;
                if (retiring is null) entry.Retiring = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            finally { gate.Release(); }
            if (retiring is not null) { await retiring.WaitAsync(token).ConfigureAwait(false); continue; }
            bool remove = false; Exception? failure = null;
            try
            {
                var opened = await entry!.Opening!.WaitAsync(token).ConfigureAwait(false);
                if (opened.Session is null) { remove = true; return new(EditingRequestOutcome.Closed); }
                var result = await opened.Session.ExecuteAsync(new CloseEditingOwner(expectedRevision, discardDraft), token).ConfigureAwait(false);
                if (result.Outcome != EditingRequestOutcome.Closed) return result;
                if (result.State is null && !discardDraft)
                    return new(EditingRequestOutcome.DraftDecisionRequired, Error: "Состояние черновика неизвестно. Требуется явное решение о его закрытии.");
                remove = true;
                await opened.Session.DisposeAsync().ConfigureAwait(false); return result;
            }
            catch (Exception error) { failure = error; throw; }
            finally { await FinishRetirementAsync(entry!, remove, failure).ConfigureAwait(false); }
        }
    }

    /// <summary>Retires an opening only when no waiter ever published it; cancellation/cleanup remain owned by the last waiter task.</summary>
    private async Task ReleaseWaiterAsync(Entry entry)
    {
        bool retire = false;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            entry.Waiters--;
            if (entry.Waiters == 0 && !entry.Published && entry.Retiring is null && owners.GetValueOrDefault(entry.Key.Image.ImageId) == entry)
            { entry.Retiring = new(TaskCreationOptions.RunContinuationsAsynchronously); retire = true; }
        }
        finally { gate.Release(); }
        if (!retire) return;
        Exception? failure = null;
        try { await DisposeUnpublishedAsync(entry).ConfigureAwait(false); }
        catch (Exception error) { failure = error; logger.LogWarning("Unpublished editing owner cleanup failed with {ExceptionType}", error.GetType().Name); }
        finally { await FinishRetirementAsync(entry, remove: true, failure).ConfigureAwait(false); }
        // Cleanup failure is reported by its safe log/provider ownership; it must not replace the caller's cancelled/open failure.
    }

    /// <summary>Cancels preparation, observes its result/failure and disposes a clean unpublished owner if preparation won the race.</summary>
    private static async Task DisposeUnpublishedAsync(Entry entry)
    {
        Exception? cancellationFailure = null;
        try { await entry.Lifetime.CancelAsync().ConfigureAwait(false); }
        catch (Exception error) { cancellationFailure = error; }
        DocumentEditingOpenResult? result;
        try { result = await entry.Opening!.ConfigureAwait(false); }
        catch
        {
            // Factory observed/cleaned any untransferred artifact. Even failed cancellation must observe this task.
            if (cancellationFailure is not null) throw cancellationFailure;
            return;
        }
        if (result.Session is not null) await result.Session.DisposeAsync().ConfigureAwait(false);
        if (cancellationFailure is not null) throw cancellationFailure;
    }

    /// <summary>Publishes retirement completion outside the registration gate, then disposes only the retired entry lifetime.</summary>
    private async Task FinishRetirementAsync(Entry entry, bool remove, Exception? failure)
    {
        TaskCompletionSource completion;
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            completion = entry.Retiring!;
            if (remove && owners.GetValueOrDefault(entry.Key.Image.ImageId) == entry) owners.Remove(entry.Key.Image.ImageId);
            if (remove) foreach (var operation in savedTickets.Where(pair => ReferenceEquals(pair.Value.Entry, entry)).Select(pair => pair.Key).ToArray()) savedTickets.Remove(operation);
            entry.Retiring = null;
        }
        finally { gate.Release(); }
        if (remove) entry.Lifetime.Dispose();
        // Waiting acquires retry after a failed close too; the closing caller observes its original failure.
        completion.TrySetResult();
        if (failure is not null) logger.LogWarning("Editing owner retirement ended with {ExceptionType}", failure.GetType().Name);
    }

    /// <summary>Refuses dirty drafts and retries a prior refused shutdown only after its task completed.</summary>
    public ValueTask DisposeAsync()
    {
        lock (shutdownSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed) shutdown = null;
            return new(shutdown ??= Task.Run(ShutdownAsync));
        }
    }
    /// <summary>Stops new openings; conditionally closes clean owners without ever treating an unknown/dirty graph as discard approval.</summary>
    private async Task ShutdownAsync()
    {
        Interlocked.Exchange(ref closing, 1);
        try
        {
            Task[] stampTasks;
            await gate.WaitAsync().ConfigureAwait(false);
            try { stampTasks = stampReservations.Values.Concat(savePreparations.Values).Concat(archiveMutationReservations.Values).Select(value => value.Task).ToArray(); }
            finally { gate.Release(); }
            await Task.WhenAll(stampTasks).ConfigureAwait(false);
            while (true)
            {
                Entry? entry; Task? retiring;
                await gate.WaitAsync().ConfigureAwait(false);
                try { entry = owners.Values.FirstOrDefault(); retiring = entry?.Retiring?.Task; }
                finally { gate.Release(); }
                if (entry is null) break;
                if (retiring is not null) { await retiring.ConfigureAwait(false); continue; }
                if (!entry.Published)
                {
                    await gate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        if (owners.GetValueOrDefault(entry.Key.Image.ImageId) != entry || entry.Retiring is not null) continue;
                        entry.Retiring = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    }
                    finally { gate.Release(); }
                    Exception? failure = null;
                    try { await DisposeUnpublishedAsync(entry).ConfigureAwait(false); }
                    catch (Exception error) { failure = error; throw; }
                    finally { await FinishRetirementAsync(entry, remove: true, failure).ConfigureAwait(false); }
                    continue;
                }
                var opened = await entry.Opening!.ConfigureAwait(false);
                var state = await opened.Session!.ExecuteAsync(new ReadEditingState(), CancellationToken.None).ConfigureAwait(false);
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    // Another explicit close may retire the snapshot entry while the state request is waiting in its queue.
                    if (owners.GetValueOrDefault(entry.Key.Image.ImageId) != entry || entry.Retiring is not null) continue;
                }
                finally { gate.Release(); }
                if (state.State is null || state.State.Graph.IsDirty)
                    throw new DocumentContentException("Перед закрытием приложения сохраните или явно отклоните черновик редактора.");
                var result = await CloseAsync(entry.Key, state.State.Graph.Revision, discardDraft: false, CancellationToken.None).ConfigureAwait(false);
                if (result.Outcome != EditingRequestOutcome.Closed)
                    throw new DocumentContentException("Черновик изменился во время закрытия. Повторите решение о сохранении.");
            }
            if (Volatile.Read(ref acquisitionOwners) is { } acquisitions)
                await acquisitions.CloseCleanDraftsAsync(CancellationToken.None).ConfigureAwait(false);
            await lifetime.CancelAsync().ConfigureAwait(false); lifetime.Dispose(); disposed = true;
        }
        finally { if (!disposed) Interlocked.Exchange(ref closing, 0); }
    }
    /// <summary>Rejects cross-document/default keys before reserving any preparation/resource slot.</summary>
    private static void ValidateKey(DocumentEditingOwnerKey key)
    {
        ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(key.Origin); ArgumentNullException.ThrowIfNull(key.Image);
        if (key.Image.ImageId <= 0 || key.Image.DocumentId <= 0) throw new ArgumentException("Invalid editing owner key.", nameof(key));
    }
    /// <summary>Owns one bounded creation task and its retirement publication; protected by the registry gate.</summary>
    private sealed class Entry(DocumentEditingOwnerKey key, CancellationToken lifetime)
    {
        internal DocumentEditingOwnerKey Key => Handle?.Key ?? key;
        internal HashSet<DocumentEditingOwnerKey> OpenedKeys { get; } = [];
        internal CancellationTokenSource Lifetime { get; } = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        internal Task<DocumentEditingOpenResult>? Opening { get; set; }
        internal TaskCompletionSource? Retiring { get; set; }
        internal DocumentEditingOwner? Handle { get; set; }
        internal int Waiters { get; set; }
        internal bool Published { get; set; }
    }
}
