using System.ComponentModel;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Owned callback chooser with latest-page cancellation and final source revalidation.</summary>
public sealed class LegacyLaunchChoiceViewModel(Func<int,CancellationToken,Task<LegacyLaunchChoicePage>> read,
    Func<LegacyLaunchCandidate,CancellationToken,Task<bool>> revalidate,bool allowNew,bool allowElectronicForm) : INotifyPropertyChanged,IAsyncDisposable
{
    private readonly LatestOperation page=new(),acceptance=new();
    private long revision;
    private bool closed;
    /// <summary>Only the current explicit page.</summary>
    public IReadOnlyList<LegacyLaunchCandidate> Items{get;private set;}=[];
    /// <summary>Zero-based page start.</summary>
    public int Offset{get;private set;}
    /// <summary>Provider look-ahead.</summary>
    public bool HasMore{get;private set;}
    /// <summary>Either owned operation is running.</summary>
    public bool IsBusy{get;private set;}
    /// <summary>Original CheckSimilar New choice; never a document creation.</summary>
    public bool AllowNew=>allowNew;
    /// <summary>Current page identity selected by the user.</summary>
    public int? SelectedId{get;private set;}
    /// <summary>Visible safe static state.</summary>
    public string Status{get;private set;}="";
    /// <summary>Original ReturnEform gate and current owned-page membership.</summary>
    public bool CanAccept=>!closed&&!IsBusy&&Items.Any(x=>x.DocumentId==SelectedId &&(allowElectronicForm||!x.HasElectronicForm));
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Replaces one page; invalidates every old selection/acceptance.</summary>
    public Task LoadAsync(int offset,CancellationToken token=default)
    {
        if(closed||offset<0||offset%100!=0)return Task.CompletedTask;
        revision++;acceptance.Cancel();SelectedId=null;Items=[];HasMore=false;Status="Загрузка документов…";Changed();
        return page.RunAsync(ct=>read(offset,ct),result=>
        {
            if(result.Items.Count>100||result.Items.Any(x=>x.DocumentId<=0)||result.Items.Select(x=>x.DocumentId).Distinct().Count()!=result.Items.Count)
                throw new InvalidDataException("Invalid callback choice page.");
            Items=result.Items;Offset=offset;HasMore=result.HasMore;Status=Items.Count==0?"Документы не найдены.":"";Changed();
        },_=>{Status="Не удалось прочитать документы. Повторите загрузку.";Changed();},busy=>{IsBusy=busy;Changed();},token);
    }
    /// <summary>Never selects a foreign/off-page identity or retains an old pending acceptance.</summary>
    public void Select(int? id)
    {revision++;acceptance.Cancel();SelectedId=!closed&&!IsBusy&&Items.Any(x=>x.DocumentId==id)?id:null;Changed();}
    /// <summary>One explicit acceptance; revoked/current-page changes never return a stale callback identity.</summary>
    public async Task<int?> AcceptAsync(CancellationToken token=default)
    {
        if(!CanAccept)return null;
        var candidate=Items.Single(x=>x.DocumentId==SelectedId);long expected=revision;bool valid=false;
        await acceptance.RunAsync(ct=>revalidate(candidate,ct),result=>{if(expected==revision)valid=result;},
            _=>{Status="Не удалось подтвердить выбор документа.";Changed();},busy=>{IsBusy=busy;Changed();},token);
        if(closed||token.IsCancellationRequested||expected!=revision||!valid)return null;
        return candidate.DocumentId;
    }
    private void Changed(){if(!closed)PropertyChanged?.Invoke(this,new(null));}
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {if(closed)return;closed=true;revision++;page.Cancel();acceptance.Cancel();await Task.WhenAll(page.DisposeAsync().AsTask(),acceptance.DisposeAsync().AsTask());PropertyChanged=null;}
}
