using System.ComponentModel;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Отложенный предпросмотр независимой копии; владеет закрытой для изменений копией только после подтверждения передачи рабочим столом.</summary>
/// <remarks>The remainder host constructs this on its presentation context and awaits the first real
/// rendered page before accepting ownership. One command renders one bounded current page; no thumbnail
/// prefetch/full-page cache. Close cancels and joins every request before releasing an accepted copy.
/// A failed lease disposal retains ownership and permits a later explicit close retry.</remarks>
public sealed class DocumentDetachedCopyViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentDetachedCopy copy;
    private readonly ILogger logger;
    private CancellationTokenSource? active;
    private Task? shutdown;
    private bool closing, ownsCopy, disposed;

    /// <summary>Заимствует новую подготовленную копию; создание состояния не отрисовывает её и не передаёт время жизни.</summary>
    public DocumentDetachedCopyViewModel(DocumentDetachedCopy copy, ILogger<DocumentDetachedCopyViewModel> logger)
    {
        this.copy = copy ?? throw new ArgumentNullException(nameof(copy));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        LoadCommand = new((_, ct) => RenderAsync(0, ct), logger, _ => !closing && !IsBusy && Frame is null);
        SelectCommand = new((page, ct) => RenderAsync((int)page! - 1, ct), logger,
            page => !closing && !IsBusy && page is int number && number >= 1 && number <= PageCount);
        LoadCommand.PropertyChanged += CommandChanged; SelectCommand.PropertyChanged += CommandChanged;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Число исследованных метаданных; перечисление не загружает пиксели.</summary>
    public int PageCount => copy.PageCount;
    /// <summary>Номер успешно показанной страницы с единицы, ноль до первой отрисовки.</summary>
    public int PageNumber { get; private set; }
    /// <summary>Текущий неизменяемый ограниченный буфер отображения, освобождаемый при закрытии; не является исходными байтами или правом удержания файла.</summary>
    public PageFrame? Frame { get; private set; }
    /// <summary>Фактическая готовность первой отрисовки, необходимая согласованию передачи платформе.</summary>
    public bool IsReady => Frame is not null && !closing;
    /// <summary>Наблюдаемая отрисовка запрещает приём страниц.</summary>
    public bool IsBusy => LoadCommand.IsRunning || SelectCommand.IsRunning;
    /// <summary>Краткое состояние отрисовки или ошибки без путей источника и текста исключений зависимостей.</summary>
    public string Status { get; private set; } = "Загрузка копии…";
    /// <summary>Собственная задача готовности первой страницы; узел размещения должен дождаться фактического завершения.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Загружает только выбранную страницу с отсчётом от единицы через существующее изолированное собственное средство отрисовки.</summary>
    public AsyncUiCommand SelectCommand { get; }

    /// <summary>Синхронно закрепляет владение после фактической готовности видимого окна и отрисовки.</summary>
    public void AcceptOwnership()
    {
        if (!IsReady || ownsCopy || disposed) throw new InvalidOperationException("Copy transfer is not ready.");
        ownsCopy = true;
    }
    /// <summary>Отрисовывает одну ограниченную страницу с заимствованием права удержания неизменяемой копии; отмена команды учитывается до публикации пикселей.</summary>
    private async Task RenderAsync(int page, CancellationToken token)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token); active = request;
        try
        {
            var frame = await copy.RenderAsync(page, 1600, 1600, request.Token);
            request.Token.ThrowIfCancellationRequested();
            Frame = frame; PageNumber = page + 1; Status = $"Страница {PageNumber} из {PageCount}";
        }
        catch (OperationCanceledException) { Status = "Загрузка отменена."; }
        catch (Exception error)
        { Failure(error); Status = "Не удалось загрузить страницу. Повторите выбор."; }
        finally { active = null; Changed(); }
    }
    private void CommandChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed()
    { LoadCommand.NotifyCanExecuteChanged(); SelectCommand.NotifyCanExecuteChanged(); PropertyChanged?.Invoke(this, new(null)); }
    private void Failure(Exception error)
    { try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Independent copy preview failed with {ExceptionType}", error.GetType().Name); } catch { } }

    /// <summary>Прекращает приём, ожидает отрисовки и освобождает только фактически переданное право удержания неизменяемой копии.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null && !shutdown.IsFaulted) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shutdown = completion.Task; _ = DrainAsync(completion); return new(shutdown);
    }
    /// <summary>Публикует одно допускающее повтор подтверждение завершения после остановки обработчиков отрисовки; ошибка собственного освобождения сохраняет принятого владельца.</summary>
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true;
            try { active?.Cancel(); } catch (Exception error) { Failure(error); }
            await Task.WhenAll(LoadCommand.DisposeAsync().AsTask(), SelectCommand.DisposeAsync().AsTask());
            Frame = null;
            if (ownsCopy) { await copy.DisposeAsync(); ownsCopy = false; }
            LoadCommand.PropertyChanged -= CommandChanged; SelectCommand.PropertyChanged -= CommandChanged;
            disposed = true; Changed(); completion.TrySetResult();
        }
        catch (Exception error) { Failure(error); completion.TrySetException(error); }
    }
}
