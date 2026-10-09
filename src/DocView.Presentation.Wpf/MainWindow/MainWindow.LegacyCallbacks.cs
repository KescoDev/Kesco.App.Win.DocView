using System.Collections.Immutable;
using System.Windows;
using System.Windows.Interop;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private SearchResultsBrowser? callbackSearch;
    private ILegacySimilarLaunchReader? callbackSimilar;
    private IReadOnlySet<string> callbackOrigins=new HashSet<string>();
    internal void ConfigureLegacyCallbacks(SearchResultsBrowser results,ILegacySimilarLaunchReader? similar,IReadOnlySet<string> origins)
    {callbackSearch=results;callbackSimilar=similar;callbackOrigins=origins;}
    private async Task<LegacyLaunchReceipt> ExecuteSearchCallbackAsync(SearchLaunch request,CancellationToken token)
    {
        if(!CanOpenSearch || OwnEmployeeId is not {} employee || callbackSearch is null)return Result(LegacyLaunchOutcome.Busy,"LaunchSearchBusy");
        return await RunLegacyCallbackAsync(request.Callback!,"search",async ct=>
        {
            string xml=request.CriteriaXml;
            while(!closing)
            {
                var editor=searchWorkflow!.CreateEditor(this,employee,xml);
                await ShowLaunchWindowAsync(editor,editor.ShowAsync,ct);xml=editor.DraftXml;
                if(editor.SearchReceipt is not {} receipt)return 0;
                if(receipt.Count>0 && receipt.Count<display.Current.Layout.MaximumSearchResults)
                {
                    var context=new FoundDocumentContext(employee);
                    var choice=new LegacyLaunchChoiceViewModel(async(offset,cancellation)=>
                    {
                        var page=await callbackSearch.DocumentsAsync(context,new PageRequest(offset),cancellation);
                        return new(page.Items.Select(x=>new LegacyLaunchCandidate(x.DocumentId,x.Title,x.TypeName,x.Number,
                            x.DocumentDate is {} date?DateOnly.FromDateTime(date):null)).ToArray(),page.HasMore);
                    },async(candidate,cancellation)=>await callbackSearch.DetailsAsync(context,candidate.DocumentId,cancellation) is not null,false,true);
                    return await ChooseLaunchDocumentAsync(new(choice){Owner=this},ct);
                }
                var decision=new SearchDecisionWindow(receipt.Count==0?"Документы не найдены. Изменить запрос и повторить поиск?":"Найдено слишком много документов. Уточнить поиск?"){Owner=this};
                bool retry=false;
                await ShowLaunchWindowAsync(decision,async()=>retry=await decision.AskAsync(),ct);
                if(!retry)return 0;
            }
            token.ThrowIfCancellationRequested();return 0;
        },token);
    }
    private async Task<LegacyLaunchReceipt> ExecuteSimilarCallbackAsync(CheckSimilarLaunch request,CancellationToken token)
    {
        if(callbackSimilar is null)return Result(LegacyLaunchOutcome.Refused,"LaunchSimilarAdapterUnavailable");
        if(!CanOpenSearch)return Result(LegacyLaunchOutcome.Busy,"LaunchSimilarBusy");
        return await RunLegacyCallbackAsync(request.Callback,"checksimilar",async ct=>
        {
            var mode=SimilarDocumentMode.PersonsAndDate;
            bool russian=string.Equals(language?.UiLanguage,"RU",StringComparison.OrdinalIgnoreCase);
            ImmutableArray<SimilarDocument> snapshot=default;
            var choice=new LegacyLaunchChoiceViewModel(async(offset,cancellation)=>
            {
                using var bounded=CancellationTokenSource.CreateLinkedTokenSource(cancellation);bounded.CancelAfter(TimeSpan.FromSeconds(30));
                if(snapshot.IsDefault)snapshot=await callbackSimilar.ReadAsync(request,mode,russian,bounded.Token);
                bounded.Token.ThrowIfCancellationRequested();
                return new(snapshot.Skip(offset).Take(100).Select(x=>new LegacyLaunchCandidate(x.DocumentId,x.Name,x.TypeName,x.Number,x.Date,x.HasElectronicData)).ToArray(),snapshot.Length>offset+100);
            },async(candidate,cancellation)=>
            {
                using var bounded=CancellationTokenSource.CreateLinkedTokenSource(cancellation);bounded.CancelAfter(TimeSpan.FromSeconds(30));
                var current=await callbackSimilar.ReadAsync(request,mode,russian,bounded.Token);
                bounded.Token.ThrowIfCancellationRequested();
                return current.Any(x=>x.DocumentId==candidate.DocumentId &&(request.ReturnElectronicForm || !x.HasElectronicData));
            },true,request.ReturnElectronicForm);
            return await ChooseLaunchDocumentAsync(new(choice,request.PersonSearchMode,value=>{mode=value;snapshot=default;}){Owner=this},ct);
        },token);
    }
    private async Task<int> ChooseLaunchDocumentAsync(LegacyLaunchChoiceWindow view,CancellationToken token)
    {int selected=0;await ShowLaunchWindowAsync(view,async()=>selected=await view.ChooseAsync(),token);return selected;}
    private async Task ShowLaunchWindowAsync(Window view,Func<Task> show,CancellationToken token)
    {
        workWindow=view;UpdateState();
        try{await OwnedWindowRequest.ObserveAsync(view,show(),token);}
        finally{if(view is IOwnedLookupWindow owned)await owned.CloseOwnedAsync();if(ReferenceEquals(workWindow,view))workWindow=null;UpdateState();}
    }
    private async Task<LegacyLaunchReceipt> RunLegacyCallbackAsync(LaunchCallback callback,string command,Func<CancellationToken,Task<int>> choose,CancellationToken token)
    {
        LegacyCallbackReply reply;
        try{reply=LegacyCallbackReply.Capture(callback,callbackOrigins);}
        catch(Exception error) when(error is LegacyLaunchException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {return Result(LegacyLaunchOutcome.Refused,"LaunchCallbackDestinationRefused");}
        searchActionBusy=true;UpdateState();
        try
        {
            int selected;
            try{selected=await choose(token);}
            catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
            catch(Exception error){logger.LogWarning("Legacy callback choice unavailable: {ExceptionType}",error.GetType().Name);selected=-1;}
            token.ThrowIfCancellationRequested();if(closing)return Result(LegacyLaunchOutcome.ShuttingDown,"LaunchCallbackOwnerClosing");
            return Result(await reply.SendAsync(selected,command,new WindowInteropHelper(this).Handle,token),"LaunchCallbackReply");
        }
        finally{searchActionBusy=false;UpdateState();}
    }
}
