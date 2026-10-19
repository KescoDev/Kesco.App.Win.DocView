using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды поздний исход браузера; не содержит адресов навигации и диагностики страницы или собственного кода.</summary>
public enum ElectronicFormDisplayState
{
    /// <summary>Разрешённая страница завершила начальную навигацию.</summary>
    Loaded,
    /// <summary>Попытка навигации отклонена настроенным правилом браузера.</summary>
    Blocked,
    /// <summary>Собственный браузер или транспорт завершился ошибкой после открытия.</summary>
    Failed
}

/// <summary>Возможность адаптера интерфейса для разрешённой формы; реализации владеют ресурсами браузера и конечными сроками собственных операций.</summary>
public interface IElectronicFormDisplay
{
    /// <summary>Сообщает безопасное позднее состояние в контексте представления; владелец отсоединяется до уничтожения отображения.</summary>
    event Action<ElectronicFormDisplayState>? StateChanged;
    /// <summary>Показывает определённый разрешённый адрес; вызывающий управляет отменой и ожидает завершения.</summary>
    Task ShowAsync(Uri address, CancellationToken token);
    /// <summary>Показывает адрес, полученный новым чтением документа с проверкой доступа и точным происхождением в области этого документа.</summary>
    Task ShowDocumentAsync(Uri address, CancellationToken token) => ShowAsync(address, token);
    /// <summary>Очищает пиксели и возможности страницы, наблюдает завершение собственного браузера.</summary>
    Task ClearAsync(CancellationToken token);
}

/// <summary>Независимая от среды координация MVVM выбора электронного варианта и навигации браузера с повторной проверкой доступа.</summary>
/// <remarks>One capacity-one coalescing queue consumes preview selection changes. A replacement cancels the active
/// navigation; no task per PropertyChanged or polling timer. The supplied dispatch delegate runs callbacks on the
/// presentation context without introducing a framework dependency. All producer calls and disposal originate on
/// that context. Composition supplies trusted origins/fallback; this controller never invents production URLs,
/// grants selection permissions, saves forms or owns the borrowed preview/display. Close drains its consumer.</remarks>
public sealed class ElectronicFormViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly PreviewViewModel preview;
    private readonly ElectronicFormNavigationService navigation;
    private readonly IElectronicFormDisplay display;
    private readonly Func<Func<Task>, Task> dispatch;
    private readonly IReadOnlySet<string> origins;
    private readonly Uri? fallback;
    private readonly bool mainWindow;
    private readonly ILogger logger;
    private readonly Channel<Intent> changes = Channel.CreateBounded<Intent>(new BoundedChannelOptions(1)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private CancellationTokenSource? request;
    private Intent? wanted;
    private long generation;
    private bool closed;
    private Task? disposal;
    private string status = "";
    /// <summary>Безопасный текст доступности, загрузки и ошибок формы без URI и содержимого страницы.</summary>
    public string Status => status;
    public bool IsLoading { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Связывает предпросмотр представления с заимствованными портами навигации и браузера; браузер не открывается до выбора электронных данных.</summary>
    public ElectronicFormViewModel(PreviewViewModel preview, ElectronicFormNavigationService navigation,
        IElectronicFormDisplay display, Func<Func<Task>, Task> dispatch, IReadOnlySet<string> origins, Uri? fallback, bool mainWindow, ILogger logger)
    {
        this.preview = preview; this.navigation = navigation; this.display = display; this.dispatch = dispatch;
        this.origins = new HashSet<string>(origins, StringComparer.Ordinal); this.fallback = fallback; this.mainWindow = mainWindow; this.logger = logger;
        preview.PropertyChanged += Changed; display.StateChanged += DisplayChanged; consumer = ConsumeAsync(); QueueSelection();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PreviewViewModel.SelectedVariant) or nameof(PreviewViewModel.IsContentBusy)) QueueSelection();
    }
    /// <summary>Фиксирует неизменяемое намерение и немедленно отменяет вытесненную работу до её принятия последовательным обработчиком.</summary>
    private void QueueSelection()
    {
        if (closed) return;
        var key = !preview.IsContentBusy && preview.SelectedVariant is { Kind: ContentVariantKind.ElectronicData } data ? data : (DocumentContentKey?)null;
        var context = key is null ? null : preview.ContentContext;
        if (wanted is { } previous && previous.Context == context && previous.Key == key) return;
        logger.LogInformation("Electronic form intent changed; generation {FormGeneration}, document {DocumentId}, variant {FormVariant}, content busy {ContentBusy}, previous generation {PreviousFormGeneration}, cancellation {FormCancellationReason}",
            generation + 1, preview.ContentDocumentId, key?.Kind, preview.IsContentBusy, wanted?.Generation,
            preview.IsContentBusy ? "ContentRefresh" : key is null ? "SelectionCleared" : "SelectionReplaced");
        wanted = new(context, key, ++generation); request?.Cancel(); changes.Writer.TryWrite(wanted);
    }
    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var intent in changes.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
                await dispatch(() => ApplyAsync(intent)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    /// <summary>Работает в контексте представления; определение данных базы остаётся в Application, собственное время жизни — в адаптере отображения.</summary>
    private async Task ApplyAsync(Intent intent)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(preview, "Browser");
        if (closed || intent.Generation != generation) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); request = source;
        IsLoading = intent.Key is not null; PropertyChanged?.Invoke(this, new(nameof(IsLoading)));
        using var operation = logger.BeginScope(new Dictionary<string, object?>
        { ["DocumentId"] = intent.Key?.Value, ["FormGeneration"] = intent.Generation, ["ParentOperationId"] = Guid.NewGuid() });
        try
        {
            logger.LogInformation("Electronic form display clear requested; generation {FormGeneration}, reason {FormCancellationReason}", intent.Generation, "AdoptLatestIntent");
            await display.ClearAsync(source.Token);
            if (intent.Context is null || intent.Key is null) { SetStatus(""); return; }
            SetStatus("Загрузка электронной формы…");
            // Выбор электронных данных соответствует исходному пути ShowWebPanel=true. Subscribe является
            // локальным идентификатором представления (DocControl.RefreshDoc), а не полномочиями базы данных.
            var address = await navigation.ResolveAsync(intent.Context, intent.Key.Value.Value, preview.ElectronicFormSubscription, mainWindow, true, fallback, origins, source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (intent.Generation != generation) return;
            logger.LogInformation("Electronic form display open requested; generation {FormGeneration}, subscription {FormSubscription}", intent.Generation, preview.ElectronicFormSubscription);
            await display.ShowDocumentAsync(address, source.Token); source.Token.ThrowIfCancellationRequested();
            if (intent.Generation == generation) SetStatus("Электронная форма");
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        { logger.LogInformation("Electronic form navigation cancelled; generation {FormGeneration}, latest generation {LatestFormGeneration}, closing {FormClosing}", intent.Generation, generation, closed); }
        catch (Exception error)
        {
            logger.LogWarning("Electronic form view failed: {ExceptionType}", error.GetType().Name);
            if (intent.Generation == generation) SetStatus(error is DocumentContentException ? error.Message : "Не удалось открыть электронную форму.");
            try { await display.ClearAsync(CancellationToken.None); }
            catch (Exception cleanup) { logger.LogWarning("Electronic form cleanup failed: {ExceptionType}", cleanup.GetType().Name); }
        }
        finally
        {
            if (ReferenceEquals(request, source)) request = null;
            IsLoading = false; PropertyChanged?.Invoke(this, new(nameof(IsLoading)));
        }
    }
    private void SetStatus(string value) { status = value; PropertyChanged?.Invoke(this, new(nameof(Status))); }
    /// <summary>Сообщает позднюю ошибку Chromium без повтора навигации и запуска работы из обратного вызова IPC.</summary>
    private void DisplayChanged(ElectronicFormDisplayState state)
    {
        if (closed || wanted?.Key is null) return;
        logger.LogInformation("Electronic form display state {FormState}; generation {FormGeneration}, document {DocumentId}", state, wanted.Generation, wanted.Key?.Value);
        SetStatus(state switch
        {
            ElectronicFormDisplayState.Loaded => "Электронная форма",
            ElectronicFormDisplayState.Blocked => "Переход веб-формы запрещён настройками.",
            _ => "Процесс просмотра электронной формы завершился с ошибкой. Обновите документ."
        });
    }
    /// <summary>Отменяет действительность навигации, ожидает собственный обработчик и очищает заимствованное отображение; не освобождает предпросмотр чужого окна.</summary>
    public ValueTask DisposeAsync()
    {
        if (disposal is not null) return new(disposal);
        logger.LogInformation("Electronic form controller dispose requested; generation {FormGeneration}, document {DocumentId}, reason {FormCancellationReason}", generation, preview.ContentDocumentId, "ControllerOwnerDispose");
        closed = true; generation++; preview.PropertyChanged -= Changed; display.StateChanged -= DisplayChanged; request?.Cancel(); changes.Writer.TryComplete();
        return new(disposal = CloseAsync());
    }
    private async Task CloseAsync()
    {
        await lifetime.CancelAsync();
        try { await consumer; } finally { await display.ClearAsync(CancellationToken.None); lifetime.Dispose(); }
    }
    private sealed record Intent(DocumentReadContext? Context, DocumentContentKey? Key, long Generation);
}
