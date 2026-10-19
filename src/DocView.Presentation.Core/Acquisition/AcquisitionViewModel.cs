using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Владелец отложенного списка входящей папки, неизменяемого множественного выбора и импорта с зафиксированным назначением.</summary>
public sealed class AcquisitionViewModel(IIncomingFileSource source, AcquisitionWorkflow workflow, int actorId,
    AcquisitionMode mode, AcquisitionTarget? target, IIncomingPreviewRenderer? renderer = null) : OwnedFeatureViewModel
{
    private ImmutableArray<IncomingFile> selected = [];
    private readonly CancellationTokenSource watching = new();
    private readonly SynchronizationContext? context = SynchronizationContext.Current;
    private Task? watchTask;
    private int refreshPosted;
    private long selectionVersion;
    private bool dirty, closing, watchingDisposed;
    private string? initialFile;
    /// <summary>Настраивает один начальный выбор, проверенный по источнику, без импорта, вымышленных идентификаторов и неограниченного поиска по каталогу.</summary>
    public void ConfigureInitialFile(string name)
    {
        if (Page is not null || initialFile is not null || closing || string.IsNullOrWhiteSpace(name) || name.Length > 1024 ||
            name is "." or ".." || name.IndexOfAny(['/', '\\', ':', '\0']) >= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        initialFile = name;
    }
    /// <summary>События каталога сделали текущую страницу недействительной; они не разрешают импорт или удаление источника.</summary>
    public bool IsStale { get; private set; }
    /// <summary>Запускает единственное собственное чтение событий источника при фактической загрузке окна; без опросного таймера и автоматического импорта.</summary>
    public void StartWatching()
    {
        if (watchTask is not null || closing) return;
        PropertyChanged += AfterAction;
        watchTask = ObserveAsync();
    }
    /// <summary>Исходные упорядоченные источники и назначение сохраняются, пока известный исход явно не допустит новый импорт.</summary>
    public AcquisitionRequest? CapturedImport { get; private set; }
    /// <summary>Исход импорта, независимый от обновления, предпросмотра и текущего выбора.</summary>
    public DeliveryReceipt? ImportReceipt { get; private set; }
    /// <summary>Допускается один новый импорт; повторный выбор не заменяет снимок с невыясненным исходом.</summary>
    public bool CanImport => !IsBusy && CapturedImport is null && !Selected.IsDefaultOrEmpty;
    /// <summary>Неизвестный исход или незавершённая очистка допускают только явное восстановление исходным владельцем, не повторный импорт.</summary>
    public bool CanReconcileImport => !IsBusy && ImportReceipt is { } receipt &&
        (receipt.State == DeliveryState.Unknown || receipt.Issue == DeliveryIssue.CleanupFailed);
    /// <summary>Новое явное действие допускается только после известного исхода и завершённой очистки источника.</summary>
    public bool CanBeginNewImport => !IsBusy && ImportReceipt is { State: DeliveryState.Accepted or DeliveryState.NotStarted } receipt &&
        receipt.Issue != DeliveryIssue.CleanupFailed;
    /// <summary>Текущая ограниченная страница; предпросмотр и импорт не перечисляют весь каталог в потоке интерфейса.</summary>
    public IncomingFilePage? Page { get; private set; }
    /// <summary>Загружаются дополнительные метаданные файлов с сохранением существующего выбора.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Порядок всего источника применяется перед ограниченной постраничной выборкой файлов.</summary>
    public IncomingFileSort Sort { get; private set; } = IncomingFileSort.Default;
    /// <summary>Сортировку колонок разрешают только поставщики с договором упорядоченного чтения.</summary>
    public bool CanSort => source is IIncomingFileSortedSource;
    /// <summary>Меняет порядок всего источника и обновляет первую страницу.</summary>
    public Task SortAsync(IncomingFileSort sort)
    {
        if (IsBusy || !CanSort || Sort == sort) return Task.CompletedTask;
        Sort = sort; return RefreshAsync();
    }
    private ValueTask<IncomingFilePage> ReadPageAsync(string? continuation, CancellationToken token) =>
        source is IIncomingFileSortedSource ordered ? ordered.ListSortedAsync(Sort, continuation, token) : source.ListAsync(continuation, token);
    /// <summary>Добавляет ограниченную порцию файлов без изменения зафиксированного импорта и владения предпросмотром.</summary>
    public Task LoadMoreAsync()
    {
        if (closing || IsBusy || Page?.Continuation is not { } continuation) return Task.CompletedTask;
        return RunAsync(async token =>
        {
            IsAppending = true; Changed();
            try
            {
                var page = await ReadPageAsync(continuation,token); token.ThrowIfCancellationRequested();
                Page = page with { Items = Page!.Items.Concat(page.Items).DistinctBy(file=>file.RelativeName,StringComparer.OrdinalIgnoreCase).ToImmutableArray() };
                Status = "Файлы: " + Page.Items.Length + ".";
            }
            finally { IsAppending = false; Changed(); }
        });
    }
    /// <summary>Явный множественный выбор текущей страницы; выбранные версии файлов остаются зафиксированными через await.</summary>
    public ImmutableArray<IncomingFile> Selected
    {
        get => selected;
        set { ImmutableArray<IncomingFile> next = value.IsDefault ? [] : value; if (selected.SequenceEqual(next)) return; selected = next; selectionVersion++; Preview = null; Changed(); }
    }
    /// <summary>Текущий ограниченный кадр предпросмотра, загружаемый только после точной готовности источника и освобождаемый при обновлении выбора.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Обновляет страницу, очищая устаревший выбор; обработчики уведомлений объединяют обновления без автоматического импорта.</summary>
    public Task RefreshAsync(string? continuation = null) => RunAsync(async token =>
    {
        if (initialFile is { } requested)
        {
            initialFile = null;
            var file = await source.FindAsync(requested, token) ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            token.ThrowIfCancellationRequested();
            Page = new([file], null); Selected = [file]; Preview = null; IsStale = false; Status = "Выбран файл для просмотра. Сохранение требует отдельной команды.";
            return;
        }
        var page = await ReadPageAsync(continuation, token); token.ThrowIfCancellationRequested();
        Page = page; Selected = []; Preview = null; IsStale = false; Status = "Файлы: " + page.Items.Length + ".";
    });
    /// <summary>Показывает один зафиксированный файл через существующий порт изолированной отрисовки, не открывая путь средствами интерфейса.</summary>
    public Task PreviewAsync()
    {
        if (Selected.Length != 1 || renderer is null) return Task.CompletedTask;
        var file = Selected[0]; var version = selectionVersion;
        return RunAsync(async token =>
        {
            IIncomingFileRead? held = null;
            for (int probe = 0; ; probe++)
            {
                try { held = await source.OpenReadyAsync(file, token); break; }
                catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), token); }
            }
            await using (held)
            {
                var frame = await renderer.RenderAsync(held, 0, token); FeaturePreviewRules.Validate(frame);
                token.ThrowIfCancellationRequested();
                if (selectionVersion != version) return;
                Preview = frame; Status = "Предпросмотр подготовлен.";
            }
        });
    }
    /// <summary>Импортирует точные выбранные версии и назначение через фактически предоставленный обработчик сохранения.</summary>
    public Task ImportAsync()
    {
        if (!CanImport) return Task.CompletedTask;
        var request = CapturedImport = new AcquisitionRequest(Guid.NewGuid(), actorId, mode, target, Selected);
        return RunAsync(async token => ShowImport(await workflow.ImportAsync(request, token)));
    }
    /// <summary>Восстанавливает только зафиксированное намерение через фактический обработчик сохранения; без новых источников и отправки сохранения.</summary>
    public Task ReconcileImportAsync()
    {
        if (!CanReconcileImport || CapturedImport is not { } request) return Task.CompletedTask;
        return RunAsync(async token => ShowImport(await workflow.ReconcileAsync(request, token)));
    }
    /// <summary>Явно отделяет новый импорт от завершённого или отклонённого; Unknown и незавершённая очистка сохраняют блокировку.</summary>
    public void BeginNewImport()
    {
        if (!CanBeginNewImport) return;
        CapturedImport = null; ImportReceipt = null; Receipt = null; Status = "Выберите файлы для нового приёма."; Changed();
    }
    private void ShowImport(DeliveryReceipt value)
    { ImportReceipt = value; Display(value, "Приём файлов подтверждён владельцем сохранения."); }
    /// <summary>Ожидает текущий импорт и останавливает наблюдатель и источник метаданных владельца; исходные файлы остаются целыми.</summary>
    public override async ValueTask DisposeAsync()
    {
        closing = true; PropertyChanged -= AfterAction;
        if (!watchingDisposed)
        {
            await watching.CancelAsync();
            if (watchTask is not null) await watchTask;
            watching.Dispose(); watchingDisposed = true;
        }
        await base.DisposeAsync(); Preview = null; await source.DisposeAsync();
    }

    private async Task ObserveAsync()
    {
        try
        {
            await foreach (var change in source.ChangesAsync(watching.Token).ConfigureAwait(false))
            { _ = change; ScheduleRefresh(); }
        }
        catch (OperationCanceledException) when (watching.IsCancellationRequested) { }
        catch { Publish(() => { IsStale = true; Status = "Наблюдение за папкой прервано. Обновите список."; Changed(); }); }
    }
    private void AfterAction(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    { if (dirty && !IsBusy && !closing && CapturedImport is null) ScheduleRefresh(); }
    private void ScheduleRefresh()
    {
        if (Interlocked.Exchange(ref refreshPosted, 1) != 0) return;
        Publish(() =>
        {
            Interlocked.Exchange(ref refreshPosted, 0);
            dirty = true; IsStale = true;
            if (!IsBusy && CapturedImport is null)
            {
                dirty = false;
                // RunAsync владеет этой задачей и наблюдает её, а закрытие ожидает. События при загрузке объединяются в одну следующую загрузку.
                _ = RefreshAsync();
            }
            else Changed();
        });
    }
    private void Publish(Action action)
    {
        void Invoke(object? unused) { if (!closing) action(); }
        if (context is null) Invoke(null); else context.Post(Invoke, null);
    }
}
