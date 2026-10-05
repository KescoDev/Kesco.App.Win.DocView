using System.Diagnostics;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Why a portable host is resolving a shared image draft.</summary>
public enum EditingLeaveReason
{
    /// <summary>Explicit document or rendition replacement before old content is cleared.</summary>
    Navigation,
    /// <summary>One document-view window is closing; other attached views retain their common draft.</summary>
    WindowClose,
    /// <summary>The application is resolving all remaining owners before shutdown.</summary>
    ApplicationShutdown
}
/// <summary>Explicit user decision; Save is unavailable until the composition supplies B13 confirmed-save behavior.</summary>
public enum EditingDraftChoice
{
    /// <summary>Keep the current draft and cancel navigation/close.</summary>
    Cancel,
    /// <summary>Explicitly discard only the reviewed graph revision; later changes require another decision.</summary>
    Discard,
    /// <summary>Request actual persistence; unavailable B13 support must preserve the draft and refuse leave.</summary>
    Save
}
/// <summary>Immutable draft review, without paths, file bytes, UI controls or permission grants.</summary>
public sealed record EditingDraftReview(DocumentEditingOwnerKey? Key, DocumentEditingViewSnapshot? State,
    EditingLeaveReason Reason, bool CanSave)
{
    /// <summary>Original registered acquisition when no archive key exists; neither field grants permission.</summary>
    public AcquiredFaxDocumentSaveSource? Acquisition { get; init; }
    /// <summary>Excludes original source facts and private graph metadata from accidental diagnostics.</summary>
    public override string ToString() => nameof(EditingDraftReview);
}
/// <summary>Portable user interaction; the UI adapter owns/dismisses its window on cancellation.</summary>
public interface IEditingDraftInteraction
{
    /// <summary>Returns an explicit choice under a finite deadline; closing the prompt means Cancel, never Discard.</summary>
    Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token);
}
/// <summary>Observed leave/signing decision; refusal preserves the same owned draft.</summary>
public sealed record EditingHostDecision(bool Allowed, string Error = "");

/// <summary>One view's borrowed draft registration; it never independently disposes shared artifact/session resources.</summary>
/// <remarks>Created by the application-lifetime host, used by one portable editor ViewModel. Successful PrepareLeave
/// detaches this registration before navigation; other windows remain attached. Default disposal refuses the last
/// dirty draft without a user decision. Caller owns/awaits every task on its serialized presentation context.</remarks>
public sealed class DocumentEditingViewLease : IAsyncDisposable
{
    private readonly DocumentEditingHostService host;
    internal Guid Id { get; } = Guid.NewGuid();
    internal DocumentEditingSubscription Subscription { get; }
    /// <summary>Borrowed common owner; current permission remains enforced by its mutation queue.</summary>
    public DocumentEditingOwner Owner => DraftOwner as DocumentEditingOwner ??
        throw new InvalidOperationException("An acquisition view has no archived owner.");
    /// <summary>Borrowed common draft commands; view disposal never independently disposes its resources.</summary>
    public IDocumentEditingDraftOwner DraftOwner { get; }
    /// <summary>Actual archived identity when present; an unarchived acquisition never creates one.</summary>
    public DocumentEditingOwnerKey? ArchiveKey => (DraftOwner as DocumentEditingOwner)?.Key;
    /// <summary>Actual registered acquisition when present, distinct from its editable page graph.</summary>
    public AcquiredFaxDocumentSaveSource? Acquisition => (DraftOwner as DocumentAcquisitionEditingOwner)?.Source;
    /// <summary>True only after this view detached; unrelated views may still hold the same dirty owner.</summary>
    public bool IsReleased { get; internal set; }
    internal DocumentEditingViewLease(DocumentEditingHostService host, IDocumentEditingDraftOwner owner, DocumentEditingSubscription subscription)
    { this.host = host; DraftOwner = owner; Subscription = subscription; }
    /// <summary>Explicit leave guard, including conditional discard of the last view's captured draft revision.</summary>
    public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token)
        => IsReleased ? Task.FromResult(new EditingHostDecision(true)) : host.LeaveAsync(this, reason, prompt: true, token);
    /// <summary>Revalidates a clean image before signing; it never discards a dirty image instead of ForceSave.</summary>
    public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => host.PrepareSignatureAsync(this, token);
    /// <summary>Detaches a non-last or clean view; last dirty/unknown state is refused and remains owned.</summary>
    public async ValueTask DisposeAsync()
    {
        if (IsReleased) return;
        var result = await host.LeaveAsync(this, EditingLeaveReason.WindowClose, prompt: false, CancellationToken.None);
        if (!result.Allowed) throw new DocumentContentException(result.Error);
    }
}

/// <summary>Portable common editor host for the main preview and separate document windows.</summary>
/// <remarks>Composition creates one instance on its serialized presentation context. One owned consumer returns
/// to that context for attach/leave/signing/shutdown; no Dispatcher, timer or detached prompt tasks. Sixteen waiting
/// intents plus one executing bound admission. Dependency/prompt deadlines and every task are observed. Editing
/// operations use the separate Application single-writer queue. Conditional close catches mutations from another
/// view accepted during review. All shutdown choices are gathered before closing the first owner; a Cancel does
/// not discard an earlier reviewed draft. This B12 host deliberately has no fake Save/reset-dirty implementation.</remarks>
public sealed class DocumentEditingHostService : IAsyncDisposable
{
    /// <summary>Maximum pending view-lifetime decisions, independent of page-operation queue capacity.</summary>
    public const int QueueCapacity = 16;
    private readonly DocumentEditingOwnerRegistry registry;
    private readonly DocumentAcquisitionEditingOwners? acquisitions;
    private readonly IEditingDraftInteraction interaction;
    private readonly ILogger<DocumentEditingHostService> logger;
    // Accessed only by the one captured-context consumer; includes every attached view of each shared owner.
    private readonly Dictionary<int, Entry> entries = [];
    private readonly Dictionary<Guid, Entry> acquisitionEntries = [];
    private readonly Channel<Intent> queue = Channel.CreateBounded<Intent>(new BoundedChannelOptions(QueueCapacity)
    { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private bool stopping;
    private Task? disposal;
    /// <summary>Creates the host; its queue pump captures this presentation context for its whole owned lifetime.</summary>
    public DocumentEditingHostService(DocumentEditingOwnerRegistry registry, IEditingDraftInteraction interaction,
        ILogger<DocumentEditingHostService> logger, DocumentAcquisitionEditingOwners? acquisitions = null)
    {
        this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
        if (acquisitions is not null && !acquisitions.BelongsTo(registry))
            throw new ArgumentException("Acquisition group belongs to another root.", nameof(acquisitions));
        this.acquisitions = acquisitions;
        this.interaction = interaction ?? throw new ArgumentNullException(nameof(interaction));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); consumer = ConsumeAsync();
    }
    /// <summary>Attaches one borrowed view under the exact origin/revision, without creating a second draft.</summary>
    public Task<DocumentEditingViewLease> AcquireAsync(DocumentEditingOwnerKey key, CancellationToken token)
        => EnqueueAsync("Attach", ct => AttachAsync(key, ct), token);
    /// <summary>Attaches an actual unarchived source to the same editor lifetime without allocating archive IDs.</summary>
    public Task<DocumentEditingViewLease> AcquireAcquisitionAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        return EnqueueAsync("AttachAcquisition", ct => AttachAcquisitionAsync(source, ct), token);
    }
    internal Task<EditingHostDecision> LeaveAsync(DocumentEditingViewLease view, EditingLeaveReason reason, bool prompt, CancellationToken token)
        => EnqueueAsync("Leave", ct => LeaveCoreAsync(view, reason, prompt, ct), token);
    internal Task<EditingHostDecision> PrepareSignatureAsync(DocumentEditingViewLease view, CancellationToken token)
        => EnqueueAsync("SignaturePreparation", ct => SignatureCoreAsync(view, ct), token);
    /// <summary>Resolves all drafts for application shutdown; refusal leaves every not-yet-closed owner available.</summary>
    public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token)
        => EnqueueAsync("ShutdownReview", ct => CloseAllAsync(prompt: true, ct), token);
    /// <summary>Prepares active shared drafts before signing through any readonly desktop view.</summary>
    /// <remarks>DIV-117: an image signature checks that image; an electronic signature checks every
    /// active image of the document. Captured-origin mismatch, unknown/dirty/revoked source refuses
    /// signing without changing history or discarding. This is preparation, not the B11 write reservation.</remarks>
    public Task<EditingHostDecision> PrepareScopeSignatureAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return EnqueueAsync("SharedSignaturePreparation", async ct =>
        {
            foreach (var entry in entries.Values.Where(value => value.ArchiveKey!.Image.DocumentId == scope.DocumentId &&
                (scope.ImageId is null || value.ArchiveKey.Image.ImageId == scope.ImageId)))
            {
                if (entry.ArchiveKey!.Origin != scope.Origin) return new EditingHostDecision(false, "Открытый редактор использует другую область доступа.");
                var decision = await CheckCleanSignatureAsync(entry, ct); if (!decision.Allowed) return decision;
            }
            return new EditingHostDecision(true);
        }, token);
    }

    /// <summary>Reserves a view registration only after the registry-owned opening completes; failed registration is observed.</summary>
    private async Task<DocumentEditingViewLease> AttachAsync(DocumentEditingOwnerKey key, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(key.Image);
        if (entries.TryGetValue(key.Image.ImageId, out var entry))
        {
            if (entry.ArchiveKey != key) throw new DocumentContentException("Разрешите черновик другой версии или области доступа.");
            if (entry.Owner.Lifetime.IsCancellationRequested) throw new DocumentContentException("Редактор закрывается. Сначала разрешите его черновик.");
            if (entry.Views.Count >= 16) throw new DocumentContentException("Достигнут предел окон для одного редактора.");
        }
        else
        {
            var opened = await registry.GetOrOpenAsync(key, token);
            if (opened.Owner is null || opened.Availability != DocumentEditingAvailability.Available)
                throw new DocumentContentException(opened.Availability == DocumentEditingAvailability.SignedReadOnly ?
                    "Подпись запрещает редактирование изображения." : "Изображение недоступно для редактирования в выбранной области.");
            entry = new(opened.Owner); entries.Add(key.Image.ImageId, entry);
        }
        // No cancellation check follows ownership transfer: the caller receives and must release the real lease.
        var view = new DocumentEditingViewLease(this, entry.Owner, entry.Owner.Subscribe()); entry.Views.Add(view.Id, view); return view;
    }

    /// <summary>Attaches one source-specific registration; failed late cancellation cannot abandon a transferred view.</summary>
    private async Task<DocumentEditingViewLease> AttachAcquisitionAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        if (acquisitions is null) throw new DocumentContentException("Редактор входных документов недоступен.");
        if (acquisitionEntries.TryGetValue(source.SourceId, out var entry))
        {
            var original = entry.Acquisition!;
            if (original.SourceId != source.SourceId || original.Artifact != source.Artifact || original.Capture.Facts != source.Capture.Facts)
                throw new DocumentContentException("Разрешите черновик другой версии входного документа.");
            if (entry.Owner.Lifetime.IsCancellationRequested)
                throw new DocumentContentException("Редактор закрывается. Сначала разрешите его черновик.");
            if (entry.Views.Count >= 16) throw new DocumentContentException("Достигнут предел окон для одного редактора.");
        }
        else
        {
            var opened = await acquisitions.GetOrOpenAsync(source, token);
            if (opened.Owner is null || opened.Availability != DocumentEditingAvailability.Available)
                throw new DocumentContentException("Входной документ недоступен для редактирования.");
            entry = new(opened.Owner); acquisitionEntries.Add(source.SourceId, entry);
        }
        var view = new DocumentEditingViewLease(this, entry.Owner, entry.Owner.Subscribe());
        entry.Views.Add(view.Id, view); return view;
    }

    /// <summary>Last-view review closes the exact snapshot in the Application queue; a non-last leave preserves the shared draft.</summary>
    private async Task<EditingHostDecision> LeaveCoreAsync(DocumentEditingViewLease view, EditingLeaveReason reason, bool prompt, CancellationToken token)
    {
        if (view.IsReleased) return new(true);
        var entry = Find(view);
        if (entry.Views.Count > 1) { await DetachAsync(entry, view); return new(true); }
        var read = await entry.Owner.ExecuteAsync(new ReadEditingState(), token);
        bool discard = false;
        if (read.State is null || read.State.Graph.IsDirty)
        {
            if (!prompt) return new(false, "Перед закрытием сохраните или явно отклоните черновик редактора.");
            var decision = await ChooseAsync(entry, read.State, reason, token);
            if (!decision.Allowed) return decision;
            discard = true;
        }
        return await CloseEntryAsync(entry, read.State?.Graph.Revision ?? 0, discard, token);
    }
    /// <summary>ForceSave seam: clean state is revalidated; dirty/unknown state cannot be signed without a real B13 receipt.</summary>
    private async Task<EditingHostDecision> SignatureCoreAsync(DocumentEditingViewLease view, CancellationToken token)
    {
        if (view.IsReleased) return new(false, "Редактор уже закрыт.");
        return await CheckCleanSignatureAsync(Find(view), token);
    }
    /// <summary>Reuses the same final source/dirty check for an attached editing view and readonly shared-scope signing.</summary>
    private static async Task<EditingHostDecision> CheckCleanSignatureAsync(Entry entry, CancellationToken token)
    {
        if (entry.ArchiveKey is null) return new(false, "Подпись доступна только для архивного изображения.");
        var state = await entry.Owner.ExecuteAsync(new RevalidateEditing(), token);
        if (state.State is null || state.Outcome is not EditingRequestOutcome.Unchanged || state.State.Availability != DocumentEditingAvailability.Available)
            return new(false, "Исходное изображение изменилось или доступно только для чтения.");
        if (state.State.Graph.IsDirty) return new(false, "Сначала сохраните изменения изображения. Подтверждённое сохранение подключается на этапе B13.");
        return new(true);
    }
    /// <summary>Collects explicit decisions before applying any close; revision comparison prevents discarding subsequent changes.</summary>
    private async Task<EditingHostDecision> CloseAllAsync(bool prompt, CancellationToken token)
    {
        var reviews = new List<(Entry Entry, long Revision, bool Discard)>();
        foreach (var entry in entries.Values.Concat(acquisitionEntries.Values))
        {
            var read = await entry.Owner.ExecuteAsync(new ReadEditingState(), token); bool discard = false;
            if (read.State is null || read.State.Graph.IsDirty)
            {
                if (!prompt) return new(false, "Перед закрытием приложения разрешите все черновики редактора.");
                var decision = await ChooseAsync(entry, read.State, EditingLeaveReason.ApplicationShutdown, token);
                if (!decision.Allowed) return decision;
                discard = true;
            }
            reviews.Add((entry, read.State?.Graph.Revision ?? 0, discard));
        }
        foreach (var review in reviews)
        {
            var decision = await CloseEntryAsync(review.Entry, review.Revision, review.Discard, token);
            if (!decision.Allowed) return decision;
        }
        return new(true);
    }
    /// <summary>Finite owned UI review; an unsupported Save choice cannot be interpreted as permission to discard.</summary>
    private async Task<EditingHostDecision> ChooseAsync(Entry entry, DocumentEditingViewSnapshot? state, EditingLeaveReason reason, CancellationToken token)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var choice = await interaction.ReviewAsync(new(entry.ArchiveKey, state, reason, CanSave: false)
        { Acquisition = entry.Acquisition }, linked.Token);
        linked.Token.ThrowIfCancellationRequested();
        return choice switch
        {
            EditingDraftChoice.Discard => new(true),
            EditingDraftChoice.Save => new(false, "Сохранение подключается на этапе B13; черновик оставлен без изменений."),
            _ => new(false)
        };
    }
    /// <summary>Observes conditional close and artifact teardown before releasing views; stale/busy close retains them.</summary>
    private async Task<EditingHostDecision> CloseEntryAsync(Entry entry, long revision, bool discard, CancellationToken token)
    {
        // Cleanup failure keeps the host registration for an observed retry. Lifetime cancellation alone is not
        // proof that this close accepted the user's reviewed revision (a fatal owner failure can also cancel it).
        var result = entry.ArchiveKey is { } key
            ? await registry.CloseAsync(key, revision, discard, token)
            : await acquisitions!.CloseAsync(entry.Acquisition!, revision, discard, token);
        if (result.Outcome != EditingRequestOutcome.Closed)
            return new(false, result.Outcome == EditingRequestOutcome.StateChanged ?
                "Черновик изменился во время подтверждения. Повторите решение о закрытии." :
                "Редактор занят или требует решения о черновике. Закрытие не выполнено.");
        await DetachAllAsync(entry); return new(true);
    }
    /// <summary>Resolves only a registration owned by this host; borrowed owner identity does not grant another view's disposal.</summary>
    private Entry Find(DocumentEditingViewLease view)
    {
        Entry? entry = view.ArchiveKey is { } key ? entries.GetValueOrDefault(key.Image.ImageId) :
            view.Acquisition is { } source ? acquisitionEntries.GetValueOrDefault(source.SourceId) : null;
        if (entry is null || !ReferenceEquals(entry.Owner, view.DraftOwner) || !entry.Views.ContainsKey(view.Id))
            throw new DocumentContentException("Окно не принадлежит текущему владельцу редактора.");
        return entry;
    }
    private static async Task DetachAsync(Entry entry, DocumentEditingViewLease view)
    { entry.Views.Remove(view.Id); view.IsReleased = true; await view.Subscription.DisposeAsync(); }
    private async Task DetachAllAsync(Entry entry)
    {
        foreach (var view in entry.Views.Values.ToArray()) await DetachAsync(entry, view);
        if (entry.ArchiveKey is { } key) entries.Remove(key.Image.ImageId);
        else acquisitionEntries.Remove(entry.Acquisition!.SourceId);
    }

    /// <summary>Admits a bounded owned intent; caller cancellation completes only after dependency/prompt teardown was observed.</summary>
    private Task<T> EnqueueAsync<T>(string operation, Func<CancellationToken, Task<T>> work, CancellationToken token)
    {
        if (stopping) return Task.FromException<T>(new ObjectDisposedException(nameof(DocumentEditingHostService)));
        var intent = new Intent<T>(operation, work, token, lifetime.Token);
        if (queue.Writer.TryWrite(intent)) return intent.Completion.Task;
        intent.Dispose(); return Task.FromException<T>(new DocumentContentException("Очередь переходов редактора заполнена. Повторите действие после завершения текущего."));
    }
    /// <summary>One presentation-context consumer; every queued completion is resolved even during teardown/fault.</summary>
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var intent in queue.Reader.ReadAllAsync())
            {
                var watch = Stopwatch.StartNew(); string outcome = "Completed";
                try
                {
                    if (stopping) throw new ObjectDisposedException(nameof(DocumentEditingHostService));
                    intent.Token.ThrowIfCancellationRequested(); await intent.RunAsync();
                }
                catch (OperationCanceledException error) { outcome = "Cancelled"; intent.Fail(error); }
                catch (Exception error)
                {
                    outcome = "Failed"; intent.Fail(error);
                    try { logger.LogWarning("Editor host {Operation} failed with {ExceptionType}", intent.Operation, error.GetType().Name); } catch { }
                }
                finally
                {
                    try { logger.LogInformation("Editor host {OperationId} {Operation} ended {Outcome} in {ElapsedMs} ms", intent.Id, intent.Operation, outcome, watch.ElapsedMilliseconds); } catch { }
                    intent.Dispose();
                }
            }
        }
        finally
        {
            stopping = true; queue.Writer.TryComplete();
            while (queue.Reader.TryRead(out var pending))
            { pending.Fail(new ObjectDisposedException(nameof(DocumentEditingHostService))); pending.Dispose(); }
        }
    }
    /// <summary>Default disposal refuses dirty state without UI prompts; a refused attempt may be retried after explicit decisions.</summary>
    public ValueTask DisposeAsync()
    {
        if (disposal is { IsCompleted: true } && !stopping) disposal = null;
        return new(disposal ??= StopAsync());
    }
    private async Task StopAsync()
    {
        var result = await EnqueueAsync("Shutdown", async ct =>
        {
            var decision = await CloseAllAsync(prompt: false, ct);
            if (!decision.Allowed) return decision;
            await registry.DisposeAsync(); stopping = true; queue.Writer.TryComplete(); return decision;
        }, CancellationToken.None);
        if (!result.Allowed) throw new DocumentContentException(result.Error);
        await consumer; await lifetime.CancelAsync(); lifetime.Dispose();
    }
    /// <summary>All attached views of one common draft; mutation is owned by the consumer, not individual WPF windows.</summary>
    private sealed class Entry(IDocumentEditingDraftOwner owner)
    {
        internal IDocumentEditingDraftOwner Owner { get; } = owner;
        internal DocumentEditingOwnerKey? ArchiveKey => (Owner as DocumentEditingOwner)?.Key;
        internal AcquiredFaxDocumentSaveSource? Acquisition => (Owner as DocumentAcquisitionEditingOwner)?.Source;
        internal Dictionary<Guid, DocumentEditingViewLease> Views { get; } = [];
    }
    /// <summary>One finite intent scope; capacity is reserved before its task is handed to the caller.</summary>
    private abstract class Intent : IDisposable
    {
        private readonly CancellationTokenSource limit = new(TimeSpan.FromMinutes(3)), linked;
        internal Guid Id { get; } = Guid.NewGuid();
        internal string Operation { get; }
        internal CancellationToken Token => linked.Token;
        protected Intent(string operation, CancellationToken caller, CancellationToken lifetime)
        { Operation = operation; linked = CancellationTokenSource.CreateLinkedTokenSource(caller, lifetime, limit.Token); }
        internal abstract Task RunAsync();
        internal abstract void Fail(Exception error);
        public void Dispose() { linked.Dispose(); limit.Dispose(); }
    }
    private sealed class Intent<T>(string operation, Func<CancellationToken, Task<T>> work, CancellationToken caller, CancellationToken lifetime)
        : Intent(operation, caller, lifetime)
    {
        internal TaskCompletionSource<T> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal override async Task RunAsync() => Completion.TrySetResult(await work(Token));
        internal override void Fail(Exception error)
        {
            if (error is OperationCanceledException) Completion.TrySetCanceled(Token);
            else Completion.TrySetException(error);
        }
    }
}
