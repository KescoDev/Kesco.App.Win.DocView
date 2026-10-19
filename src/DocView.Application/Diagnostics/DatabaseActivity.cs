namespace DocView.Application;

/// <summary>Переход области без содержимого, связывающий подтверждение входа с точным освобождением.</summary>
public sealed record DatabaseActivityChange(Guid ScopeId, long Version, bool Entering, int ActiveCount)
{
    /// <summary>Необязательный идентификатор панели интерфейса, зафиксированный при входе; отсутствует у самостоятельной фоновой работы.</summary>
    public Guid? PanelOwner { get; init; }
}

/// <summary>Владение активностью БД внутри процесса, независимое от поставщиков SQL и средств представления.</summary>
public static class DatabaseActivity
{
    private static readonly object sync = new();
    private static readonly List<Func<bool, Task>> observers = [];
    private static readonly List<Func<DatabaseActivityChange, Task>> detailedObservers = [];
    private static int count;
    private static long version;
    private static readonly AsyncLocal<Guid?> panelOwner = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<string, Guid>> panelBindings = new();
    /// <summary>Текущий маршрут интерфейса; счётчики активности не зависят от наличия маршрута.</summary>
    public static Guid? CurrentPanelOwner => panelOwner.Value;
    /// <summary>Направляет вложенную асинхронную SQL-работу одной явной панели интерфейса. Dispose восстанавливает маршрут вызывающей стороны.</summary>
    public static IDisposable RoutePanel(Guid owner)
    {
        var previous = panelOwner.Value; panelOwner.Value = owner; return new RouteLease(previous);
    }
    /// <summary>Связывает объект-исполнитель и роль операции без зависимости от представления.</summary>
    public static IDisposable BindPanel(object producer, string role, Guid owner)
    {
        ArgumentNullException.ThrowIfNull(producer); ArgumentException.ThrowIfNullOrEmpty(role);
        lock (sync) panelBindings.GetOrCreateValue(producer)[role] = owner;
        return new BindingLease(producer, role, owner);
    }
    /// <summary>Подключает операции содержимого, миниатюр или подписей; для несопоставленной работы маршрут интерфейса отсутствует.</summary>
    public static IDisposable RoutePanel(object producer, string role)
    {
        Guid? owner = null;
        lock (sync) if (panelBindings.TryGetValue(producer, out var values) && values.TryGetValue(role, out var found)) owner = found;
        var previous = panelOwner.Value; panelOwner.Value = owner; return new RouteLease(previous);
    }
    /// <summary>Включает открытие соединения, получение результатов и освобождение ресурсов, а не только выполнение команды.</summary>
    public static int ActiveCount => Volatile.Read(ref count);
    /// <summary>Представление ожидает подтверждения входа до начала работы БД. Ошибки наблюдателей не меняют результаты SQL.</summary>
    public static async Task<IDisposable> EnterAsync()
    {
        Guid id = Guid.NewGuid(); DatabaseActivityChange change;
        Guid? owner = panelOwner.Value;
        lock (sync) { count++; change = new(id, ++version, true, count) { PanelOwner = owner }; }
        await PublishAsync(change).ConfigureAwait(false);
        return new Lease(id, owner);
    }
    /// <summary>Регистрирует наблюдателя представления внутри процесса; удаление наблюдателя не отменяет работу БД.</summary>
    public static IDisposable Observe(Func<bool, Task> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (sync) observers.Add(observer);
        return new Subscription(observer);
    }
    /// <summary>Дополнительный наблюдатель идентификатора и счётчика; вход по-прежнему подтверждается до отправки SQL.</summary>
    public static IDisposable ObserveChanges(Func<DatabaseActivityChange, Task> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (sync) detailedObservers.Add(observer);
        return new DetailedSubscription(observer);
    }
    private static async Task PublishAsync(DatabaseActivityChange change)
    {
        Func<bool, Task>[] snapshot; Func<DatabaseActivityChange, Task>[] detailed;
        lock (sync) { snapshot = observers.ToArray(); detailed = detailedObservers.ToArray(); }
        foreach (var observer in snapshot)
            try { await observer(change.Entering).ConfigureAwait(false); } catch { /* Наблюдение интерфейса не должно менять отправку или последствия. */ }
        foreach (var observer in detailed)
            try { await observer(change).ConfigureAwait(false); } catch { /* Диагностика никогда не меняет последствия SQL. */ }
    }
    private sealed class Lease(Guid id, Guid? owner) : IDisposable
    {
        private int released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            DatabaseActivityChange change;
            lock (sync) { count--; change = new(id, ++version, false, count) { PanelOwner = owner }; }
            _ = PublishAsync(change);
        }
    }
    private sealed class RouteLease(Guid? previous) : IDisposable
    {
        private bool disposed;
        public void Dispose() { if (disposed) return; disposed = true; panelOwner.Value = previous; }
    }
    private sealed class BindingLease(object producer, string role, Guid owner) : IDisposable
    {
        public void Dispose()
        {
            lock (sync) if (panelBindings.TryGetValue(producer, out var values) && values.TryGetValue(role, out var current) && current == owner) values.Remove(role);
        }
    }
    private sealed class Subscription(Func<bool, Task> observer) : IDisposable
    {
        public void Dispose() { lock (sync) observers.Remove(observer); }
    }
    private sealed class DetailedSubscription(Func<DatabaseActivityChange, Task> observer) : IDisposable
    {
        public void Dispose() { lock (sync) detailedObservers.Remove(observer); }
    }
}
