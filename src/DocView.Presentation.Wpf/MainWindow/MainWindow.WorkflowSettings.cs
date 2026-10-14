using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private WorkflowSettingsWindow? workflowSettingsWindow;
    private FaxSettingsWindow? faxSettingsWindow;
    private DispatcherTimer? savedQueryRefreshTimer;
    private Task savedQueryRefreshTask = Task.CompletedTask;
    private int? savedQueryRefreshId;
    private byte? savedQueryRefreshMinutes;
    private IStartupNewsReader? newsReader;
    private IReadOnlySet<string> newsOrigins=new HashSet<string>();
    private StartupNewsWindow? startupNews;
    private bool newsConsidered,initialTray;
    internal void ConfigureStartupNews(IStartupNewsReader? reader,IReadOnlySet<string> origins,bool startInTray)
    {newsReader=reader;newsOrigins=origins;initialTray=startInTray;}
    private void ShowStartupNews()
    {
        if(closing || newsConsidered || initialTray || language?.WorkflowSettings?.Current?.ShowNews!=true)return;
        newsConsidered=true;startupNews=new(newsReader,newsOrigins,logger){Owner=this};
        startupNews.Closed+=(_,_)=>startupNews=null;startupNews.Show();
    }
    internal MailingListViewModel CreateConfiguredMailingList()
    {
        var model = mailingFactory!(); model.ConfigureInitialSort(language?.WorkflowSettings?.Current?.PersonalMailingListsFirst ?? true); return model;
    }
    private async Task InitializeOperatorPreferencesAsync()
    {
        if (language?.MessageSettings is { } messages)
        { await messages.ReloadAsync(); MessagePreferencesChanged(messages, EventArgs.Empty); }
        if (!closing && language?.FaxSettings is { } fax) await fax.ReloadAsync();
        if (!closing && language?.WorkflowSettings is { } workflow)
        {
            workflow.Changed += WorkflowSettingsChanged;
            workspace.PropertyChanged += SavedQueryStateChanged;
            await workflow.ReloadAsync();
            ConfigureSavedQueryRefresh();
        }
    }
    internal void AttachWorkflowPreferences()
    {
        var menu = FindLinkPreferenceMenu(this, "Menu.Settings");
        if (menu is null || FindLinkPreferenceMenu(this, "Menu.WorkflowSettings") is not null) return;
        Add("Дополнительно…", "Menu.WorkflowSettings", OpenWorkflowSettingsAsync);
        Add("Отображение факсов…", "Menu.FaxSettings", language?.FaxSettings is null ? null : OpenFaxSettingsAsync);
        void Add(string caption, string id, Func<Task>? open)
        {
            var existing = FindLinkPreferenceMenu(this, id);
            var item = existing ?? new MenuItem { Header = caption };
            item.IsEnabled = open is not null;
            if (id == "Menu.WorkflowSettings") item.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(item, id); DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
            if (open is not null) item.Command = shell.Register(id, open);
            if (existing is null) menu.Items.Add(item);
        }
    }
    private async Task OpenWorkflowSettingsAsync()
    {
        if (closing) return;
        var settings = language?.WorkflowSettings;
        if (workflowSettingsWindow is { } existing) { existing.Activate(); return; }
        if (settings is not null) await settings.ReloadAsync(); if (closing) return;
        var window = new WorkflowSettingsWindow(settings, async token =>
        {
            try
            {
                var result = await new NativePrintProcess(Environment.ProcessPath!).ExecuteAsync(new("list"), token);
                if (result.Issue != DeliveryIssue.None || result.Printers is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                return result.Printers;
            }
            catch (Exception error) { logger.LogWarning(error, "Workflow printer catalog failed"); throw; }
        }) { Owner = this }; workflowSettingsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(workflowSettingsWindow, window)) workflowSettingsWindow = null; };
        window.Show();
    }
    private void WorkflowSettingsChanged(object? sender, EventArgs args) => ConfigureSavedQueryRefresh();
    private void SavedQueryStateChanged(object? sender, PropertyChangedEventArgs args) => ConfigureSavedQueryRefresh();
    private void ConfigureSavedQueryRefresh()
    {
        int? id = workspace.IsSearch && workspace.Search?.ReadContext is SavedQueryDocumentContext saved ? saved.Snapshot.Id : null;
        byte? minutes = language?.WorkflowSettings?.Current?.FolderRefreshMinutes;
        if (closing || id is null || minutes is null or 0)
        { savedQueryRefreshTimer?.Stop(); savedQueryRefreshId = null; savedQueryRefreshMinutes = null; return; }
        if (id == savedQueryRefreshId && minutes == savedQueryRefreshMinutes) return;
        savedQueryRefreshId = id; savedQueryRefreshMinutes = minutes;
        if (savedQueryRefreshTimer is null)
        { savedQueryRefreshTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher); savedQueryRefreshTimer.Tick += SavedQueryRefreshTick; }
        savedQueryRefreshTimer.Stop(); savedQueryRefreshTimer.Interval = TimeSpan.FromMinutes(minutes.Value); savedQueryRefreshTimer.Start();
    }
    private void SavedQueryRefreshTick(object? sender, EventArgs args)
    {
        if (closing || initializingWorkspace || !savedQueryRefreshTask.IsCompleted || !IsActive || workWindow is not null || catalogDialog is not null ||
            workspace.IsBusy || workspace.IsCardBusy || !workspace.IsSearch || workspace.Search?.ReadContext is not SavedQueryDocumentContext saved ||
            saved.Snapshot.Id != savedQueryRefreshId) return;
        savedQueryRefreshTask = RunAsync(async () =>
        {
            await workspace.Search.RefreshAsync(startupLifetime.Token);
            if (!closing) workspace.ReconcileSelection();
        });
    }
    private void StopSavedQueryRefresh()
    {
        workspace.PropertyChanged -= SavedQueryStateChanged;
        if (language?.WorkflowSettings is { } workflow) workflow.Changed -= WorkflowSettingsChanged;
        if (savedQueryRefreshTimer is not null) { savedQueryRefreshTimer.Stop(); savedQueryRefreshTimer.Tick -= SavedQueryRefreshTick; savedQueryRefreshTimer = null; }
    }
    private async Task CloseOperatorPreferencesAsync()
    {
        if(startupNews is {} news)await news.CloseOwnedAsync();
        if (messageSettingsWindow is { } messages) await messages.CloseOwnedAsync();
        if (faxSettingsWindow is { } fax) await fax.CloseOwnedAsync();
        if (workflowSettingsWindow is { } workflow) await workflow.CloseOwnedAsync();
    }
    private async Task OpenFaxSettingsAsync()
    {
        if (closing || language?.FaxSettings is not { } settings) return;
        if (faxSettingsWindow is { } existing) { existing.Activate(); return; }
        await settings.ReloadAsync(); if (closing) return;
        var window = new FaxSettingsWindow(settings) { Owner = this }; faxSettingsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(faxSettingsWindow, window)) faxSettingsWindow = null; };
        window.Show();
    }
}
