using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Queue<int> messageNotices=new();
    private readonly HashSet<int> queuedMessageNotices=[];
    private readonly object messageNoticeGate=new();
    private DispatcherOperation? messageNoticeDelivery;
    private bool messageNoticeEnabled,stoppingMessageNotices;
    private int messageNoticeEmployee;
    private Window? messageNotice;
    private Task messageNoticeOperation=Task.CompletedTask;
    private bool PublishDatabaseNotification(DatabaseNotification hint)
    {
        bool accepted=notifications.Publish(hint);
        if(hint.Kind==DatabaseNotificationKind.NewMessage && hint.DocumentId>0 && hint.EmployeeId==Volatile.Read(ref messageNoticeEmployee))
            QueueMessageNotice(hint.DocumentId);
        return accepted;
    }
    private void QueueMessageNotice(int id)
    {
        lock(messageNoticeGate)
        {
            if(stoppingMessageNotices || !messageNoticeEnabled || queuedMessageNotices.Count>=32 || !queuedMessageNotices.Add(id))return;
            messageNotices.Enqueue(id);
            messageNoticeDelivery??=Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>
            {lock(messageNoticeGate)messageNoticeDelivery=null;ShowNextMessageNotice();}));
        }
    }
    private void UpdateMessageNoticePolicy(bool enabled)
    {
        lock(messageNoticeGate)
        {messageNoticeEnabled=enabled;if(!enabled){messageNotices.Clear();queuedMessageNotices.Clear();}}
        if(!enabled)messageNotice?.Close();
    }
    private void UpdateMessageNoticeActor()=>Volatile.Write(ref messageNoticeEmployee,OwnEmployeeId??0);
    private void ShowNextMessageNotice()
    {
        if(closing || messageNotice is not null || !messageNoticeOperation.IsCompleted)return;
        int id;
        lock(messageNoticeGate)
        {if(stoppingMessageNotices || !messageNoticeEnabled || !messageNotices.TryDequeue(out id))return;}
        var notice=new Window{Owner=this,Title="Новое сообщение",Width=420,SizeToContent=SizeToContent.Height,ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        AutomationProperties.SetAutomationId(notice,"Messages.Notice.Window");DesktopLanguagePresentation.Mark(notice,TitleProperty);
        var panel=new StackPanel{Margin=new Thickness(12)};notice.Content=panel;
        var text=new TextBlock{Text="Получено сообщение. Открыть документ?",TextWrapping=TextWrapping.Wrap};DesktopLanguagePresentation.Mark(text,TextBlock.TextProperty);panel.Children.Add(text);
        var identity=new TextBlock{Text=id.ToString(System.Globalization.CultureInfo.InvariantCulture),Margin=new Thickness(0,8,0,8)};AutomationProperties.SetAutomationId(identity,"Messages.Notice.DocumentId");panel.Children.Add(identity);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};panel.Children.Add(buttons);
        var open=new Button{Content="Открыть",MinWidth=100,Margin=new Thickness(3),IsDefault=true};var close=new Button{Content="Закрыть",MinWidth=100,Margin=new Thickness(3),IsCancel=true};
        AutomationProperties.SetAutomationId(open,"Messages.Notice.Open");AutomationProperties.SetAutomationId(close,"Messages.Notice.Close");
        foreach(var button in new[]{open,close}){DesktopLanguagePresentation.Mark(button,ContentControl.ContentProperty);buttons.Children.Add(button);}
        close.Click+=(_,_)=>notice.Close();
        open.Click+=(_,_)=>
        {
            if(closing || !messageNoticeOperation.IsCompleted)return;open.IsEnabled=false;
            messageNoticeOperation=OpenMessageNoticeAsync(notice,id);
        };
        messageNotice=notice;notice.Closed+=(_,_)=>{lock(messageNoticeGate)queuedMessageNotices.Remove(id);if(ReferenceEquals(messageNotice,notice))messageNotice=null;ShowNextMessageNotice();};notice.Show();
    }
    private async Task OpenMessageNoticeAsync(Window notice,int id)
    {
        // Публикуем собственную задачу до того, как синхронное завершение сможет допустить новое уведомление.
        await Task.Yield();
        await RunAsync(async()=>
        {trayIcon?.Restore();await OpenDocumentAsync(new DocumentNodeContext(id),id,startupLifetime.Token);if(!closing)notice.Close();});
        lock(messageNoticeGate)
        {
            if(!closing && !stoppingMessageNotices)
                messageNoticeDelivery??=Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>
                {lock(messageNoticeGate)messageNoticeDelivery=null;ShowNextMessageNotice();}));
        }
    }
    private void StopMessageNotices()
    {
        lock(messageNoticeGate)
        {stoppingMessageNotices=true;messageNotices.Clear();queuedMessageNotices.Clear();messageNoticeDelivery?.Abort();messageNoticeDelivery=null;}
        messageNotice?.Close();messageNotice=null;
    }
}
