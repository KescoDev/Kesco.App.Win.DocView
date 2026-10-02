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
    private readonly Button sharedAccessCommand,sharedPropertiesCommand,sharedAddCommand,sharedRemoveCommand;
    private bool SharedCommandIdle=>!closing&&sharedFolderService is not null&&workWindow is null&&catalogDialog is null&&folderController.ActiveEditor is null&&history?.IsBusy!=true&&model.ReadMarks?.IsBusy!=true&&!workspace.IsBusy;
    private bool CanOpenOwnerSharedAccess=>SharedCommandIdle&&workspace.IsWork&&model.SelectedFolder is {CanCreate:true,Key.FolderId:not null};
    private bool CanOpenSharedProperties=>SharedCommandIdle&&workspace.IsShared&&workspace.Shared?.Selected is not null;
    private bool CanChangeSharedMembership=>CanOpenSharedProperties&&workspace.Shared?.Selected?.Access==SharedFolderAccess.FullAccess;

    /// <summary>Captures actual-owner folder and owns immediate grant/lookup children until their queue drains.</summary>
    private async Task OpenSharedAccessAsync()
    {
        if(!CanOpenOwnerSharedAccess||model.SelectedFolder is not {} folder)return;
        var controller=new SharedFolderCommandsController(sharedFolderService!,ownerFolder:folder.Key);
        var view=new SharedFolderAccessWindow(controller,folder.Name,value=>lookupFactory(LookupKind.Employee,value,LookupValueFormat.Ids,true)){Owner=this};
        workWindow=view;UpdateState();
        try{await view.ShowAsync();}
        finally{await view.CloseOwnedAsync();workWindow=null;if(!closing&&controller.NeedsRefresh)await workspace.RefreshAsync();if(!closing)UpdateState();}
    }
    /// <summary>Captures one incoming shared-folder command; it never delegates to owner Work/end-work services.</summary>
    private async Task OpenSharedMembershipAsync(bool? present)
    {
        if(!CanOpenSharedProperties||present is not null&&!CanChangeSharedMembership||workspace.Shared?.Selected is not {} folder)return;
        var selected=present==false?workspace.CaptureSharedSelection():[];
        if(present==false&&selected.Length is <1 or >100)return;
        var controller=new SharedFolderCommandsController(sharedFolderService!,sharedFolder:folder.Key,history:history);
        var view=new SharedFolderMembershipWindow(controller,folder.Name,present,selected){Owner=this};workWindow=view;UpdateState();
        try{await view.ShowAsync();}
        finally{await view.CloseOwnedAsync();workWindow=null;if(!closing&&controller.NeedsRefresh)await workspace.RefreshAsync();if(!closing)UpdateState();}
    }
    /// <summary>Shared-root context has properties and scoped placement actions, never foreign folder CRUD/rules.</summary>
    private void PrepareSharedFolderMenu(ContextMenu menu,SharedFolderNode node)
    {
        menu.Items.Clear();if(node.IsPlaceholder)return;
        void Add(string text,string id,Func<Task> action,bool enabled){var item=new MenuItem{Header=text,IsEnabled=enabled};AutomationProperties.SetAutomationId(item,id);item.Click+=async(_,_)=>await RunAsync(action);menu.Items.Add(item);}
        if(node.Folder is null){Add("Обновить общие папки","SharedFolder.Refresh",()=>workspace.Shared!.RefreshAsync(),SharedCommandIdle);return;}
        Add("Свойства…","SharedFolder.Properties",()=>OpenSharedMembershipAsync(null),CanOpenSharedProperties);
        Add("Добавить документ в папку…","SharedFolder.Add",()=>OpenSharedMembershipAsync(true),CanChangeSharedMembership);
        Add("Удалить выбранные из папки…","SharedFolder.Remove",()=>OpenSharedMembershipAsync(false),CanChangeSharedMembership&&workspace.CaptureSharedSelection().Length is >0 and <=100);
    }
}
