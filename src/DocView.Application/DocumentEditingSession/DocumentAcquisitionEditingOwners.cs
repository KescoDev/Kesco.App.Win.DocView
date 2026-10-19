using System.Diagnostics;
using System.Collections.Immutable;
using System.Threading.Channels;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Заимствованный общий владелец редактора реального неархивированного факса; архивных OwnerKey, DocId и ImageId нет.</summary>
public sealed class DocumentAcquisitionEditingOwner : IDocumentEditingDraftOwner
{
    internal DocumentEditingSession Session { get; }
    /// <summary>Исходные неизменные сведения и описание источника, отдельные от позднее подготовленного отредактированного результата.</summary>
    public AcquiredFaxDocumentSaveSource Source { get; }
    /// <summary>Точный закрытый идентификатор черновика, общий для основного и отдельного представлений получения.</summary>
    public Guid DraftId => Session.DraftId;
    /// <summary>Срок жизни владельца; представления связывают его со своей работой, но не отменяют и не освобождают общий сеанс самостоятельно.</summary>
    public CancellationToken Lifetime => Session.Lifetime;
    internal DocumentAcquisitionEditingOwner(AcquiredFaxDocumentSaveSource source, DocumentEditingSession session)
    { Source = source; Session = session; }
    /// <summary>Выполняет типизированное действие страницы в существующей очереди редактирования с проверкой полномочий источника.</summary>
    public Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token) => Session.ExecuteAsync(request, token);
    /// <summary>Предоставляет подписку с объединением снимков; вызывающая сторона владеет только своей регистрацией.</summary>
    public DocumentEditingSubscription Subscribe() => Session.Subscribe();
}

/// <summary>Только Available возвращает заимствованного зарегистрированного владельца получения; отказ не предоставляет закрытого источника.</summary>
public sealed record DocumentAcquisitionEditingOpenResult(DocumentEditingAvailability Availability, DocumentAcquisitionEditingOwner? Owner = null);

/// <summary>Общие черновики получения по GUID источника под корневым сроком редактирования, независимые от ключей архивных изображений.</summary>
/// <remarks>One consumer/sixteen waiting jobs, at most eight drafts. Open/conditional close includes wait in a
/// five-minute deadline; page work remains on each existing session queue. Parent close admission fences new
/// opens, then requests clean group closure before marking the combined registry disposed. A refused close
/// leaves this queue/dependencies usable. Only successful runtime shutdown disposes the empty queue. Caller
/// owns awaited tasks; source/canonical evidence is never deleted or checkpointed by registry close.</remarks>
public sealed class DocumentAcquisitionEditingOwners : IAsyncDisposable
{
    internal DocumentEditingOwnerRegistry Parent { get; }
    private readonly DocumentAcquisitionEditingSessionFactory factory;
    private readonly ILogger logger;
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(16)
    { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    // Only the consumer changes this source map; actual sessions serialize their own page graph independently.
    private readonly Dictionary<Guid, DocumentAcquisitionEditingOwner> owners = [];
    private ImmutableHashSet<Guid> occupiedSources = ImmutableHashSet<Guid>.Empty;
    // Protects admission/drain publication, never callbacks, source preparation or session queue awaits.
    private readonly object admissionSync = new();
    private readonly Task consumer;
    private bool stopping, disposed;
    private Task? shutdown;

    /// <summary>Запускает одного наблюдаемого потребителя; корень должен однократно связать эту группу до открытия представлений получения.</summary>
    public DocumentAcquisitionEditingOwners(DocumentEditingOwnerRegistry parent, DocumentAcquisitionEditingSessionFactory factory,
        ILogger<DocumentAcquisitionEditingOwners> logger)
    {
        Parent = parent ?? throw new ArgumentNullException(nameof(parent)); this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Проверка идентичности фактического корня только при сборке зависимостей; не предоставляет прав на архив или БД.</summary>
    public bool BelongsTo(DocumentEditingOwnerRegistry parent) => ReferenceEquals(Parent, parent);
    /// <summary>Ограниченная локальная подсказка открытия, публикации или закрытия; читается на границе допуска без ожидания этой очереди.</summary>
    /// <remarks>Only denies a conflicting unmodified source save. It is not authority or a cross-process claim.</remarks>
    public bool IsSourceOccupied(Guid sourceId) => Volatile.Read(ref occupiedSources).Contains(sourceId);

    /// <summary>Получает один точный общий черновик источника либо однократно открывает его независимо проверенную рабочую копию.</summary>
    public Task<DocumentAcquisitionEditingOpenResult> GetOrOpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        return Enqueue<DocumentAcquisitionEditingOpenResult>("Open", source.SourceId, async ct =>
        {
            if (owners.TryGetValue(source.SourceId, out var prior))
            {
                if (!SameSource(prior.Source, source)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return new(DocumentEditingAvailability.Available, prior);
            }
            if (owners.Count >= 8) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            Volatile.Write(ref occupiedSources, occupiedSources.Add(source.SourceId));
            try
            {
                var opened = await factory.OpenAsync(source, ct).ConfigureAwait(false);
                if (opened.Availability != DocumentEditingAvailability.Available)
                {
                    if (opened.Session is not null) throw new InvalidDataException("Unavailable acquisition opening returned a session.");
                    return new(opened.Availability);
                }
                var session = opened.Session ?? throw new InvalidDataException("Acquisition opening omitted its owner.");
                var owner = new DocumentAcquisitionEditingOwner(source, session);
                // Передача записывается до публикации любого дескриптора. Поздняя отмена не может оставить работающий сеанс без владельца.
                owners.Add(source.SourceId, owner);
                return new(DocumentEditingAvailability.Available, owner);
            }
            finally { if (!owners.ContainsKey(source.SourceId)) Volatile.Write(ref occupiedSources, occupiedSources.Remove(source.SourceId)); }
        }, token, allowParentClose: false);
    }

    /// <summary>Условно закрывает точную текущую версию; изменённое, устаревшее или неизвестное состояние требует нового явного решения.</summary>
    public Task<EditingRequestResult> CloseAsync(AcquiredFaxDocumentSaveSource source, long expectedRevision,
        bool discardDraft, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate(); ArgumentOutOfRangeException.ThrowIfNegative(expectedRevision);
        return Enqueue("Close", source.SourceId, ct => CloseCoreAsync(source, expectedRevision, discardDraft, ct), token, allowParentClose: true);
    }

    /// <summary>Передаёт точный черновик только через реестр последовательно с открытием и закрытием; получатель владеет новым результатом до проверки.</summary>
    /// <remarks>Called by B13 preparation. The session's page queue serializes actual graph/revision and owns source
    /// borrowing through codec exit. This registry queue keeps close behind transfer; no draft reopen or checkpoint.</remarks>
    internal Task<IEditingArtifactLease> PrepareSaveOutputAsync(DocumentSaveRequest request, IDocumentSaveArtifactReceiver receiver, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(receiver);
        if (request.Source is not EditedAcquiredFaxDocumentSaveSource source)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        return Enqueue<IEditingArtifactLease>("PrepareSave", source.Acquisition.SourceId, async ct =>
        {
            if (!owners.TryGetValue(source.Acquisition.SourceId, out var owner) || owner.DraftId != source.DraftId ||
                !SameSource(owner.Source, source.Acquisition)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var result = await owner.Session.ExecuteAsync(new PrepareEditingSave(request, receiver), ct).ConfigureAwait(false);
            if (result.SavePrepared is { } output && result.Outcome == EditingRequestOutcome.Unchanged) return output;
            throw new DocumentSaveOperationException(result.SaveIssue ?? result.Outcome switch
            {
                EditingRequestOutcome.Busy => DocumentSaveIssue.Busy,
                EditingRequestOutcome.Cancelled => DocumentSaveIssue.Cancelled,
                EditingRequestOutcome.TimedOut => DocumentSaveIssue.TimedOut,
                EditingRequestOutcome.Unavailable or EditingRequestOutcome.StateChanged or EditingRequestOutcome.Closed => DocumentSaveIssue.Conflict,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }, token, allowParentClose: false);
    }

    /// <summary>Закрытие чистого состояния только родителем после принятых открытий; очередь остаётся работоспособной после отказа и успешного закрытия группы.</summary>
    internal Task CloseCleanDraftsAsync(CancellationToken token)
    {
        lock (admissionSync) if (disposed) return Task.CompletedTask;
        return PublishControlAsync(token);
    }

    /// <summary>Корневое управление ожидает место в ограниченной очереди, тогда как обычный исполнитель немедленно получает Busy.</summary>
    private async Task PublishControlAsync(CancellationToken token)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var job = new Job<bool>("CloseCleanGroup", Guid.Empty, async ct => { await CloseCleanCoreAsync(ct).ConfigureAwait(false); return true; }, linked.Token);
        await queue.Writer.WriteAsync(job, linked.Token).ConfigureAwait(false);
        await job.Completion.Task.ConfigureAwait(false);
    }

    /// <summary>Все принятые вызовы наблюдают завершение; зависимости и обработчики отмены не выполняются под блокировкой допуска.</summary>
    private Task<T> Enqueue<T>(string operation, Guid sourceId, Func<CancellationToken, Task<T>> action,
        CancellationToken token, bool allowParentClose)
    {
        var job = new Job<T>(operation, sourceId, action, token);
        lock (admissionSync)
        {
            if (disposed || stopping || !allowParentClose && (Parent.AcquisitionAdmissionClosed || !Parent.IsAcquisitionGroupBound(this)) || token.IsCancellationRequested)
                return Task.FromException<T>(new DocumentSaveOperationException(DocumentSaveIssue.Cancelled));
            if (!queue.Writer.TryWrite(job)) return Task.FromException<T>(new DocumentSaveOperationException(DocumentSaveIssue.Busy));
            return job.Completion.Task;
        }
    }

    /// <summary>Единственный потребитель управляет ограниченной работой очереди, ошибками и журналом; закрытые данные источника не выводятся.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var remaining = TimeSpan.FromMinutes(5) - Stopwatch.GetElapsedTime(job.AcceptedAt); string outcome = "Observed";
            if (remaining <= TimeSpan.Zero) { job.Fail(new DocumentSaveOperationException(DocumentSaveIssue.TimedOut)); continue; }
            using var deadline = new CancellationTokenSource(remaining);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(job.Token, deadline.Token);
            try { linked.Token.ThrowIfCancellationRequested(); await job.RunAsync(linked.Token).ConfigureAwait(false); }
            catch (Exception error)
            {
                outcome = error is DocumentSaveOperationException failure ? failure.Issue.ToString() :
                    deadline.IsCancellationRequested ? "TimedOut" : error is OperationCanceledException ? "Cancelled" : "Failed";
                job.Fail(error);
                try
                {
                    logger.LogWarning("Acquisition owner {Operation}: {SourceId}; {Outcome}; {ExceptionType}",
                    job.Operation, job.SourceId, outcome, error.GetType().Name);
                }
                catch { }
            }
            finally
            {
                try
                {
                    logger.LogInformation("Acquisition owner {Operation}: {SourceId}; {Outcome}; {ElapsedMs} ms",
                    job.Operation, job.SourceId, outcome, Stopwatch.GetElapsedTime(job.AcceptedAt).TotalMilliseconds);
                }
                catch { }
            }
        }
    }

    /// <summary>Сравнение при закрытии сеанса выполняется последовательно с правками; удаление следует за фактическим завершением сеанса и освобождением ресурсов.</summary>
    private async Task<EditingRequestResult> CloseCoreAsync(AcquiredFaxDocumentSaveSource source, long revision, bool discard, CancellationToken token)
    {
        if (!owners.TryGetValue(source.SourceId, out var owner)) return new(EditingRequestOutcome.Closed);
        if (!SameSource(source, owner.Source)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var result = await owner.Session.ExecuteAsync(new CloseEditingOwner(revision, discard), token).ConfigureAwait(false);
        if (result.Outcome != EditingRequestOutcome.Closed) return result;
        if (result.State is null && !discard) return new(EditingRequestOutcome.DraftDecisionRequired,
            Error: "Состояние входного черновика неизвестно. Требуется явное решение о закрытии.");
        await owner.Session.DisposeAsync().ConfigureAwait(false);
        owners.Remove(source.SourceId);
        Volatile.Write(ref occupiedSources, occupiedSources.Remove(source.SourceId)); return result;
    }

    /// <summary>Не отбрасывает изменённое или неизвестное состояние незаметно; смена версии отклоняет составное закрытие корня.</summary>
    private async Task CloseCleanCoreAsync(CancellationToken token)
    {
        foreach (var owner in owners.Values.ToArray())
        {
            var observed = await owner.Session.ExecuteAsync(new ReadEditingState(), token).ConfigureAwait(false);
            if (observed.State is null || observed.State.Graph.IsDirty)
                throw new DocumentContentException("Перед закрытием сохраните или явно отклоните черновик входного документа.");
            var result = await CloseCoreAsync(owner.Source, observed.State.Graph.Revision, false, token).ConfigureAwait(false);
            if (result.Outcome != EditingRequestOutcome.Closed)
                throw new DocumentContentException("Входной черновик изменился во время закрытия. Повторите решение о сохранении.");
        }
    }

    /// <summary>Сравнивает устойчивые предметные данные; случайный GUID связи повторного чтения не создаёт новый черновик.</summary>
    internal static bool SameSource(AcquiredFaxDocumentSaveSource first, AcquiredFaxDocumentSaveSource second) =>
        first.SourceId == second.SourceId && first.Artifact == second.Artifact && first.Capture.Facts == second.Capture.Facts;

    /// <summary>Закрывает допуск, дожидается чистых владельцев и останавливает потребителя; отказ из-за правок сохраняет очередь для явных решений.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        lock (admissionSync)
        {
            if (shutdown is { IsCompleted: true } && !disposed) shutdown = null;
            if (shutdown is not null) return new(shutdown);
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task; stopping = true;
        }
        _ = DrainAsync(completion); return new(shutdown);
    }
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            await PublishControlAsync(CancellationToken.None).ConfigureAwait(false);
            queue.Writer.TryComplete(); await consumer.ConfigureAwait(false);
            lock (admissionSync) disposed = true;
            completion.TrySetResult();
        }
        catch (Exception error) { lock (admissionSync) stopping = false; completion.TrySetException(error); }
    }

    /// <summary>Закрытое типизированное владение задачей; зафиксированные данные источника остаются в замыканиях, а не диагностике.</summary>
    private abstract class Job(string operation, Guid sourceId, CancellationToken token)
    {
        internal string Operation { get; } = operation;
        internal Guid SourceId { get; } = sourceId;
        internal CancellationToken Token { get; } = token;
        internal long AcceptedAt { get; } = Stopwatch.GetTimestamp();
        internal abstract Task RunAsync(CancellationToken token);
        internal abstract void Fail(Exception error);
    }
    private sealed class Job<T>(string operation, Guid sourceId, Func<CancellationToken, Task<T>> action, CancellationToken token) : Job(operation, sourceId, token)
    {
        internal TaskCompletionSource<T> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal override async Task RunAsync(CancellationToken token) => Completion.TrySetResult(await action(token).ConfigureAwait(false));
        internal override void Fail(Exception error) => Completion.TrySetException(error);
    }
}
