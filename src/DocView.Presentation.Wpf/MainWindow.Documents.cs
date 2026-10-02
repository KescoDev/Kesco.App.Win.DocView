using DocView.Application;
using DocView.Domain;
using System.Windows;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Bounded owned-document windows and their routing through the existing root notification queue.</summary>
internal sealed partial class MainWindow
{
    private readonly Dictionary<DocumentSessionKey,DocumentWindow> documentWindows=[];
    private readonly Func<DocumentReadContext,int,Action<DatabaseNotification>,DocumentWindow>? documentWindowFactory;
    private bool deferredRootRefresh;
    private bool ActiveDocumentChild=>documentWindows.Values.Any(x=>x.IsActive&&x.WindowState!=WindowState.Minimized);
    private bool RootCanReconcile=>archiveLoaded&&IsActive&&WindowState!=WindowState.Minimized&&!closing
        &&folderController.ActiveEditor is null&&catalogDialog is null&&workWindow is null&&history?.IsBusy!=true&&model.ReadMarks?.IsBusy!=true;

    /// <summary>Opens only the captured origin; same-key reuse preserves viewport, another scope never replaces it.</summary>
    internal Task OpenDocumentAsync(DocumentReadContext context,int id,CancellationToken token=default)
    {
        Dispatcher.VerifyAccess();token.ThrowIfCancellationRequested();
        if(closing||documentWindowFactory is null)return Task.CompletedTask;
        var key=new DocumentSessionKey(context,id);
        if(documentWindows.TryGetValue(key,out var previous))
        {if(previous.WindowState==WindowState.Minimized)previous.WindowState=WindowState.Normal;previous.Activate();return Task.CompletedTask;}
        if(documentWindows.Count>=7)throw new DocumentContentException("Закройте одно из отдельных окон документов.");
        var window=documentWindowFactory(context,id,hint=>notifications.Publish(hint));window.Owner=this;documentWindows.Add(key,window);
        window.Activated+=(_,_)=>{if(!closing)UpdateState();};window.Deactivated+=(_,_)=>{if(!closing)UpdateState();};
        window.Closed+=async(_,_)=>
        {
            documentWindows.Remove(key);subscriptions?.SelectAdditionalDocuments(documentWindows.Keys.Select(x=>x.DocumentId).Distinct().ToArray());
            try{await window.CloseOwnedAsync();}catch(Exception error){logger.LogWarning("Owned document cleanup failed: {ExceptionType}",error.GetType().Name);}
            if(!closing)UpdateState();
        };
        try{window.Show();subscriptions?.SelectAdditionalDocuments(documentWindows.Keys.Select(x=>x.DocumentId).Distinct().ToArray());}
        catch{documentWindows.Remove(key);window.Close();throw;}
        return Task.CompletedTask;
    }
    private Task OpenCurrentDocumentAsync()=>workspace.ReadContext is {} context&&workspace.Details is {} document
        ?OpenDocumentAsync(context,document.DocumentId):Task.CompletedTask;

    /// <summary>One queue dispatches root/child refreshes. A root edit remains suspended while active read-only children can reconcile.</summary>
    private async Task ReconcileDocumentViewsAsync(NotificationBatch batch,CancellationToken token)
    {
        if(closing)return;
        if(batch.RequiresReconciliation)copyEvents?.Publish(0);
        else foreach(int id in batch.Notifications.Select(x=>x.DocumentId).Distinct())copyEvents?.Publish(id);
        if(RootCanReconcile&&!workspace.IsBusy&&!workspace.IsCardBusy)
        {deferredRootRefresh=false;await workspace.ReconcileExternalAsync(batch,token);}
        else deferredRootRefresh=true;
        foreach(var child in documentWindows.Values.ToArray())
        {
            token.ThrowIfCancellationRequested();
            if(batch.RequiresReconciliation||batch.Notifications.Any(x=>x.DocumentId==child.SessionKey.DocumentId||x.DocumentId==0))
                await child.RefreshAsync(token);
        }
    }
}
