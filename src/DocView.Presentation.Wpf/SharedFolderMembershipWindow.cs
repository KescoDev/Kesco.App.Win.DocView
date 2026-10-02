using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Owned shared-folder properties or confirmed scoped membership command; never edits the owner's root or archive content.</summary>
/// <remarks>Properties recheck effective access. Detached ID input and confirmation precede one controller write.
/// View owns/drains all actions and the controller on close; confirmed transitions are registered by Core, not this View.</remarks>
internal sealed class SharedFolderMembershipWindow : Window,IOwnedLookupWindow
{
    private readonly SharedFolderCommandsController controller;
    private readonly bool? present;
    private readonly TextBlock details=new(){TextWrapping=TextWrapping.Wrap},status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly TextBox ids=new(){MaxLength=1100,Margin=new Thickness(0,8,0,8)};
    private readonly Button apply;
    private readonly TaskCompletionSource completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active=Task.CompletedTask;private bool closing,allowClose;
    internal SharedFolderMembershipWindow(SharedFolderCommandsController controller,string caption,bool? present=null,IReadOnlyList<int>? documentIds=null)
    {
        this.controller=controller;this.present=present;Title=present is null?$"Свойства общей папки «{caption}»":$"Расположения в общей папке «{caption}»";Width=550;Height=290;MinWidth=450;MinHeight=240;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this,present is null?"SharedProperties.Window":"SharedMembership.Window");var body=new DockPanel{Margin=new Thickness(14)};Content=body;
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(buttons,Dock.Bottom);body.Children.Add(buttons);
        apply=Button(present==true?"Добавить в папку":"Удалить из папки","SharedMembership.Apply",ApplyAsync);apply.Visibility=present is null?Visibility.Collapsed:Visibility.Visible;buttons.Children.Add(apply);
        buttons.Children.Add(Button("Обновить","SharedMembership.Refresh",controller.LoadAsync));buttons.Children.Add(Button("Закрыть","SharedMembership.Close",()=>{Close();return Task.CompletedTask;}));
        var content=new StackPanel();body.Children.Add(content);AutomationProperties.SetAutomationId(details,"SharedProperties.Details");content.Children.Add(details);
        if(present is not null){content.Children.Add(new TextBlock{Text=present==true?"Коды документов (до 100, через ;):":"Удаляются только расположения этой общей папки. Архивные документы сохраняются.",TextWrapping=TextWrapping.Wrap});
            ids.Text=string.Join(";",documentIds??[]);ids.IsReadOnly=present==false;AutomationProperties.SetAutomationId(ids,"SharedMembership.Ids");content.Children.Add(ids);ids.TextChanged+=(_,_)=>Render();}
        AutomationProperties.SetAutomationId(status,"SharedMembership.Status");content.Children.Add(status);controller.PropertyChanged+=Changed;Loaded+=async(_,_)=>{active=RunAsync(controller.LoadAsync);await active;};Closed+=(_,_)=>completion.TrySetResult();Render();
    }
    internal Task ShowAsync(){Show();return completion.Task;}
    public Task CloseOwnedAsync(){if(!closing)Close();return completion.Task;}
    private Button Button(string text,string id,Func<Task> action){var button=new Button{Content=text,Padding=new Thickness(8,4,8,4),Margin=new Thickness(4,0,0,0)};AutomationProperties.SetAutomationId(button,id);button.Click+=async(_,_)=>{if(!closing&&!controller.IsBusy){active=RunAsync(action);await active;}};return button;}
    private async Task ApplyAsync()
    {
        var pieces=ids.Text.Split([';',',',' ','\r','\n','\t'],StringSplitOptions.RemoveEmptyEntries);var captured=new List<int>();
        foreach(var piece in pieces){if(!int.TryParse(piece,NumberStyles.None,CultureInfo.InvariantCulture,out int id)||id<=0){status.Text="Укажите положительные коды документов.";return;}captured.Add(id);}
        if(captured.Count is <1 or >100){status.Text="Выберите от 1 до 100 документов.";return;}
        if(present==false){var confirmation=new SearchDecisionWindow("Удалить выбранные расположения общей папки? Архив и другие папки сохранятся."){Owner=this,Title="Общая папка"};AutomationProperties.SetAutomationId(confirmation,"SharedMembership.ConfirmRemove");if(!await confirmation.AskAsync())return;}
        if(closing)return;int version=controller.CommittedVersion;await controller.ChangeAsync(captured,present!.Value);
        if(version!=controller.CommittedVersion&&!closing){ids.Text="";}
    }
    private async Task RunAsync(Func<Task> action){try{await action();}catch(Exception){if(!closing)status.Text="Действие не выполнено. Обновите данные.";}finally{Render();}}
    private void Changed(object? sender,PropertyChangedEventArgs e)=>Render();
    private void Render()
    {apply.IsEnabled=!closing&&!controller.IsBusy&&!controller.IsUncertain&&controller.Available&&ids.Text.Length>0;ids.IsEnabled=!closing&&!controller.IsBusy;
     details.Text=controller.CurrentSharedFolder is {} folder?$"Владелец: {folder.OwnerName}\nДоступ: {(folder.Access==SharedFolderAccess.FullAccess?"полный доступ к расположениям этой папки":"только чтение")}":"Проверка общего доступа…";status.Text=controller.Status;}
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);if(allowClose)return;e.Cancel=true;if(closing)return;closing=true;IsEnabled=false;controller.CancelCurrent();
        try{foreach(var child in OwnedWindows.Cast<Window>().ToArray()){if(child is IOwnedLookupWindow owned)await owned.CloseOwnedAsync();else child.Close();}await active;await controller.DisposeAsync();controller.PropertyChanged-=Changed;}
        finally{await Dispatcher.InvokeAsync(()=>{allowClose=true;Close();});}
    }
}
