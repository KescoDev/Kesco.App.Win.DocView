using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>B09 read boundary. Implementations enforce authorization on every read; no read initializes settings.</summary>
public interface ICatalogReader
{
    /// <summary>Returns registered identity and existing catalog settings only.</summary>
    Task<CatalogSession?> ReadSessionAsync(CancellationToken token);
    /// <summary>Reads one direct child page for the captured context, including nested type replacements.</summary>
    Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path,CatalogPreferences preferences,PageRequest page,CancellationToken token);
    /// <summary>Reads a bounded document page with the same organization/date/person/type rules as navigation.</summary>
    Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path,CatalogPreferences preferences,PageRequest page,CancellationToken token);
    /// <summary>Resolves an authorized document under current filters, retaining a compatible preferred person where possible.</summary>
    Task<CatalogResolution> ResolveAsync(int documentId,CatalogPath preferred,CatalogPreferences preferences,CancellationToken token);
    /// <summary>Reads an authorized metadata card without marking messages read or assuming work membership.</summary>
    Task<DocumentDetails?> ReadDetailsAsync(int documentId,CatalogPath path,CatalogPreferences preferences,CancellationToken token);
    /// <summary>Returns one direct-link page; callers own cycle protection and do not recursively load a graph.</summary>
    Task<CatalogDocumentPage> ReadLinkedAsync(int documentId,CatalogLinkDirection direction,PageRequest page,CancellationToken token);
}
/// <summary>Provider-neutral lazy catalog lookup; original literal text is preserved by the caller.</summary>
public interface ILookupReader
{
    /// <summary>Searches one authorized catalog with bounded literal substring matching; no implicit selection.</summary>
    Task<LookupPage> ReadLookupAsync(LookupKind kind,string text,PageRequest page,CancellationToken token);
}
/// <summary>Catalog-only settings writes preserve every unrelated setting and recheck operator/organization/CAS.</summary>
public interface ICatalogSettingsStore
{
    /// <summary>Initializes only if expected is null and no settings exist; otherwise updates an unchanged snapshot.</summary>
    Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value,CatalogPreferences? expected,CancellationToken token);
}
/// <summary>Separate authorization mutation for sharing a catalog folder's current composition.</summary>
public interface ICatalogShareStore
{
    /// <summary>One transaction validates the captured context and gives type-8 rights to eligible current documents.</summary>
    Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request,CancellationToken token);
}
/// <summary>Safe persistence failure; writes may require authoritative reconciliation before any retry.</summary>
public sealed class CatalogAccessException(Guid operationId,bool commitOutcomeUnknown) : Exception("Не удалось выполнить операцию каталога. Обновите данные перед повтором.")
{
    /// <summary>Links a safe UI error to centralized provider diagnostics.</summary>
    public Guid OperationId { get; }=operationId;
    /// <summary>The caller cannot infer whether a failed write response followed commit.</summary>
    public bool CommitOutcomeUnknown { get; }=commitOutcomeUnknown;
}

/// <summary>Orchestrates B09 archive navigation, catalog preferences, lookups and explicit folder grants.</summary>
/// <remarks>Presentation owns/awaits tasks; no UI dispatcher is captured. Operations propagate cancellation
/// and a deadline, never retry automatically. Share/preferences use provider-owned transactions.
/// Read pages are independently consistent; context changes are reported rather than rebasing writes.</remarks>
public sealed class CatalogBrowser(ICatalogReader reader,ILookupReader lookups,ICatalogSettingsStore settings,
    ICatalogShareStore shares,ILogger<CatalogBrowser> logger,TimeSpan? timeout=null)
{
    private readonly TimeSpan deadline=timeout??TimeSpan.FromSeconds(30);
    /// <summary>Loads existing settings; initialization remains an explicit user workflow.</summary>
    public Task<CatalogSession?> SessionAsync(CancellationToken token) => Run("Catalog.Session",reader.ReadSessionAsync,token);
    /// <summary>Loads only the requested direct children; validates stable identities before publishing them.</summary>
    public Task<CatalogNodePage> ChildrenAsync(CatalogPath path,CatalogPreferences preferences,PageRequest page,CancellationToken token) => Run("Catalog.Children",async ct=>
    {
        ValidateContext(path,preferences);
        var result=await reader.ReadChildrenAsync(path,preferences,page,ct).ConfigureAwait(false);
        if(result.Items.Count>page.Size || result.Items.Select(x=>x.Path.Value).Distinct().Count()!=result.Items.Count || result.Items.Any(x=>!preferences.Accepts(x.Path)))
            throw new InvalidDataException("Invalid catalog node page.");
        return result;
    },token);
    /// <summary>Loads one document viewport; intermediate paths can intentionally display no documents.</summary>
    public Task<CatalogDocumentPage> DocumentsAsync(CatalogPath path,CatalogPreferences preferences,PageRequest page,CancellationToken token) => Run("Catalog.Documents",async ct=>
    {
        ValidateContext(path,preferences);
        var result=await reader.ReadDocumentsAsync(path,preferences,page,ct).ConfigureAwait(false);ValidatePage(result,page);return result;
    },token);
    /// <summary>Resolves within existing filters without resetting them or silently changing the current organization.</summary>
    public Task<CatalogResolution> ResolveAsync(int id,CatalogPath preferred,CatalogPreferences preferences,CancellationToken token) => Run("Catalog.Resolve",async ct=>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);ValidateContext(preferred,preferences);
        var result=await reader.ResolveAsync(id,preferred,preferences,ct).ConfigureAwait(false);
        if(result.Path is {} path) ValidateContext(path,preferences);return result;
    },token);
    /// <summary>Loads only the selected document's metadata under the captured catalog filters.</summary>
    public Task<DocumentDetails?> DetailsAsync(int id,CatalogPath path,CatalogPreferences preferences,CancellationToken token)=>Run("Catalog.Details",async ct=>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);ValidateContext(path,preferences);
        var result=await reader.ReadDetailsAsync(id,path,preferences,ct).ConfigureAwait(false);
        if(result is not null && result.DocumentId!=id)throw new InvalidDataException("Wrong catalog document.");return result;
    },token);
    /// <summary>Loads one direct relation page; a view must explicitly request subsequent levels.</summary>
    public Task<CatalogDocumentPage> LinkedAsync(int id,CatalogLinkDirection direction,PageRequest page,CancellationToken token)=>Run("Catalog.Linked",async ct=>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);if(!Enum.IsDefined(direction))throw new ArgumentOutOfRangeException(nameof(direction));
        var result=await reader.ReadLinkedAsync(id,direction,page,ct).ConfigureAwait(false);ValidatePage(result,page);return result;
    },token);
    /// <summary>Loads bounded literal catalog names without modifying an existing editor value.</summary>
    public Task<LookupPage> LookupAsync(LookupKind kind,string text,PageRequest page,CancellationToken token)=>Run("Catalog.Lookup",async ct=>
    {
        if(!Enum.IsDefined(kind)||text is null||text.Length>300)throw new ArgumentException("Invalid catalog lookup.");
        var result=await lookups.ReadLookupAsync(kind,text,page,ct).ConfigureAwait(false);
        if(result.Items.Count>page.Size||result.Items.Select(x=>x.Id).Distinct().Count()!=result.Items.Count||result.Items.Any(x=>x.Id<0||x.Id==0&&kind!=LookupKind.CurrentOrganization))throw new InvalidDataException("Invalid lookup page.");
        return result;
    },token);
    /// <summary>Explicit owner-scoped initialization/update; a stale snapshot must be refreshed before another attempt.</summary>
    public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value,CatalogPreferences? expected,CancellationToken token)=>Run("Catalog.Preferences",ct=>settings.SavePreferencesAsync(value,expected,ct),token);
    /// <summary>Executes a separately confirmed immutable share request, never a work or ownership transfer.</summary>
    public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request,CancellationToken token)=>Run("Catalog.Share",ct=>
    {
        ValidateContext(request.Path,request.Preferences);
        if(request.RecipientId<=0 || request.Path.TypeId is null || request.Path.PersonId is null && request.Preferences.CurrentOrganizationId is null)
            throw new ArgumentException("Выберите папку конкретного типа и лица и сотрудника-получателя.");
        return shares.ShareAsync(request,ct);
    },token);
    private static void ValidateContext(CatalogPath path,CatalogPreferences preferences)
    { ArgumentNullException.ThrowIfNull(path);ArgumentNullException.ThrowIfNull(preferences);if(!preferences.Accepts(path))throw new ArgumentException("Путь не соответствует текущей группировке каталога."); }
    private static void ValidatePage(CatalogDocumentPage result,PageRequest page)
    { if(result.Items.Count>page.Size||result.Items.Any(x=>x.DocumentId<=0)||result.Items.Select(x=>x.DocumentId).Distinct().Count()!=result.Items.Count)throw new InvalidDataException("Invalid catalog document page."); }
    /// <summary>Owns only the dependency deadline; caller lifetime and provider errors remain observable.</summary>
    private async Task<T> Run<T>(string operation,Func<CancellationToken,Task<T>> action,CancellationToken token)
    {
        using var timer=new CancellationTokenSource(deadline);using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,timer.Token);
        using var scope=logger.BeginScope(new Dictionary<string,object>{["OperationId"]=Guid.NewGuid(),["Operation"]=operation,["Provider"]=reader.GetType().Name});
        var watch=Stopwatch.StartNew();string outcome="Failed";logger.LogInformation("Catalog operation started");
        try{linked.Token.ThrowIfCancellationRequested();var result=await action(linked.Token).ConfigureAwait(false);outcome="Completed";return result;}
        catch(OperationCanceledException)when(token.IsCancellationRequested){outcome="Cancelled";throw;}
        catch(OperationCanceledException)when(timer.IsCancellationRequested){outcome="TimedOut";throw new TimeoutException("Catalog deadline exceeded.");}
        catch(Exception error){logger.LogError("Catalog operation failed: {ExceptionType}",error.GetType().Name);throw;}
        finally{logger.LogInformation("Catalog operation ended: {Outcome}; elapsed {ElapsedMs} ms",outcome,watch.ElapsedMilliseconds);}
    }
}
