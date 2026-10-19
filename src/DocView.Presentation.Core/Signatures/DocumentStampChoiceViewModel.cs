using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимое от среды состояние выбора штампа исходной системы: метаданные, нужные согласования и один отложенный предпросмотр выбранного изображения.</summary>
/// <remarks>The owning view activates LoadCommand and awaits SelectAsync on its serialized presentation context.
/// Selection replacement cancels/retires old results. Parent invalidates on source/authority change and awaits
/// disposal before releasing dependencies. Accept yields only a placement draft; signing/force-save remain
/// separate workflows. No WPF, global cache, polling timer or eager bitmap collection.</remarks>
public sealed class DocumentStampChoiceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSignatureSnapshot baseline;
    private readonly DocumentStampCatalogService catalog;
    private readonly DocumentStampPlacementService placement;
    private readonly ILogger logger;
    private readonly LatestOperation preview = new();
    private readonly CancellationTokenSource lifetime = new();
    private DocumentStampChoiceReview? review;
    private DocumentStampPlacementDraft? prepared;
    private bool stopping, invalidated, loadingPreview;
    private long generation;
    private Task? disposal;

    /// <summary>Строки только с метаданными, включая сейчас недоступные варианты; личные подписи не журналируются.</summary>
    public IReadOnlyList<DocumentStampDefinition> Definitions { get; private set; } = [];
    /// <summary>Выбранный идентификатор метаданных; не означает готовность внешнего вида и разрешение размещения.</summary>
    public int? SelectedId { get; private set; }
    /// <summary>Только текущий выбранный вид; представление заимствует неизменяемые пиксели и освобождает прежние ссылки по уведомлению.</summary>
    public StampBitmap? Preview => prepared?.Bitmap;
    /// <summary>Декодирование текущего выбора ожидает завершения; принятие до этого недоступно.</summary>
    public bool IsLoadingPreview => loadingPreview;
    /// <summary>Выполняется открытие или перезагрузка списка; выбор не использует частично заменённую проверку.</summary>
    public bool IsLoadingDefinitions => LoadCommand.IsRunning;
    /// <summary>Исходное требование согласования недоступного варианта только для отображения, не для диагностики.</summary>
    public string RequiredSignatures { get; private set; } = "";
    /// <summary>Безопасное сообщение ошибки загрузки или недоступности либо объяснение пустого списка выбора.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Только явное принятие создаёт результат; не является подтверждением подписи или сохранения.</summary>
    public DocumentStampPlacementDraft? Result { get; private set; }
    /// <summary>Явная отмена или освобождение без принятого выбора; не является результатом размещения.</summary>
    public bool IsCancelled { get; private set; }
    /// <summary>Загружает только метаданные определений при явном открытии или перезагрузке диалога.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Передаёт подготовленный текущий черновик родительскому процессу размещения без записи в базу данных.</summary>
    public AsyncUiCommand AcceptCommand { get; }
    /// <summary>Отменяет ожидающие чтения и предпросмотр, завершает выбор без выбранного черновика.</summary>
    public AsyncUiCommand CancelCommand { get; }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует текущую родительскую проверку подписи реального изображения без запуска ввода-вывода и декодирования всех определений.</summary>
    public DocumentStampChoiceViewModel(DocumentSignatureSnapshot baseline, DocumentStampCatalogService catalog,
        DocumentStampPlacementService placement, ILogger<DocumentStampChoiceViewModel> logger)
    {
        this.baseline = baseline ?? throw new ArgumentNullException(nameof(baseline));
        this.catalog = catalog; this.placement = placement; this.logger = logger;
        if (!baseline.CanAdd(DocumentSignatureKind.Stamp)) throw new ArgumentException("Stamp choice is unavailable.", nameof(baseline));
        LoadCommand = new((_, token) => LoadAsync(token), logger, _ => Active);
        AcceptCommand = new((_, _) =>
        {
            Result = prepared; Changed(); return Task.CompletedTask;
        }, logger, _ => Active && !LoadCommand.IsRunning && !loadingPreview && prepared is not null && prepared.Definition?.Id == SelectedId);
        CancelCommand = new((_, _) =>
        {
            IsCancelled = true; lifetime.Cancel(); ResetSelection(); Definitions = []; review = null; Changed(); return Task.CompletedTask;
        }, logger, _ => !stopping && Result is null && !IsCancelled);
        LoadCommand.PropertyChanged += LoadingChanged;
    }

    /// <summary>Заменяет только предпросмотр; недоступные строки показывают нужные согласования без запроса байтов.</summary>
    public Task SelectAsync(int? stampId, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!Active || LoadCommand.IsRunning || review is null) return Task.CompletedTask;
        var selected = stampId is null ? null : Definitions.SingleOrDefault(x => x.Id == stampId);
        if (stampId is not null && selected is null) throw new ArgumentException("Unknown stamp selection.", nameof(stampId));
        ResetSelection(); SelectedId = stampId; RequiredSignatures = selected?.RequiredSignatures ?? ""; Status = "";
        long captured = generation; var capturedReview = review;
        if (selected?.CanPlace != true)
        {
            if (selected is not null) Status = "Для этого штампа не выполнены требования к подписям или правам.";
            Changed(); return Task.CompletedTask;
        }
        bool Current() => Active && captured == generation && SelectedId == selected.Id;
        return preview.RunAsync(ct => placement.PrepareAsync(capturedReview, selected.Id, ct), result =>
        {
            if (!Current()) return;
            if (result.Outcome == DocumentStampReviewOutcome.Available && result.Draft is { } draft && draft.Definition?.Id == selected.Id)
                prepared = draft;
            else
            {
                prepared = null; Status = result.Outcome == DocumentStampReviewOutcome.Denied
                    ? "Право на постановку штампа больше недоступно. Обновите документ."
                    : "Документ или определение штампа изменились. Обновите документ.";
            }
            Changed();
        }, error =>
        {
            if (!Current()) return;
            logger.LogWarning("Selected stamp preview failed with {ExceptionType}", error.GetType().Name);
            prepared = null; Status = "Не удалось подготовить выбранный штамп."; Changed();
        }, busy => { if (Current()) { loadingPreview = busy; Changed(); } }, token);
    }

    /// <summary>Родитель завершает этот зафиксированный контекст при любом переходе содержимого или полномочий; тот же диалог не переназначается неявно.</summary>
    public void Invalidate()
    {
        if (stopping) return;
        invalidated = true; lifetime.Cancel(); ResetSelection(); Definitions = []; review = null; Result = null;
        Status = "Документ изменился. Закройте выбор штампа и откройте его заново."; Changed();
    }

    private bool Active => !stopping && !invalidated && !IsCancelled && Result is null;
    private async Task LoadAsync(CancellationToken token)
    {
        using var loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        var linkedToken = loadCancellation.Token;
        ResetSelection(); Definitions = []; review = null; Status = ""; Changed();
        try
        {
            var result = await catalog.ReadAsync(baseline, linkedToken);
            linkedToken.ThrowIfCancellationRequested();
            if (!Active) return;
            if (result.Outcome == DocumentStampReviewOutcome.Available && result.Review is { } current)
            {
                review = current; Definitions = current.Definitions;
                if (Definitions.Count == 0) Status = "Для этого изображения нет доступных определений штампов.";
            }
            else Status = "Документ или права изменились. Откройте выбор штампа заново.";
        }
        catch (OperationCanceledException) when (linkedToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            logger.LogWarning("Stamp chooser loading failed with {ExceptionType}", error.GetType().Name);
            if (Active) Status = "Не удалось загрузить список штампов.";
        }
        finally { Changed(); }
    }
    private void ResetSelection()
    { generation++; preview.Cancel(); prepared = null; SelectedId = null; loadingPreview = false; RequiredSignatures = ""; }
    private void LoadingChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed()
    {
        if (stopping) return;
        AcceptCommand.NotifyCanExecuteChanged(); CancelCommand.NotifyCanExecuteChanged(); LoadCommand.NotifyCanExecuteChanged();
        PropertyChanged?.Invoke(this, new(null));
    }
    /// <summary>Отменяет команды и последний предпросмотр, ожидает завершения до освобождения данных и подписок диалогом.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; lifetime.Cancel(); ResetSelection(); LoadCommand.PropertyChanged -= LoadingChanged;
        await LoadCommand.DisposeAsync(); await AcceptCommand.DisposeAsync(); await CancelCommand.DisposeAsync(); await preview.DisposeAsync();
        // Владение принятым черновиком передаётся родителю; закрытие диалога выбора не должно стирать результат.
        if (Result is null) IsCancelled = true;
        Definitions = []; review = null; prepared = null; PropertyChanged = null; lifetime.Dispose();
    }
}
