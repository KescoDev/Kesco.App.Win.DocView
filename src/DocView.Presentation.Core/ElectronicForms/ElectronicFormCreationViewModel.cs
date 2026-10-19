using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Собственное взаимодействие интерфейса с подготовленным серверным редактором; управляет только временем жизни представления и браузера, не созданием в БД.</summary>
public interface IElectronicFormCreationInteraction
{
    /// <summary>Открывает разрешённый адрес передачи; открытие нельзя выдавать за сохранённый документ.</summary>
    Task ShowEditorAsync(Uri address, CancellationToken token);
    /// <summary>Закрывает только редактор этого процесса и ожидает его завершения в установленных пределах.</summary>
    Task ClearAsync(CancellationToken token);
}

/// <summary>Явное состояние выбора создания; серверное сохранение отделено от события загрузки браузера.</summary>
public enum ElectronicFormCreationState
{
    /// <summary>Активного запроса нет.</summary>
    Idle,
    /// <summary>Читается одна ограниченная порция типов форм.</summary>
    LoadingTypes,
    /// <summary>Доступен выбор типа и направления.</summary>
    ChoosingType,
    /// <summary>Читается одна ограниченная порция исходных договоров.</summary>
    LoadingContracts,
    /// <summary>Требуется явно выбрать договор обслуживания.</summary>
    ChoosingContract,
    /// <summary>Перед передачей браузеру повторно проверяются полномочия и метаданные.</summary>
    Preparing,
    /// <summary>Браузер открыл серверный редактор; подтверждение сохранения не подразумевается.</summary>
    EditorOpened,
    /// <summary>Исходный контекст или контекст создания недоступен.</summary>
    Denied,
    /// <summary>Метаданные изменились; требуется повторный явный выбор.</summary>
    Conflict,
    /// <summary>Завершение владельца отменило процесс и дождалось его окончания.</summary>
    Closed
}

/// <summary>Независимая модель MVVM для On_AddDocData и передачи дочерних форм с сохранением исходного типа, направления и явного выбора договора.</summary>
/// <remarks>Created by the owning workspace/editor. A single observed command owns each operation; lists load only
/// requested pages of 100, previous selection is session state, not an implicit settings write. No desktop save,
/// URL-derived ID, automatic work placement or guessed undo entry. Close cancels/joins commands then clears the
/// owned browser. All state transitions occur on presentation context; Application requires no UI context.</remarks>
public sealed class ElectronicFormCreationViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ElectronicFormCreationService service;
    private readonly IElectronicFormCreationInteraction interaction;
    private readonly int? currentPersonId;
    private readonly bool mainWindow;
    private readonly DocumentLinkScope? childScope;
    private readonly IReadOnlySet<string> origins;
    private readonly ILogger logger;
    private readonly AsyncUiCommand[] commands;
    private bool stopping;
    private Task? disposal;
    private int? typeId, contractId;
    private ElectronicFormDirection direction;
    /// <summary>Текущее состояние; успешно открытая страница никогда не представляется сохранённой формой.</summary>
    public ElectronicFormCreationState State { get; private set; } = ElectronicFormCreationState.Idle;
    /// <summary>Фактический маршрут или результат выбора; открытый редактор не подтверждает серверное сохранение.</summary>
    public ElectronicFormRouteResult LastRouteResult { get; private set; } = new(ElectronicFormRouteState.Pending);
    /// <summary>Взаимное исключение команд на время чтения порции или передачи управления.</summary>
    public bool IsBusy => State is ElectronicFormCreationState.LoadingTypes or ElectronicFormCreationState.LoadingContracts or ElectronicFormCreationState.Preparing;
    /// <summary>Только текущая видимая порция; полный справочник типов не хранится.</summary>
    public ElectronicFormTypePage? Types { get; private set; }
    /// <summary>Только текущая порция договоров; выбор независимо проверяется перед открытием.</summary>
    public ElectronicFormContractPage? Contracts { get; private set; }
    /// <summary>Текущее запрошенное смещение порции типов.</summary>
    public int TypeOffset { get; private set; }
    /// <summary>Текущее запрошенное смещение порции договоров.</summary>
    public int ContractOffset { get; private set; }
    /// <summary>Ранее выбранный тип в сеансе владельца, независимый от загруженной порции выбора.</summary>
    public int? SelectedTypeId { get => typeId; set { if (!stopping && !IsBusy && value is null or > 0) { typeId = value; Changed(); } } }
    /// <summary>Явное входящее или исходящее направление; необходимость определяется текущими данными лица и типа.</summary>
    public ElectronicFormDirection Direction { get => direction; set { if (!stopping && !IsBusy && Enum.IsDefined(value)) { direction = value; Changed(); } } }
    /// <summary>Явный выбор дочернего договора без произвольного первого идентификатора неупорядоченного запроса источника.</summary>
    public int? SelectedContractId { get => contractId; set { if (!stopping && !IsBusy && value is null or > 0) { contractId = value; Changed(); } } }
    /// <summary>Безопасное состояние, различающее доступность, права, конфликт и переход редактора.</summary>
    public string Status { get; private set; } = "Выберите тип электронной формы.";
    /// <summary>Загружает запрошенную порцию типов; параметр команды — необязательное неотрицательное смещение.</summary>
    public AsyncUiCommand LoadTypesCommand { get; }
    /// <summary>Загружает порцию договоров только для зафиксированного существующего исходного документа.</summary>
    public AsyncUiCommand LoadContractsCommand { get; }
    /// <summary>Повторно проверяет выбранный тип и направление и открывает настроенный редактор без фиктивного документа.</summary>
    public AsyncUiCommand OpenNewCommand { get; }
    /// <summary>Запрашивает единственный или явный выбор договора и открывает дочерний редактор после текущей проверки прав.</summary>
    public AsyncUiCommand OpenChildCommand { get; }
    /// <summary>Повторно проверяет полномочия зафиксированного дочернего маршрута без пересоздания неизменившегося собственного браузера.</summary>
    public AsyncUiCommand RecheckRouteCommand { get; }
    private ElectronicFormCreationPlan? acceptedPlan;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует независимую конфигурацию создания и необязательную область источника; ввод-вывод начинается только по команде.</summary>
    public ElectronicFormCreationViewModel(ElectronicFormCreationService service, IElectronicFormCreationInteraction interaction,
        int? currentPersonId, bool mainWindow, DocumentLinkScope? childScope, IReadOnlySet<string> origins,
        ILogger<ElectronicFormCreationViewModel> logger, int? previousTypeId = null, ElectronicFormDirection previousDirection = ElectronicFormDirection.None)
    {
        if (currentPersonId is <= 0 || previousTypeId is <= 0 || !Enum.IsDefined(previousDirection)) throw new ArgumentException("Invalid creation context.");
        this.service = service; this.interaction = interaction; this.currentPersonId = currentPersonId; this.mainWindow = mainWindow;
        this.childScope = childScope; this.origins = new HashSet<string>(origins, StringComparer.Ordinal); this.logger = logger;
        typeId = previousTypeId; direction = previousDirection;
        LoadTypesCommand = new((value, token) => TypesAsync(Offset(value), token), logger, _ => !stopping && !IsBusy, Failed);
        LoadContractsCommand = new((value, token) => ContractsAsync(Offset(value), token), logger, _ => !stopping && !IsBusy && childScope is not null, Failed);
        OpenNewCommand = new((_, token) => NewAsync(token), logger, _ => !stopping && !IsBusy && typeId is > 0, Failed);
        OpenChildCommand = new((_, token) => ChildAsync(token), logger, _ => !stopping && !IsBusy && childScope is not null, Failed);
        RecheckRouteCommand = new((_, token) => RecheckAsync(token), logger, _ => !stopping && !IsBusy && childScope is not null, Failed);
        commands = [LoadTypesCommand, LoadContractsCommand, OpenNewCommand, OpenChildCommand, RecheckRouteCommand];
    }
    private async Task TypesAsync(int offset, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "List");
        State = ElectronicFormCreationState.LoadingTypes; Types = null; TypeOffset = offset; Status = "Загрузка типов форм…"; Changed();
        try
        {
            Types = await service.ReadTypesAsync(currentPersonId, new(offset, 100), token);
            token.ThrowIfCancellationRequested(); State = Types is null ? ElectronicFormCreationState.Denied : ElectronicFormCreationState.ChoosingType;
            LastRouteResult = new(Types is null ? ElectronicFormRouteState.Denied : Types.Items.Count == 0 ? ElectronicFormRouteState.Unavailable : ElectronicFormRouteState.ChoiceRequired);
            Status = Types is null ? "Создание формы недоступно." : "Выберите тип и направление документа.";
        }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); State = ElectronicFormCreationState.Idle; Status = error.Message; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); Types = null; State = ElectronicFormCreationState.Idle; Status = "Загрузка отменена."; }
        finally { Changed(); }
    }
    private async Task ContractsAsync(int offset, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "List");
        bool append = Contracts?.HasMore == true && offset == ContractOffset + 100;
        var previous = Contracts;
        var scope = childScope!; State = ElectronicFormCreationState.LoadingContracts;
        if (!append) { Contracts = null; contractId = null; }
        Status = "Загрузка договоров обслуживания…"; Changed();
        try
        {
            var page = await service.ReadContractsAsync(scope.Origin, scope.DocumentId, new(offset, 100), token);
            token.ThrowIfCancellationRequested();
            Contracts = append && page is not null ? page with { Items = previous!.Items.Concat(page.Items).DistinctBy(row=>row.DocumentId).ToArray() } : page;
            ContractOffset = offset;
            State = Contracts is null ? ElectronicFormCreationState.Denied : ElectronicFormCreationState.ChoosingContract;
            LastRouteResult = new(Contracts is null ? ElectronicFormRouteState.Denied : Contracts.Items.Count == 0 ? ElectronicFormRouteState.Unavailable : ElectronicFormRouteState.ChoiceRequired);
            Status = Contracts is null ? "Исходный документ или права недоступны." : "Выберите договор обслуживания.";
        }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); State = ElectronicFormCreationState.Idle; Status = error.Message; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); if (!append) Contracts = null; State = ElectronicFormCreationState.Idle; Status = "Загрузка отменена."; }
        finally { Changed(); }
    }
    private async Task NewAsync(CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        int chosen = typeId!.Value; var chosenDirection = direction;
        State = ElectronicFormCreationState.Preparing; LastRouteResult = new(ElectronicFormRouteState.Pending); Status = "Подготовка редактора формы…"; Changed();
        try { await InstallAsync(await service.PrepareNewAsync(chosen, currentPersonId, chosenDirection, mainWindow, origins, token), token); }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); State = ElectronicFormCreationState.ChoosingType; Status = error.Message; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); State = ElectronicFormCreationState.ChoosingType; Status = "Открытие отменено."; }
        finally { Changed(); }
    }
    private async Task ChildAsync(CancellationToken token)
    {
        // Поиск договоров и повторная проверка доступа принадлежат всё ещё видимому диалогу выбора.
        // InstallAsync переключается в Browser только при передаче или очистке этой области.
        using var panelRoute = DatabaseActivity.RoutePanel(this, "List");
        var scope = childScope!; int? chosen = contractId; State = ElectronicFormCreationState.Preparing; LastRouteResult = new(ElectronicFormRouteState.Pending); Status = "Подготовка дочерней формы…"; Changed();
        try { await InstallAsync(await service.PrepareChildAsync(scope.Origin, scope.DocumentId, chosen, origins, token), token); }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); State = ElectronicFormCreationState.ChoosingContract; Status = error.Message; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); State = ElectronicFormCreationState.Idle; Status = "Открытие отменено."; }
        finally { Changed(); }
    }
    private async Task InstallAsync(ElectronicFormCreationPlan plan, CancellationToken token)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        token.ThrowIfCancellationRequested();
        switch (plan.Action)
        {
            case ElectronicFormCreationAction.LaunchEditor:
                await interaction.ShowEditorAsync(plan.Address!, token); token.ThrowIfCancellationRequested();
                LastRouteResult = new(ElectronicFormRouteState.EditorOpened); State = ElectronicFormCreationState.EditorOpened;
                acceptedPlan = plan;
                Status = "Редактор открыт. Создание и сохранение выполняются в веб-форме."; break;
            case ElectronicFormCreationAction.ChooseContract:
                LastRouteResult = new(ElectronicFormRouteState.ChoiceRequired); Contracts = plan.Contracts; ContractOffset = 0; contractId = null; State = ElectronicFormCreationState.ChoosingContract;
                Status = "Найдено несколько договоров: выберите договор обслуживания."; break;
            case ElectronicFormCreationAction.NoContract:
                LastRouteResult = new(ElectronicFormRouteState.Unavailable); Contracts = null; contractId = null; State = ElectronicFormCreationState.Idle; Status = "Доступный договор обслуживания не найден."; break;
            case ElectronicFormCreationAction.Denied:
                LastRouteResult = new(ElectronicFormRouteState.Denied); Types = null; Contracts = null; typeId = contractId = null; State = ElectronicFormCreationState.Denied;
                await interaction.ClearAsync(token); Status = "Исходные данные или права недоступны."; break;
            case ElectronicFormCreationAction.Conflict:
                LastRouteResult = new(ElectronicFormRouteState.Conflict); State = ElectronicFormCreationState.Conflict; Status = "Исходные данные изменились. Обновите список и повторите выбор."; break;
            default: throw new InvalidDataException("Unknown form creation handoff.");
        }
    }
    private async Task RecheckAsync(CancellationToken token)
    {
        var scope = childScope!; var previous = acceptedPlan;
        // После принятия виден браузер; до него виден диалог выбора договора.
        using var panelRoute = DatabaseActivity.RoutePanel(this, previous is null ? "List" : "Browser");
        State = ElectronicFormCreationState.Preparing; LastRouteResult = new(ElectronicFormRouteState.Pending); Changed();
        try
        {
            var current = await service.PrepareChildAsync(scope.Origin, scope.DocumentId, previous?.ContractId ?? contractId, origins, token);
            token.ThrowIfCancellationRequested();
            if (previous is not null && current.Action == ElectronicFormCreationAction.LaunchEditor)
            {
                if (previous.ContractId == current.ContractId && string.Equals(previous.Address?.OriginalString, current.Address?.OriginalString, StringComparison.Ordinal))
                { State = ElectronicFormCreationState.EditorOpened; LastRouteResult = new(ElectronicFormRouteState.EditorOpened); }
                else { State = ElectronicFormCreationState.Conflict; LastRouteResult = new(ElectronicFormRouteState.Conflict); await interaction.ClearAsync(token); }
            }
            else await InstallAsync(current, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { LastRouteResult = new(ElectronicFormRouteState.Cancelled); State = ElectronicFormCreationState.Idle; }
        catch (DocumentContentException error) { LastRouteResult = new(ElectronicFormRouteState.Unavailable); State = ElectronicFormCreationState.Idle; Status = error.Message; }
        finally { Changed(); }
    }
    private static int Offset(object? value) => value switch { null => 0, int offset when offset >= 0 => offset, _ => throw new ArgumentException("Invalid page offset.") };
    private void Failed() { if (!stopping) { LastRouteResult = new(ElectronicFormRouteState.Failed); State = ElectronicFormCreationState.Idle; Status = "Не удалось подготовить форму."; Changed(); } }
    /// <summary>Наблюдает ошибку собственного браузера после открытия; идентификатор сохранённого дочернего документа не выдумывается.</summary>
    public void NotifyEditorFailure() { if (!stopping) { LastRouteResult = new(ElectronicFormRouteState.Failed); State = ElectronicFormCreationState.Idle; Status = "Редактор электронной формы недоступен."; Changed(); } }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Отменяет и ожидает все принятые команды до очистки браузера; владелец ожидает эту задачу.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; State = ElectronicFormCreationState.Closed; await Task.WhenAll(commands.Select(x => x.DisposeAsync().AsTask()));
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Browser");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await interaction.ClearAsync(deadline.Token); }
        catch (Exception error) { logger.LogWarning("Form creation editor shutdown failed: {ExceptionType}", error.GetType().Name); }
        PropertyChanged = null;
    }
}
