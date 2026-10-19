using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственные выбор типа и договора электронной формы и изолированный редактор Chromium; загруженная страница не означает сохранённый документ.</summary>
/// <remarks>Portable ViewModels own authorization, selection, URI preparation and database observation. This View
/// owns C# layout, browser HWND/process and actual closure. Lists use bounded explicit pages and virtualized rows;
/// no browser is started until an allowed server handoff. Deferred server URLs produce the portable capability error.
/// Close cancels/joins commands and browser shutdown; it cannot promise rollback of a server-side form save.</remarks>
internal sealed class ElectronicFormWorkflowWindow : Window, IOwnedLookupWindow,
    IElectronicFormEditorInteraction, IElectronicFormCreationInteraction
{
    private readonly ElectronicFormEditorViewModel? editor;
    private readonly ElectronicFormCreationViewModel? creation;
    private readonly IElectronicFormDisplay browser;
    private readonly Func<int, CancellationToken, Task> selectExisting;
    private readonly Func<int, CancellationToken, Task> refresh;
    private readonly bool child;
    private readonly DataGrid choices;
    private readonly IncrementalRows59<ElectronicFormContract> contractRows59 = new();
    private IncrementalGrid59? contractPaging59;
    private readonly StackPanel selection;
    private readonly Button previous, next;
    private readonly TextBlock status;
    private readonly ILogger logger;
    private readonly DatabaseWaitCursor.PanelRegistration browserWait, listWait;
    private readonly List<IDisposable> waitBindings = [];
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<ElectronicFormRouteResult> initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource<ElectronicFormDisplayState>? browserLoaded;
    private ElectronicFormRouteResult? lateFailure;
    private Task? closeAttempt;
    private Task initial = Task.CompletedTask;
    private bool closing, allowClose, rendering;
    internal int? SelectedTypeId => creation?.SelectedTypeId;
    internal ElectronicFormDirection Direction => creation?.Direction ?? ElectronicFormDirection.None;
    /// <summary>Поздняя ошибка реального маршрута наблюдаема владельцем зафиксированного сохранения и не отменяет сохранение.</summary>
    internal event Action<ElectronicFormRouteResult>? RouteFailed;
    /// <summary>Ожидает фактическую инициализацию и принятие маршрута, включая выбор сохранённой формы, закрывающий данное окно.</summary>
    internal async Task<ElectronicFormRouteResult> WaitForInitialRouteAsync(CancellationToken token)
    {
        var result = await initialized.Task.WaitAsync(token);
        return lateFailure ?? result;
    }
    /// <summary>Повторные необязательные запросы перепроверяют доступ к зафиксированному маршруту и сохраняют несохранённые поля неизменного браузера.</summary>
    internal async Task<ElectronicFormRouteResult> RecheckRouteAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (closing) return lateFailure ?? new(ElectronicFormRouteState.Cancelled);
        var command = editor?.RecheckRouteCommand ?? creation?.RecheckRouteCommand;
        if (command is null || !command.CanExecute(null)) return new(ElectronicFormRouteState.Pending);
        using var route = browserWait.Route();
        var task = command.ExecuteAsync();
        await task.WaitAsync(token); token.ThrowIfCancellationRequested();
        return lateFailure ?? editor?.LastRouteResult ?? creation?.LastRouteResult ?? new(ElectronicFormRouteState.Failed);
    }
    internal ElectronicFormWorkflowWindow(IReadOnlySet<string> origins, ILogger logger, bool child,
        Func<IElectronicFormEditorInteraction, ElectronicFormEditorViewModel>? editorFactory,
        Func<IElectronicFormCreationInteraction, ElectronicFormCreationViewModel>? creationFactory,
        Func<int, CancellationToken, Task> selectExisting, Func<int, CancellationToken, Task> refresh,
        Func<ContentControl, IElectronicFormDisplay>? displayFactory = null)
    {
        this.logger = logger; this.child = child; this.selectExisting = selectExisting; this.refresh = refresh;
        LegacyParityVisuals.Dialog(this);
        Title = editorFactory is not null ? "Электронная форма документа" : child ? "Дочерняя электронная форма" : "Новый документ по электронной форме";
        Width = 650; Height = 420; MinWidth = 550; MinHeight = 300; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "EForm.Workflow.Window");
        var root = new DockPanel { Margin = new Thickness(10) }; Content = root;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) }; AutomationProperties.SetAutomationId(status, "EForm.Status"); DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        selection = new StackPanel(); DockPanel.SetDock(selection, Dock.Top); root.Children.Add(selection);
        selection.Children.Add(new TextBlock { Text = child ? "Договор обслуживания:" : "Тип документа:", Margin = new Thickness(0, 0, 0, 6) });
        choices = new DataGrid { Height = 210, IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, EnableColumnVirtualization = true };
        choices.Columns.Add(new DataGridTextColumn { Header = child ? "Договор" : "Тип электронной формы", Binding = new Binding("Caption"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        TypeSelectionWindow.Virtualize(choices); AutomationProperties.SetAutomationId(choices, child ? "EForm.Contracts" : "EForm.Types"); selection.Children.Add(choices);
        var pages = new StackPanel { Orientation = Orientation.Horizontal }; selection.Children.Add(pages);
        previous = LegacyParityVisuals.ActionButton(new Button { Content = "Назад", Width = 80, Height = 25, Margin = new Thickness(0, 4, 5, 4) }); next = LegacyParityVisuals.ActionButton(new Button { Content = "Далее", Width = 80, Height = 25, Margin = new Thickness(0, 4, 5, 4) });
        AutomationProperties.SetAutomationId(previous, "EForm.Previous"); AutomationProperties.SetAutomationId(next, "EForm.Next"); pages.Children.Add(previous); pages.Children.Add(next);
        if (child) pages.Visibility = Visibility.Collapsed;
        var web = new ContentControl(); AutomationProperties.SetAutomationId(web, "EForm.Browser"); DialogCaptions.Name(web, "Просмотр электронной формы"); root.Children.Add(web);
        browserWait = DatabaseWaitCursor.RegisterPanel(web, "Browser");
        listWait = DatabaseWaitCursor.RegisterPanel(choices, "List");
        try
        {
        browser = displayFactory?.Invoke(web) ?? new ElectronicFormDisplay(web, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"), origins, logger);
        browser.StateChanged += DisplayChanged;
        editor = editorFactory?.Invoke(this); creation = creationFactory?.Invoke(this); DataContext = (object?)editor ?? creation;
        if (child && creation is not null)
        {
            choices.ItemsSource = contractRows59.Items;
            contractPaging59 = new(choices, () => !closing && !creation.IsBusy && creation.Contracts?.HasMore == true,
                () => creation.Contracts?.Items.Count ?? 0, () => PageAsync(100),
                error => logger.LogWarning(error, "Electronic form contract incremental read failed"));
            var retry = new MenuItem { Header = "Повторить дозагрузку" }; retry.Click += (_, _) => contractPaging59.Retry();
            choices.ContextMenu = new ContextMenu(); choices.ContextMenu.Items.Add(retry);
            Closed += (_, _) => contractPaging59.Dispose();
        }
        if (editor is not null) { waitBindings.Add(browserWait.Bind(editor, "Browser")); waitBindings.Add(listWait.Bind(editor, "List")); }
        if (creation is not null) { waitBindings.Add(browserWait.Bind(creation, "Browser")); waitBindings.Add(listWait.Bind(creation, "List")); }
        if (creation is not null && !child)
        {
            var directions = new StackPanel { Orientation = Orientation.Horizontal }; selection.Children.Add(directions);
            foreach (var (caption, direction) in new[] { ("Без направления", ElectronicFormDirection.None), ("Входящий", ElectronicFormDirection.Incoming), ("Исходящий", ElectronicFormDirection.Outgoing) })
            {
                var radio = new RadioButton { Content = caption, Margin = new Thickness(0, 5, 12, 5), GroupName = "FormDirection", IsChecked = creation.Direction == direction };
                DesktopLanguagePresentation.Mark(radio, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(radio, $"EForm.Direction.{direction}"); radio.Checked += (_, _) => { if (!closing && !rendering) creation.Direction = direction; }; directions.Children.Add(radio);
            }
        }
        choices.SelectionChanged += (_, _) =>
        {
            if (closing || rendering || creation is null) return;
            if (choices.SelectedItem is ElectronicFormType type) creation.SelectedTypeId = type.TypeId;
            if (choices.SelectedItem is ElectronicFormContract contract) creation.SelectedContractId = contract.DocumentId;
        };
        previous.Click += async (_, _) => await PageAsync(-100); next.Click += async (_, _) => await PageAsync(100);
        void Action(string caption, string id, AsyncUiCommand command)
        { var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 95, Height = 27, Margin = new Thickness(4), Command = new PanelScopedCommand(command, id == "EForm.Reload" ? listWait : browserWait) }); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(button, id); actions.Children.Add(button); }
        if (editor is not null)
        { selection.Visibility = Visibility.Collapsed; Action("Открыть", "EForm.Open", editor.OpenCommand); Action("Обновить сохранённую форму", "EForm.Observe", editor.ObserveSavedCommand); editor.PropertyChanged += Changed; }
        else if (creation is not null)
        { Action("Открыть форму", "EForm.Open", child ? creation.OpenChildCommand : creation.OpenNewCommand); Action("Обновить список", "EForm.Reload", child ? creation.LoadContractsCommand : creation.LoadTypesCommand); creation.PropertyChanged += Changed; }
        var close = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", Width = 95, Height = 27, Margin = new Thickness(4), IsCancel = true }); DesktopLanguagePresentation.Mark(close, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(close, "EForm.Close"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        Loaded += async (_, _) => { if (!closing) { initial = InitializeRouteAsync(); await initial; } };
        Closed += (_, _) => { initialized.TrySetResult(lateFailure ?? new(ElectronicFormRouteState.Cancelled)); completion.TrySetResult(); }; Update();
        }
        catch
        {
            foreach (var binding in waitBindings) binding.Dispose(); waitBindings.Clear();
            browserWait.Dispose(); listWait.Dispose(); throw;
        }
    }
    private Task InitializeAsync() => editor is not null ? editor.OpenCommand.ExecuteAsync() : child ? creation!.OpenChildCommand.ExecuteAsync() : creation!.LoadTypesCommand.ExecuteAsync();
    private async Task InitializeRouteAsync()
    {
        ElectronicFormRouteResult result;
        try
        {
            using var route = editor is not null || child ? browserWait.Route() : listWait.Route();
            await InitializeAsync(); result = lateFailure ?? editor?.LastRouteResult ?? creation?.LastRouteResult ?? new(ElectronicFormRouteState.Failed);
            if (result.State == ElectronicFormRouteState.Pending) result = new(ElectronicFormRouteState.Failed);
        }
        catch (OperationCanceledException) { result = new(ElectronicFormRouteState.Cancelled); }
        catch (Exception error)
        {
            result = new(ElectronicFormRouteState.Failed);
            logger.LogWarning("Electronic form initialization failed: {ExceptionType}", error.GetType().Name);
        }
        initialized.TrySetResult(result);
        logger.LogInformation("Electronic form initialization ended: {RouteOutcome}; persisted={Persisted}", result.State, result.PersistedFormConfirmed);
    }
    private void DisplayChanged(ElectronicFormDisplayState state)
    {
        if (closing) return;
        if (state == ElectronicFormDisplayState.Loaded) { browserLoaded?.TrySetResult(state); return; }
        if (state is not (ElectronicFormDisplayState.Blocked or ElectronicFormDisplayState.Failed)) return;
        lateFailure = new(ElectronicFormRouteState.Failed);
        browserLoaded?.TrySetResult(state);
        editor?.NotifyEditorFailure(); creation?.NotifyEditorFailure(); RouteFailed?.Invoke(lateFailure);
        if (initialized.Task.IsCompleted) Close();
    }
    private Task PageAsync(int delta)
    {
        using var route = listWait.Route();
        if (closing || creation is null) return Task.CompletedTask;
        return (child ? creation.LoadContractsCommand : creation.LoadTypesCommand).ExecuteAsync(Math.Max(0, checked((child ? creation.ContractOffset : creation.TypeOffset) + delta)));
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (!closing) { Update(); if (editor is { PersistedFormObserved: true, EditorOpened: false }) Close(); } }
    private void Update()
    {
        rendering = true;
        try
        {
            status.Text = editor?.Status ?? creation?.Status ?? "";
            if (creation is not null)
            {
                if (!creation.IsBusy && creation.State != ElectronicFormCreationState.EditorOpened) selection.Visibility = Visibility.Visible;
                if (child) { contractRows59.Set(creation.Contracts?.Items ?? []); contractPaging59?.Update(creation); }
                else choices.ItemsSource = creation.Types?.Items;
                choices.SelectedValuePath = child ? nameof(ElectronicFormContract.DocumentId) : nameof(ElectronicFormType.TypeId);
                choices.SelectedValue = child ? creation.SelectedContractId : creation.SelectedTypeId;
                selection.IsEnabled = !creation.IsBusy;
                previous.IsEnabled = !creation.IsBusy && (child ? creation.ContractOffset : creation.TypeOffset) > 0;
                next.IsEnabled = !creation.IsBusy && (child ? creation.Contracts?.HasMore : creation.Types?.HasMore) == true;
            }
        }
        finally { rendering = false; }
    }
    /// <inheritdoc />
    public async Task ShowEditorAsync(Uri address, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lateFailure = null; browserLoaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        selection.Visibility = Visibility.Collapsed; Width = Math.Max(Width, 1000); Height = Math.Max(Height, 700);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(70));
        try
        {
            await browser.ShowAsync(address, deadline.Token);
            if (await browserLoaded.Task.WaitAsync(deadline.Token) != ElectronicFormDisplayState.Loaded)
                throw new DocumentContentException("Редактор электронной формы недоступен.");
        }
        catch { await browser.ClearAsync(CancellationToken.None); throw; }
    }
    /// <inheritdoc />
    public Task SelectExistingAsync(int documentId, CancellationToken token) => selectExisting(documentId, token);
    /// <inheritdoc />
    public Task RefreshContentAsync(int documentId, CancellationToken token) => refresh(documentId, token);
    /// <inheritdoc />
    public Task ClearAsync(CancellationToken token) => browser.ClearAsync(token);
    /// <summary>Завершается после фактического закрытия и окончания команд и браузера.</summary>
    internal Task ShowOwnedAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        if (!closing && !allowClose) Close();
        if (closeAttempt is { } drain) await drain;
        await completion.Task.WaitAsync(TimeSpan.FromMinutes(3));
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        initialized.TrySetResult(lateFailure ?? (editor?.LastRouteResult is { State: ElectronicFormRouteState.SelectedPersisted } persisted
            ? persisted : new(ElectronicFormRouteState.Cancelled)));
        closeAttempt = DrainAndCloseAsync();
        try { await closeAttempt; }
        catch (Exception error)
        {
            logger.LogWarning("Electronic workflow window drain failed; owned window retained: {ExceptionType}", error.GetType().Name);
            closing = false; IsEnabled = true;
        }
    }
    private async Task DrainAndCloseAsync()
    {
        if (editor is not null) await editor.DisposeAsync(); if (creation is not null) await creation.DisposeAsync();
        await initial; await browser.ClearAsync(CancellationToken.None);
        if (editor is not null) editor.PropertyChanged -= Changed; if (creation is not null) creation.PropertyChanged -= Changed;
        browser.StateChanged -= DisplayChanged;
        foreach (var binding in waitBindings) binding.Dispose(); waitBindings.Clear();
        browserWait.Dispose(); listWait.Dispose();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
