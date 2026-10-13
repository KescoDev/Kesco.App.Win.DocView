using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Lazy incoming-folder list and immutable multi-selection/import owner with a captured target.</summary>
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
    /// <summary>Configures one source-verified startup selection, without import, invented IDs or an unbounded directory search.</summary>
    public void ConfigureInitialFile(string name)
    {
        if (Page is not null || initialFile is not null || closing || string.IsNullOrWhiteSpace(name) || name.Length > 1024 ||
            name is "." or ".." || name.IndexOfAny(['/', '\\', ':', '\0']) >= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        initialFile = name;
    }
    /// <summary>Directory events invalidated the current page; they never authorize import or source deletion.</summary>
    public bool IsStale { get; private set; }
    /// <summary>Begins the single owned source-event reader when the actual window loads; no polling timer or auto-import.</summary>
    public void StartWatching()
    {
        if (watchTask is not null || closing) return;
        PropertyChanged += AfterAction;
        watchTask = ObserveAsync();
    }
    /// <summary>Original ordered sources and target retained until a known outcome explicitly admits a new import.</summary>
    public AcquisitionRequest? CapturedImport { get; private set; }
    /// <summary>Import outcome independent of refresh, preview and current selection.</summary>
    public DeliveryReceipt? ImportReceipt { get; private set; }
    /// <summary>One fresh import may start; reselection cannot replace an unresolved capture.</summary>
    public bool CanImport => !IsBusy && CapturedImport is null && !Selected.IsDefaultOrEmpty;
    /// <summary>Unknown or retained cleanup permits only explicit original-owner recovery, never a repeated import.</summary>
    public bool CanReconcileImport => !IsBusy && ImportReceipt is { } receipt &&
        (receipt.State == DeliveryState.Unknown || receipt.Issue == DeliveryIssue.CleanupFailed);
    /// <summary>Explicit new action is admitted only after a known outcome and completed source cleanup.</summary>
    public bool CanBeginNewImport => !IsBusy && ImportReceipt is { State: DeliveryState.Accepted or DeliveryState.NotStarted } receipt &&
        receipt.Issue != DeliveryIssue.CleanupFailed;
    /// <summary>Current bounded page; preview/import never enumerate the whole directory on the UI thread.</summary>
    public IncomingFilePage? Page { get; private set; }
    /// <summary>Additional file metadata is loading, with the existing selection retained.</summary>
    public bool IsAppending { get; private set; }
    /// <summary>Source-wide ordering is applied before bounded file paging.</summary>
    public IncomingFileSort Sort { get; private set; } = IncomingFileSort.Default;
    /// <summary>Only providers with an ordered read contract enable column sorting.</summary>
    public bool CanSort => source is IIncomingFileSortedSource;
    /// <summary>Changes whole-source ordering and refreshes the first page.</summary>
    public Task SortAsync(IncomingFileSort sort)
    {
        if (IsBusy || !CanSort || Sort == sort) return Task.CompletedTask;
        Sort = sort; return RefreshAsync();
    }
    private ValueTask<IncomingFilePage> ReadPageAsync(string? continuation, CancellationToken token) =>
        source is IIncomingFileSortedSource ordered ? ordered.ListSortedAsync(Sort, continuation, token) : source.ListAsync(continuation, token);
    /// <summary>Appends a bounded file portion without touching captured import or preview ownership.</summary>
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
    /// <summary>Explicit current-page multi-selection; selected file versions remain captured across await.</summary>
    public ImmutableArray<IncomingFile> Selected
    {
        get => selected;
        set { ImmutableArray<IncomingFile> next = value.IsDefault ? [] : value; if (selected.SequenceEqual(next)) return; selected = next; selectionVersion++; Preview = null; Changed(); }
    }
    /// <summary>Current bounded preview frame, loaded only after exact source readiness and released on selection refresh.</summary>
    public PageFrame? Preview { get; private set; }
    /// <summary>Refreshes a page, clearing stale selection; notification handlers coalesce a refresh without auto-import.</summary>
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
    /// <summary>Previews one captured file through the existing isolated renderer port, never opens a UI path.</summary>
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
    /// <summary>Imports the exact selected versions and target through the actual supplied save consumer.</summary>
    public Task ImportAsync()
    {
        if (!CanImport) return Task.CompletedTask;
        var request = CapturedImport = new AcquisitionRequest(Guid.NewGuid(), actorId, mode, target, Selected);
        return RunAsync(async token => ShowImport(await workflow.ImportAsync(request, token)));
    }
    /// <summary>Recovers only the captured intent through the actual B13 consumer; no new sources or save dispatch.</summary>
    public Task ReconcileImportAsync()
    {
        if (!CanReconcileImport || CapturedImport is not { } request) return Task.CompletedTask;
        return RunAsync(async token => ShowImport(await workflow.ReconcileAsync(request, token)));
    }
    /// <summary>Explicitly separates a new import from a completed/refused one; Unknown and retained cleanup stay blocked.</summary>
    public void BeginNewImport()
    {
        if (!CanBeginNewImport) return;
        CapturedImport = null; ImportReceipt = null; Receipt = null; Status = "Выберите файлы для нового приёма."; Changed();
    }
    private void ShowImport(DeliveryReceipt value)
    { ImportReceipt = value; Display(value, "Приём файлов подтверждён владельцем сохранения."); }
    /// <summary>Drains current import and stops this owner's watcher/metadata source; original files remain intact.</summary>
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
                // RunAsync owns/observes this task and close awaits it. Events during the load coalesce into one next load.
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
