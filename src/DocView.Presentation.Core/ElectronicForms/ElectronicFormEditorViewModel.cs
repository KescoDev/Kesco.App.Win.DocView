using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Принадлежащее представлению взаимодействие браузера и вариантов для AddEForm; объекты браузера не входят в переносимое состояние.</summary>
public interface IElectronicFormEditorInteraction
{
    /// <summary>Выбирает фактический электронный вариант через обычный процесс содержимого.</summary>
    Task SelectExistingAsync(int documentId, CancellationToken token);
    /// <summary>Показывает уже определённый разрешённый серверный редактор; реализация владеет ресурсами Chromium и навигации.</summary>
    Task ShowEditorAsync(Uri address, CancellationToken token);
    /// <summary>Обновляет сохранённые варианты документа после явного наблюдения базы данных, а не по предположению из загрузки страницы.</summary>
    Task RefreshContentAsync(int documentId, CancellationToken token);
    /// <summary>Очищает принадлежащий модели редактор и наблюдает ограниченное завершение браузера; не отменяет серверные сохранения.</summary>
    Task ClearAsync(CancellationToken token);
}

/// <summary>Состояние электронного редактора существующего документа с раздельными открытием страницы и наблюдением сохранённых данных.</summary>
/// <remarks>One observed command at a time, explicit origin/ID, no fabricated metadata write, automatic work placement,
/// guessed history or URL-derived document identity. A loaded page does not mean a saved form. Production editor URLs
/// remain configuration gates; the same Chromium adapter serves real and explicitly marked test transport pages.
/// Called on presentation context. Owner awaits disposal; server-side cancellation cannot promise rollback.</remarks>
public sealed class ElectronicFormEditorViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ElectronicFormEditorService service;
    private readonly IElectronicFormEditorInteraction interaction;
    private readonly DocumentReadContext context;
    private readonly int documentId;
    private readonly bool mainWindow, showWebPanel;
    private readonly Guid subscription;
    private readonly Uri? fallback;
    private readonly IReadOnlySet<string> origins;
    private readonly AsyncUiCommand[] commands;
    private readonly ILogger logger;
    private Task? disposal;
    private bool stopping, busy;
    private Uri? acceptedAddress;
    /// <summary>Безопасное состояние операции; адреса и содержимое форм не попадают в диагностику.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Разрешённый внешний редактор открыт; само по себе это не доказывает сохранение электронных данных.</summary>
    public bool EditorOpened { get; private set; }
    /// <summary>Только свежее разрешённое чтение базы данных может подтвердить сохранённые данные.</summary>
    public bool PersistedFormObserved { get; private set; }
    /// <summary>Фактически завершённый маршрут, не выводимый из видимости окна.</summary>
    public ElectronicFormRouteResult LastRouteResult { get; private set; } = new(ElectronicFormRouteState.Pending);
    /// <summary>Выбирает существующую форму или запускает настроенный серверный редактор; никогда не вставляет фиктивные данные формы.</summary>
    public AsyncUiCommand OpenCommand { get; }
    /// <summary>Явный ответ на сохранение или уведомление: повторно прочитать фиксированный документ и обновить фактическое содержимое при наличии данных.</summary>
    public AsyncUiCommand ObserveSavedCommand { get; }
    /// <summary>Повторно проверяет уже принадлежащий модели маршрут без замены неизменившегося браузера или повторного сохранения.</summary>
    public AsyncUiCommand RecheckRouteCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует настройки и идентификатор документа; ввод-вывод и браузер не запускаются до OpenCommand.</summary>
    public ElectronicFormEditorViewModel(ElectronicFormEditorService service, IElectronicFormEditorInteraction interaction,
        DocumentReadContext context, int documentId, bool mainWindow, bool showWebPanel, Guid subscription,
        Uri? fallback, IReadOnlySet<string> origins, ILogger<ElectronicFormEditorViewModel> logger)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        this.service = service; this.interaction = interaction; this.context = context; this.documentId = documentId;
        this.mainWindow = mainWindow; this.showWebPanel = showWebPanel; this.subscription = subscription; this.fallback = fallback;
        this.origins = new HashSet<string>(origins, StringComparer.Ordinal); this.logger = logger;
        OpenCommand = new((_, token) => OpenAsync(token), logger, _ => !stopping && !busy, Failed);
        ObserveSavedCommand = new((_, token) => ObserveAsync(token), logger, _ => !stopping && !busy, Failed);
        RecheckRouteCommand = new((_, token) => RecheckAsync(token), logger, _ => !stopping && !busy, Failed);
        commands = [OpenCommand, ObserveSavedCommand, RecheckRouteCommand];
    }
    private async Task OpenAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; LastRouteResult = new(ElectronicFormRouteState.Pending); PersistedFormObserved = false;
        Status = "Получение электронной формы…"; Changed();
        try
        {
            var plan = await service.PrepareAsync(context, documentId, mainWindow, showWebPanel, subscription, fallback, origins, token);
            token.ThrowIfCancellationRequested();
            switch (plan.Action)
            {
                case ElectronicFormEditorAction.SelectExisting:
                    await interaction.SelectExistingAsync(documentId, token); token.ThrowIfCancellationRequested();
                    PersistedFormObserved = true; LastRouteResult = new(ElectronicFormRouteState.SelectedPersisted); Status = "Электронная форма открыта."; break;
                case ElectronicFormEditorAction.LaunchEditor:
                    PersistedFormObserved = false; await interaction.ShowEditorAsync(plan.Address!, token); EditorOpened = true;
                    token.ThrowIfCancellationRequested(); LastRouteResult = new(ElectronicFormRouteState.EditorOpened);
                    acceptedAddress = plan.Address;
                    Status = "Редактор электронной формы открыт. Сохранение выполняется в форме."; break;
                case ElectronicFormEditorAction.Conflict: LastRouteResult = new(ElectronicFormRouteState.Conflict); Status = "Документ изменился. Обновите данные перед открытием формы."; break;
                case ElectronicFormEditorAction.Denied:
                    PersistedFormObserved = EditorOpened = false; LastRouteResult = new(ElectronicFormRouteState.Denied);
                    await interaction.ClearAsync(token); Status = "Документ или права недоступны."; break;
                default: throw new InvalidDataException("Unknown electronic editor action.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); Status = "Открытие формы отменено."; }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private async Task RecheckAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; LastRouteResult = new(ElectronicFormRouteState.Pending); Changed();
        try
        {
            var plan = await service.PrepareAsync(context, documentId, mainWindow, showWebPanel, subscription, fallback, origins, token);
            token.ThrowIfCancellationRequested();
            if (plan.Action == ElectronicFormEditorAction.SelectExisting)
            {
                await interaction.SelectExistingAsync(documentId, token); token.ThrowIfCancellationRequested();
                PersistedFormObserved = true; LastRouteResult = new(ElectronicFormRouteState.SelectedPersisted);
            }
            else if (plan.Action == ElectronicFormEditorAction.LaunchEditor && EditorOpened && acceptedAddress is not null &&
                string.Equals(plan.Address?.OriginalString, acceptedAddress.OriginalString, StringComparison.Ordinal))
                LastRouteResult = new(ElectronicFormRouteState.EditorOpened);
            else
            {
                LastRouteResult = new(plan.Action == ElectronicFormEditorAction.Denied ? ElectronicFormRouteState.Denied : ElectronicFormRouteState.Conflict);
                EditorOpened = false; await interaction.ClearAsync(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private async Task ObserveAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        busy = true; Status = "Проверка сохранения электронной формы…"; Changed();
        try
        {
            var metadata = await service.ObserveSavedAsync(context, documentId, token); token.ThrowIfCancellationRequested();
            PersistedFormObserved = metadata?.HasElectronicData == true;
            if (metadata is null) { EditorOpened = false; await interaction.ClearAsync(token); Status = "Документ или права недоступны."; }
            else if (!PersistedFormObserved) Status = "Сохранённая электронная форма пока отсутствует.";
            else { await interaction.RefreshContentAsync(documentId, token); Status = "Сохранённая электронная форма загружена."; }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Status = "Обновление формы отменено."; }
        catch (DocumentContentException error) { Status = error.Message; }
        finally { busy = false; Changed(); }
    }
    private void Failed() { if (!stopping) { busy = false; LastRouteResult = new(ElectronicFormRouteState.Failed); Status = "Не удалось завершить открытие или обновление формы."; Changed(); } }
    /// <summary>Принадлежащее владельцу отображение сообщает позднюю ошибку собственного механизма; открытие остаётся отдельным от серверного сохранения.</summary>
    public void NotifyEditorFailure() { if (!stopping) { EditorOpened = false; LastRouteResult = new(ElectronicFormRouteState.Failed); Status = "Редактор электронной формы недоступен."; Changed(); } }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Отменяет и дожидается команд, затем очищает заимствованный адаптер браузера с конечным сроком завершения.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask()));
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await interaction.ClearAsync(deadline.Token); }
        catch (Exception error) { logger.LogWarning("Electronic editor shutdown failed: {ExceptionType}", error.GetType().Name); }
        PropertyChanged = null;
    }
}
