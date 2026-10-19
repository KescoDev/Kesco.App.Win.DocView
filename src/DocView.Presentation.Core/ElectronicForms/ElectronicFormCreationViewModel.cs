using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Owned UI interaction for a prepared server editor; only View/browser lifetime, never database creation.</summary>
public interface IElectronicFormCreationInteraction
{
    /// <summary>Opens the allowed handoff address; opening cannot be reported as a saved document.</summary>
    Task ShowEditorAsync(Uri address, CancellationToken token);
    /// <summary>Closes only the editor owned by this workflow and awaits its bounded shutdown.</summary>
    Task ClearAsync(CancellationToken token);
}

/// <summary>Explicit B11 creation-chooser state; server persistence belongs to B13, not a browser-loaded event.</summary>
public enum ElectronicFormCreationState
{
    /// <summary>No request is currently active.</summary>
    Idle,
    /// <summary>One bounded form-type page is being read.</summary>
    LoadingTypes,
    /// <summary>The type/direction can be selected.</summary>
    ChoosingType,
    /// <summary>One bounded source-contract page is being read.</summary>
    LoadingContracts,
    /// <summary>A service contract must be chosen explicitly.</summary>
    ChoosingContract,
    /// <summary>Authority/metadata are being rechecked before handing off to the browser.</summary>
    Preparing,
    /// <summary>The browser opened the server editor; no save receipt is implied.</summary>
    EditorOpened,
    /// <summary>The source/creation context is unavailable.</summary>
    Denied,
    /// <summary>Metadata changed and requires another explicit selection.</summary>
    Conflict,
    /// <summary>Owner shutdown cancelled and drained the workflow.</summary>
    Closed
}

/// <summary>Portable MVVM for On_AddDocData and child-form handoffs, retaining source type/direction and explicit contract selection.</summary>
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
    /// <summary>Current phase; a successfully opened page is never represented as a saved form.</summary>
    public ElectronicFormCreationState State { get; private set; } = ElectronicFormCreationState.Idle;
    /// <summary>Actual route/chooser result; an opened editor does not confirm server persistence.</summary>
    public ElectronicFormRouteResult LastRouteResult { get; private set; } = new(ElectronicFormRouteState.Pending);
    /// <summary>Command exclusion while one page or handoff operation is active.</summary>
    public bool IsBusy => State is ElectronicFormCreationState.LoadingTypes or ElectronicFormCreationState.LoadingContracts or ElectronicFormCreationState.Preparing;
    /// <summary>Only the current viewport page; no full type directory is retained.</summary>
    public ElectronicFormTypePage? Types { get; private set; }
    /// <summary>Only the current contract page; a choice is independently rechecked before opening.</summary>
    public ElectronicFormContractPage? Contracts { get; private set; }
    /// <summary>Current requested type-page offset.</summary>
    public int TypeOffset { get; private set; }
    /// <summary>Current requested contract-page offset.</summary>
    public int ContractOffset { get; private set; }
    /// <summary>Previously selected type in this owner session; independent of loaded chooser page.</summary>
    public int? SelectedTypeId { get => typeId; set { if (!stopping && !IsBusy && value is null or > 0) { typeId = value; Changed(); } } }
    /// <summary>Explicit incoming/outgoing direction; required according to current person/type facts.</summary>
    public ElectronicFormDirection Direction { get => direction; set { if (!stopping && !IsBusy && Enum.IsDefined(value)) { direction = value; Changed(); } } }
    /// <summary>Explicit child-contract choice, never an arbitrary first ID from an unordered source query.</summary>
    public int? SelectedContractId { get => contractId; set { if (!stopping && !IsBusy && value is null or > 0) { contractId = value; Changed(); } } }
    /// <summary>Safe status that distinguishes capability, permission, conflict and editor navigation.</summary>
    public string Status { get; private set; } = "Выберите тип электронной формы.";
    /// <summary>Loads a requested type viewport; command parameter is an optional nonnegative page offset.</summary>
    public AsyncUiCommand LoadTypesCommand { get; }
    /// <summary>Loads a requested contract viewport only for a captured existing source document.</summary>
    public AsyncUiCommand LoadContractsCommand { get; }
    /// <summary>Rechecks the selected type/direction and opens a configured editor; does not create a fake document.</summary>
    public AsyncUiCommand OpenNewCommand { get; }
    /// <summary>Requests sole/explicit contract selection and opens the child editor after current authorization.</summary>
    public AsyncUiCommand OpenChildCommand { get; }
    /// <summary>Rechecks captured child route authority without recreating an unchanged owned browser.</summary>
    public AsyncUiCommand RecheckRouteCommand { get; }
    private ElectronicFormCreationPlan? acceptedPlan;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures neutral creation configuration and optional source scope; no I/O until a command executes.</summary>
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
        // Contract discovery and reauthorization belong to the still-visible chooser.
        // InstallAsync switches to Browser only when handing off/clearing that surface.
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
        // Once accepted, the browser is visible; before that, the contract chooser is visible.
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
    /// <summary>Observes an owned browser failure after opening; no saved-child identity is fabricated.</summary>
    public void NotifyEditorFailure() { if (!stopping) { LastRouteResult = new(ElectronicFormRouteState.Failed); State = ElectronicFormCreationState.Idle; Status = "Редактор электронной формы недоступен."; Changed(); } }
    private void Changed() { if (!stopping) { PropertyChanged?.Invoke(this, new(null)); if (commands is not null) foreach (var command in commands) command.NotifyCanExecuteChanged(); } }
    /// <summary>Cancels/joins all accepted commands before clearing the browser; owner awaits this task.</summary>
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
