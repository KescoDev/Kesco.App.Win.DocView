using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable owner of one standalone document's exact read origin, details and independent preview state.</summary>
/// <remarks>The window supplies a borrowed Application details-read delegate, never SQL or a UI control.
/// Initial load and notification/manual refresh share one latest-operation slot. Refresh revalidates catalog
/// and details; null/revocation or failure clears old pixels. No work membership/read mark/write is created.
/// Caller owns every returned task and must drain this controller before its composition-owned session registry.</remarks>
public sealed class DocumentWindowController:INotifyPropertyChanged,IAsyncDisposable
{
    private readonly Func<DocumentReadContext,int,CancellationToken,Task<DocumentDetails?>> read;
    private readonly LatestOperation loading=new();
    private DocumentDetails? details;
    private bool busy,closed;
    private string status="";
    /// <summary>Captured authority; immutable for the entire standalone View lifetime.</summary>
    public DocumentReadContext Context{get;}
    /// <summary>Only this document may be displayed by the window.</summary>
    public int DocumentId{get;}
    /// <summary>Window-owned portable viewport; it borrows shared catalog/decoder resources through its registry lease.</summary>
    public PreviewViewModel Preview{get;}
    /// <summary>Reauthorized metadata or null after failure/revocation.</summary>
    public DocumentDetails? Details=>details;
    /// <summary>Current owned read/preview task remains active.</summary>
    public bool IsBusy=>busy;
    /// <summary>Safe capability/authorization error; no driver detail.</summary>
    public string Status=>status;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Owns the supplied fresh preview; read adapter remains borrowed.</summary>
    public DocumentWindowController(DocumentReadContext context,int documentId,PreviewViewModel preview,
        Func<DocumentReadContext,int,CancellationToken,Task<DocumentDetails?>> read)
    {ArgumentNullException.ThrowIfNull(context);ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);Context=context;DocumentId=documentId;Preview=preview;this.read=read;}
    /// <summary>Loads or refreshes under the original scope; notification owner may cancel its current phase.</summary>
    public Task RefreshAsync(CancellationToken token=default)
    {
        if(closed)return Task.CompletedTask;
        var previous=details;
        return loading.RunAsync(async ct=>
        {
            if(previous is null)
            {
                var current=await read(Context,DocumentId,ct);Validate(current);
                if(current is not null)await Preview.SelectContextAsync(Context,current,ct);else Preview.Clear();return current;
            }
            var media=Preview.RefreshContextAsync(Context,previous,ct);var header=read(Context,DocumentId,ct);
            try{await Task.WhenAll(media,header);var current=await header;Validate(current);if(current is null)Preview.Clear();return current;}
            catch{Preview.Clear();throw;}
        },value=>{details=value;status=value is null?"Документ больше недоступен в исходном контексте.":"";Changed();},
        _=>{details=null;Preview.Clear();status="Не удалось обновить документ.";Changed();},value=>{busy=value;Changed();},token);
    }
    private void Validate(DocumentDetails? value){if(value is not null&&value.DocumentId!=DocumentId)throw new InvalidDataException("Wrong standalone document.");}
    private void Changed()=>PropertyChanged?.Invoke(this,new(null));
    /// <summary>Cancels/drains metadata and all view requests, then releases only this window's decoder lease.</summary>
    public async ValueTask DisposeAsync(){if(closed)return;closed=true;loading.Cancel();Preview.Clear();try{await loading.DisposeAsync();}finally{await Preview.DisposeAsync();}}
}
