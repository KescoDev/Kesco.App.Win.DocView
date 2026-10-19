using System.Threading.Channels;

namespace DocView.Application;

/// <summary>Монотонное общее состояние представления; объединение снимков не объединяет принятые операции редактирования.</summary>
/// <remarks>Version is local publication ordering, not a database revision or save receipt. IsClosed invalidates
/// borrowed pixels immediately; a dirty graph may remain in this final state after an explicit discard.</remarks>
public sealed record DocumentEditingChange(long Version, DocumentEditingViewSnapshot State, bool IsClosed);

/// <summary>Одна заимствованная подписка представления редактора, владеющая только своей регистрацией ограниченного канала.</summary>
/// <remarks>One consumer reads Changes on its presentation context and owns its task/cancellation. Capacity one,
/// latest snapshot wins; independent views share immutable metadata, never image buffers. Disposal unsubscribes
/// and ends this reader, without disposing the draft or another window. Session close completes all readers.</remarks>
public sealed class DocumentEditingSubscription : IAsyncDisposable
{
    private readonly DocumentEditingNotifications owner;
    internal Channel<DocumentEditingChange> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<DocumentEditingChange>(
        new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest, AllowSynchronousContinuations = false });
    internal DocumentEditingSubscription(DocumentEditingNotifications owner) => this.owner = owner;
    /// <summary>Текущее неизменное опубликованное состояние, включая закрытие и заморозку, до завершения асинхронного отображения в представлении.</summary>
    /// <remarks>Used to reject stale display frames and borrowed preparation evidence; this grants neither database authority nor mutation access.
    /// A short metadata lock performs no IO, callbacks or provider work. Disposed views must also check their lease.</remarks>
    public DocumentEditingChange Current => owner.Current;
    /// <summary>Поток последнего состояния; вызывающая сторона владеет задачей перечисления, ожидает её и передаёт отмену по сроку жизни представления.</summary>
    public IAsyncEnumerable<DocumentEditingChange> Changes(CancellationToken token) => Channel.Reader.ReadAllAsync(token);
    /// <summary>Идемпотентно отключает это представление; не затрагивает архив и артефакты редактирования.</summary>
    public ValueTask DisposeAsync() { owner.Remove(this); return ValueTask.CompletedTask; }
}

/// <summary>Узел публикации во владении сеанса; только обработчик изменений публикует неизменное зафиксированное состояние.</summary>
/// <remarks>Registration/publication may overlap. A short lock protects version/latest/channel identity only;
/// no IO, UI callback or continuation executes inside it. At most sixteen registrations, no per-event tasks.</remarks>
internal sealed class DocumentEditingNotifications(DocumentEditingViewSnapshot initial)
{
    internal const int MaximumSubscriptions = 16;
    private readonly HashSet<DocumentEditingSubscription> subscribers = [];
    // Protects initial replay, monotonically ordered publication and completion against concurrent unsubscribe.
    private readonly object sync = new();
    private DocumentEditingChange latest = new(0, initial, false);
    private bool completed;
    /// <summary>Заимствованные неизменные метаданные для быстрой отмены устаревшего отображения у потребителей с задержкой состояния.</summary>
    internal DocumentEditingChange Current { get { lock (sync) return latest; } }
    internal DocumentEditingSubscription Subscribe()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(completed, this);
            if (subscribers.Count >= MaximumSubscriptions) throw new DocumentContentException("Достигнут предел окон для одного редактора.");
            var subscription = new DocumentEditingSubscription(this); subscribers.Add(subscription);
            subscription.Channel.Writer.TryWrite(latest); return subscription;
        }
    }
    internal EditingRequestResult Publish(EditingRequestResult result, bool closed)
    {
        if (result.State is null) return result;
        lock (sync)
        {
            if (completed) return result;
            latest = new(checked(latest.Version + 1), result.State, closed);
            foreach (var subscription in subscribers) subscription.Channel.Writer.TryWrite(latest);
            return result with { StateVersion = latest.Version };
        }
    }
    internal void Complete()
    {
        lock (sync)
        {
            if (completed) return; completed = true;
            latest = latest with { Version = checked(latest.Version + 1), IsClosed = true };
            foreach (var subscription in subscribers)
            { subscription.Channel.Writer.TryWrite(latest); subscription.Channel.Writer.TryComplete(); }
            subscribers.Clear();
        }
    }
    internal void Remove(DocumentEditingSubscription subscription)
    {
        lock (sync) { subscribers.Remove(subscription); subscription.Channel.Writer.TryComplete(); }
    }
}
