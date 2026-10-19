using System.Threading.Channels;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды владелец MVVM локального состояния отображения и одной ограниченной асинхронной очереди сохранения с объединением запросов.</summary>
/// <remarks>The View owns/awaits Initialize and Dispose, calls updates on its UI context, and never performs file I/O.
/// Latest immutable snapshots replace intermediate layout events. One consumer owns saves; exceptions are logged
/// by type without profile contents. Shutdown completes the queue and drains the last snapshot with a deadline.
/// No timers, unbounded fire-and-forget work or synchronous UI waits.</remarks>
public sealed class WorkspaceDisplayViewModel(IWorkspaceDisplayStore? store, ILogger logger) : IAsyncDisposable
{
    private readonly Channel<WorkspaceDisplayPreferences> queue = Channel.CreateBounded<WorkspaceDisplayPreferences>(
        new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource lifetime = new();
    private Task? consumer;
    private Task? initialization, disposal;
    private CancellationTokenSource? loading;
    private bool closed;
    /// <summary>Ложь после нечитаемого профиля или профиля будущей версии; локальные правки окна не должны затирать неизвестное сохранённое состояние.</summary>
    public bool CanPersist { get; private set; } = store is null;
    private readonly Dictionary<DocumentListStyle, DocumentListProfile> defaults = [];
    /// <summary>Текущий проверенный неизменяемый локальный снимок, независимый от настроек базы каталога.</summary>
    public WorkspaceDisplayPreferences Current { get; private set; } = WorkspaceDisplayPreferences.Default;
    /// <summary>Загружает один раз до начальной навигации; повторные вызовы разделяют наблюдаемую задачу первого владельца.</summary>
    /// <remarks>Initial owner cancellation propagates; shutdown cancels/drains this read separately from final saves.
    /// Invalid/unavailable local preferences retain defaults with a warning. No Dispatcher is required by storage.</remarks>
    public Task InitializeAsync(CancellationToken token = default) => closed ? Task.CompletedTask : initialization ??= InitializeCoreAsync(token);
    private async Task InitializeCoreAsync(CancellationToken token)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token); loading = cancellation;
        try
        {
            if (store is not null)
                try { var value = await store.ReadAsync(cancellation.Token); cancellation.Token.ThrowIfCancellationRequested(); value.Validate(); if (!closed) { Current = value; CanPersist = true; } }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                { logger.LogWarning("Display preferences read deadline expired; defaults retained"); }
                catch (Exception error) when (error is not OperationCanceledException) { logger.LogWarning("Display preferences unavailable ({ErrorType}); defaults retained", error.GetType().Name); }
            if (!closed)
            {
                consumer = ConsumeAsync();
                if (CanPersist && Current.UnifiedProfile is null)
                    Update(Current with { UnifiedProfile = Current.Profiles.FirstOrDefault(x => x.Style == DocumentListStyle.Work) ?? WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work) });
            }
        }
        finally { loading = null; }
    }
    /// <summary>Возвращает сохранённый стиль источника либо независимый профиль по умолчанию.</summary>
    public DocumentListProfile Profile(DocumentListStyle style)
    {
        if (IsMainList(style))
        {
            if (Current.UnifiedProfile is { } unified) return unified;
            style = DocumentListStyle.Work;
        }
        var saved = Current.Profiles.FirstOrDefault(x => x.Style == style); if (saved is not null) return saved;
        if (!defaults.TryGetValue(style, out var value)) { value = WorkspaceDisplayPreferences.DefaultProfile(style); defaults.Add(style, value); }
        return value;
    }
    /// <summary>Копирует подтверждённый профиль колонок и сортировки, ставит последний полный снимок в очередь.</summary>
    public void SetProfile(DocumentListProfile profile)
    {
        var copy = profile with { Columns = Array.AsReadOnly(profile.Columns.ToArray()) };
        Update(IsMainList(profile.Style) ? Current with { UnifiedProfile = copy with { Style = DocumentListStyle.Work } } : Current with
        { Profiles = Array.AsReadOnly(Current.Profiles.Where(x => x.Style != profile.Style).Append(copy).ToArray()) });
    }
    private static bool IsMainList(DocumentListStyle style) => style is not (DocumentListStyle.IncomingFax or DocumentListStyle.OutgoingFax or DocumentListStyle.Mail);
    /// <summary>Исходный ResetColumns удаляет сохранённые стили в явной области вызывающего, сохраняя посторонние настройки.</summary>
    /// <remarks>One immutable snapshot uses the existing bounded persistence owner. Unknown/future stored data
    /// cannot be overwritten by reset; a closed owner cannot accept it. Styles outside the scope remain unchanged.</remarks>
    public bool ResetDocumentProfiles(IReadOnlyCollection<DocumentListStyle> styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        if (styles.Count > Enum.GetValues<DocumentListStyle>().Length || styles.Any(style => !Enum.IsDefined(style)))
            throw new ArgumentException("Invalid document style scope.", nameof(styles));
        if (closed || !CanPersist) return false;
        var reset = styles.ToHashSet();
        if (reset.Count == 0) return true;
        foreach (var style in reset) defaults.Remove(style);
        Update(Current with { Profiles = Array.AsReadOnly(Current.Profiles.Where(profile => !reset.Contains(profile.Style)).ToArray()),
            UnifiedProfile = reset.Any(IsMainList) ? WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work) : Current.UnifiedProfile });
        return true;
    }
    /// <summary>Обновляет явную компоновку сообщений и разделителей, сохраняя независимые стили списков.</summary>
    public void SetLayout(WorkspaceLayoutPreference layout) => Update(Current with { Layout = layout });
    /// <summary>Подтверждает локальные значения связей по умолчанию для будущих всплывающих окон, сохраняя компоновку и профили списков.</summary>
    public void SetLinkPreferences(DocumentLinkDisplayPreference preferences) => Update(Current with { Links = preferences });
    /// <summary>Фиксирует только уже показанную разрешённую область просмотра, сохраняя другие поля локального профиля.</summary>
    public void SetLastViewport(LastImageViewport value)
    { if (Current.LastViewport != value) Update(Current with { LastViewport = value }); }
    private void Update(WorkspaceDisplayPreferences value)
    {
        if (closed) return; value.Validate(); Current = value;
        if (store is not null && CanPersist && !queue.Writer.TryWrite(value)) throw new InvalidOperationException("Display queue closed.");
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var value in queue.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                if (store is null) continue;
                try { await store.WriteAsync(value, lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { break; }
                catch (Exception error) { logger.LogWarning("Display preferences save failed ({ErrorType})", error.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    /// <summary>Наблюдает последнее сохранение; срок завершения отменяет согласованный файловый ввод-вывод, не оставляя отдельный фоновый обработчик.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    {
        closed = true; queue.Writer.TryComplete(); loading?.Cancel(); lifetime.CancelAfter(TimeSpan.FromSeconds(6));
        if (initialization is not null)
            try { await initialization.ConfigureAwait(false); } catch (OperationCanceledException) { }
        if (consumer is not null) await consumer.ConfigureAwait(false); lifetime.Dispose();
    }
}
