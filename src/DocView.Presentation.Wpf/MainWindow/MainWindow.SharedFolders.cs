using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly SharedFolderService? sharedFolderService;
    private readonly Button sharedAccessCommand, sharedPropertiesCommand, sharedAddCommand, sharedRemoveCommand;
    private bool SharedCommandIdle => shell.CanUseSharedCommands;
    private bool CanOpenOwnerSharedAccess => shell.CanOpenOwnerSharedAccess;
    private bool CanOpenSharedProperties => shell.CanOpenSharedProperties;
    private bool CanChangeSharedMembership => shell.CanChangeSharedMembership;

    /// <summary>Фиксирует папку фактического владельца и владеет непосредственными дочерними разрешениями и поиском до завершения очереди.</summary>
    private async Task OpenSharedAccessAsync()
    {
        if (!CanOpenOwnerSharedAccess || model.SelectedFolder is not { } folder) return;
        var controller = new SharedFolderCommandsViewModel(sharedFolderService!, ownerFolder: folder.Key);
        var view = new SharedFolderAccessWindow(controller, folder.Name, value => lookupFactory(LookupKind.Employee, value, LookupValueFormat.Ids, true)) { Owner = this };
        workWindow = view; UpdateState();
        var lifetime = new OwnedWindowLifetime(view.ShowAsync, view.CloseOwnedAsync,
            () => controller.NeedsRefresh, refresh =>
            {
                ownedWorkRefreshRequired |= refresh;
                if (ReferenceEquals(workWindow, view)) workWindow = null;
            }, RefreshOwnedWorkAsync, UpdateState);
        await lifetime.Completion;
    }
    /// <summary>Фиксирует команду входящей общей папки; не передаёт её службам Work и завершения работы владельца.</summary>
    private async Task OpenSharedMembershipAsync(bool? present)
    {
        if (!CanOpenSharedProperties || present is not null && !CanChangeSharedMembership || workspace.Shared?.Selected is not { } folder) return;
        var selected = present == false ? workspace.CaptureSharedSelection() : [];
        if (present == false && selected.Length is < 1 or > 100) return;
        var controller = new SharedFolderCommandsViewModel(sharedFolderService!, sharedFolder: folder.Key, history: history);
        var view = new SharedFolderMembershipWindow(controller, folder.Name, logger, present, selected) { Owner = this }; workWindow = view; UpdateState();
        var lifetime = new OwnedWindowLifetime(view.ShowAsync, view.CloseOwnedAsync,
            () => controller.NeedsRefresh, refresh =>
            {
                ownedWorkRefreshRequired |= refresh;
                if (ReferenceEquals(workWindow, view)) workWindow = null;
            }, RefreshOwnedWorkAsync, UpdateState);
        await lifetime.Completion;
    }
    /// <summary>Контекст общего корня содержит свойства и ограниченные размещения, а не создание, переименование, удаление и правила чужих папок.</summary>
    private void PrepareSharedFolderMenu(ContextMenu menu, SharedFolderNode node)
    {
        menu.Items.Clear(); if (node.IsPlaceholder) return;
        void Add(string text, string id, Func<Task> action, bool enabled) { var item = new MenuItem { Header = text, IsEnabled = enabled }; AutomationProperties.SetAutomationId(item, id); item.Click += async (_, _) => await RunAsync(action); menu.Items.Add(item); }
        if (node.Folder is null) { Add("Обновить общие папки", "SharedFolder.Refresh", () => workspace.Shared!.RefreshAsync(), SharedCommandIdle); return; }
        Add("Свойства…", "SharedFolder.Properties", () => OpenSharedMembershipAsync(null), CanOpenSharedProperties);
        Add("Добавить документ в папку…", "SharedFolder.Add", () => OpenSharedMembershipAsync(true), CanChangeSharedMembership);
        Add("Удалить выбранные из папки…", "SharedFolder.Remove", () => OpenSharedMembershipAsync(false), CanChangeSharedMembership && workspace.CaptureSharedSelection().Length is > 0 and <= 100);
    }
}
