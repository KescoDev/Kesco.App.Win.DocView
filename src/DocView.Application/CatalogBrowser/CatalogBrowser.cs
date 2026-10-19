using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>B09 catalog boundary. Initial session load preserves provider-owned legacy initialization; other reads enforce visibility.</summary>
public interface ICatalogReader
{
    /// <summary>Loads registered identity/settings; the provider's first load may preserve original default/fallback/activity effects.</summary>
    Task<CatalogSession?> ReadSessionAsync(CancellationToken token);
    /// <summary>Reads one direct child page for the captured context, including nested type replacements.</summary>
    Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token);
    /// <summary>Finds one visual page offset in the provider's bounded original child result.</summary>
    Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Restores a saved path through the original full-path operation; it never authorizes document access.</summary>
    Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Reads one visual page of the original server-selected bounded display metadata.</summary>
    Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token);
    /// <summary>Uses original full-path matching for the supplied catalog hint, with independently observed settings effects.</summary>
    Task<CatalogResolution> ResolveAsync(int documentId, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Reads an authorized metadata card without marking messages read or assuming work membership.</summary>
    Task<DocumentDetails?> ReadDetailsAsync(int documentId, CatalogPath path, CatalogPreferences preferences, CancellationToken token);
    /// <summary>Returns one direct-link page; callers own cycle protection and do not recursively load a graph.</summary>
    Task<CatalogDocumentPage> ReadLinkedAsync(int documentId, CatalogLinkDirection direction, PageRequest page, CancellationToken token);
}
/// <summary>Original full-path operation for captured noncatalog return/save navigation, without inventing a replacement hint.</summary>
public interface ICatalogOriginalPathResolver
{
    /// <summary>Preserves the original hint and server-owned date-reset behavior; failed response may require settings reconciliation.</summary>
    Task<CatalogResolution> ResolveOriginalAsync(int documentId, CatalogResolutionHint hint, CatalogPreferences preferences, CancellationToken token);
}
/// <summary>Provider-neutral lazy catalog lookup; original literal text is preserved by the caller.</summary>
public interface ILookupReader
{
    /// <summary>Searches one authorized catalog with bounded literal substring matching; no implicit selection.</summary>
    Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token);
}
/// <summary>Catalog-only settings writes preserve every unrelated setting and recheck operator/organization/CAS.</summary>
public interface ICatalogSettingsStore
{
    /// <summary>Ensures original settings initialization, then updates only catalog fields against the captured or cold-load baseline.</summary>
    Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token);
}
/// <summary>Separate authorization mutation for sharing a catalog folder's current composition.</summary>
public interface ICatalogShareStore
{
    /// <summary>Checks known context conflicts before the original server-owned grant operation; no atomic preflight-to-commit guarantee.</summary>
    Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token);
}
/// <summary>Safe persistence failure; writes may require authoritative reconciliation before any retry.</summary>
public sealed class CatalogAccessException(Guid operationId, bool commitOutcomeUnknown) : Exception("Не удалось выполнить операцию каталога. Обновите данные перед повтором.")
{
    /// <summary>Links a safe UI error to centralized provider diagnostics.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>The caller cannot infer whether a failed write response followed commit.</summary>
    public bool CommitOutcomeUnknown { get; } = commitOutcomeUnknown;
}
/// <summary>Closed original metadata capacity warning; the current tree/page remains intact until explicit refresh.</summary>
public sealed class CatalogCapacityException(bool mayHaveChangedSettings) : Exception("Ветка каталога слишком велика. Уточните группировку или фильтры и обновите каталог.")
{
    /// <summary>The original procedure may have initialized settings before the oversized response.</summary>
    public bool MayHaveChangedSettings { get; } = mayHaveChangedSettings;
}

/// <summary>Orchestrates B09 archive navigation, catalog preferences, lookups and explicit folder grants.</summary>
/// <remarks>Presentation owns/awaits tasks; no UI dispatcher is captured. Operations propagate cancellation
/// and a deadline, never retry automatically. Share preserves its original procedure boundary; preferences use guarded writes.
/// Read pages are independently consistent; context changes are reported rather than rebasing writes.</remarks>
public sealed partial class CatalogBrowser(ICatalogReader reader, ILookupReader lookups, ICatalogSettingsStore settings,
    ICatalogShareStore shares, ILogger<CatalogBrowser> logger, TimeSpan? timeout = null)
{
    private readonly TimeSpan deadline = timeout ?? TimeSpan.FromSeconds(30);
    private IPinnedDocumentStore Pins => reader as IPinnedDocumentStore ?? throw new NotSupportedException("Pinned document adapter unavailable.");
    /// <summary>Loads existing DocumentNode settings without creating or repairing them.</summary>
    public Task<PinnedDocumentSettings?> PinnedAsync(CancellationToken token) => Run("Catalog.Pins", Pins.ReadPinnedAsync, token);
    /// <summary>Resolves bounded pinned captions under the current principal's authorization.</summary>
    public Task<IReadOnlyList<CatalogDocument>> PinnedRowsAsync(PinnedDocumentSettings settings, CancellationToken token) => Run("Catalog.PinRows", ct => Pins.ReadPinnedRowsAsync(settings, ct), token);
    /// <summary>Reads a direct-link row in its independent pinned-document context.</summary>
    public Task<DocumentDetails?> NodeDetailsAsync(DocumentNodeContext context, int id, CancellationToken token) => Run("Catalog.NodeDetails", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(context.RootDocumentId);
        if (!Enum.IsDefined(context.Direction)) throw new ArgumentException("Unknown relation direction.");
        var details = await Pins.ReadNodeDetailsAsync(context, id, ct); if (details is not null && details.DocumentId != id) throw new InvalidDataException("Wrong linked document."); return details;
    }, token);
    /// <summary>Updates only the original pinned setting and requires reconciliation after uncertain outcomes.</summary>
    public Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value, PinnedDocumentSettings expected, CancellationToken token) => Run("Catalog.SavePins", ct =>
    { PinnedDocumentSettings.ValidateEdit(value, expected); return Pins.SavePinnedAsync(value, expected, ct); }, token);
    /// <summary>Loads existing settings; initialization remains an explicit user workflow.</summary>
    public Task<CatalogSession?> SessionAsync(CancellationToken token) => Run("Catalog.Session", async ct =>
    { var session = await reader.ReadSessionAsync(ct).ConfigureAwait(false); if (session?.EmployeeId is <= 0) throw new InvalidDataException("Invalid catalog principal."); return session; }, token);
    /// <summary>Loads only the requested direct children; validates stable identities before publishing them.</summary>
    public Task<CatalogNodePage> ChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.Children", async ct =>
    {
        ValidateContext(path, preferences);
        var result = await reader.ReadChildrenAsync(path, preferences, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Path.Value).Distinct().Count() != result.Items.Count || result.Items.Any(x => !preferences.Accepts(x.Path) || !Enum.IsDefined(x.Kind)))
            throw new InvalidDataException("Invalid catalog node page.");
        return result;
    }, token);
    /// <summary>Locates a saved selection in one bounded original child result, without creating all visual nodes.</summary>
    public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences prefs, CancellationToken token) => Run("Catalog.Locate", async ct =>
    { ValidateContext(parent, prefs); ValidateContext(child, prefs); var offset = await reader.LocateChildAsync(parent, child, prefs, ct); if (offset is { } position && (position < 0 || position % 100 != 0)) throw new InvalidDataException("Invalid child offset."); return offset; }, token);
    /// <summary>Reads a saved path's ancestry; actual child existence/visibility is rechecked during lazy restoration.</summary>
    public Task<IReadOnlyList<CatalogPath>> RouteAsync(CatalogPath path, CatalogPreferences prefs, CancellationToken token) => Run("Catalog.Route", async ct =>
    {
        ValidateContext(path, prefs); var route = await reader.ReadRouteAsync(path, prefs, ct);
        if (route.Count == 0 || route.Count > 131 || route[0] != CatalogPath.Root || route[^1] != path || route.Any(x => !prefs.Accepts(x))) throw new InvalidDataException("Invalid route."); return route;
    }, token);
    /// <summary>Loads one document viewport; intermediate paths can intentionally display no documents.</summary>
    public Task<CatalogDocumentPage> DocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.Documents", async ct =>
    {
        ValidateContext(path, preferences);
        var result = await reader.ReadDocumentsAsync(path, preferences, page, ct).ConfigureAwait(false); ValidatePage(result, page); return result;
    }, token);
    /// <summary>Resolves through original catalog-hint matching; reconciles only verified original server settings effects.</summary>
    public Task<CatalogResolution> ResolveAsync(int id, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.Resolve", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentNullException.ThrowIfNull(preferred); ArgumentNullException.ThrowIfNull(preferences);
        var result = await reader.ResolveAsync(id, preferred, preferences, ct).ConfigureAwait(false);
        ValidateResolution(result, preferences);
        return result;
    }, token);
    /// <summary>Runs the source full-path operation for an explicitly captured original return context; no implicit source fabrication.</summary>
    public Task<CatalogResolution> ResolveOriginalAsync(int id, CatalogResolutionHint hint, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.ResolveOriginal", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ArgumentNullException.ThrowIfNull(hint);
        ArgumentNullException.ThrowIfNull(preferences);
        var port = reader as ICatalogOriginalPathResolver ?? throw new NotSupportedException("Original return-path capability unavailable.");
        var result = await port.ResolveOriginalAsync(id, hint, preferences, ct).ConfigureAwait(false);
        ValidateResolution(result, preferences); return result;
    }, token);
    /// <summary>Validates a bounded neutral route against the original or explicitly reconciled session, never save authority.</summary>
    private static void ValidateResolution(CatalogResolution result, CatalogPreferences preferences)
    {
        if (result.ReconciledSession is { } session)
        {
            if (session.EmployeeId <= 0 || session.Preferences is null) throw new InvalidDataException("Invalid reconciled catalog session.");
            preferences = session.Preferences;
        }
        if (result.Path is { } path)
        {
            ValidateContext(path, preferences);
            if (result.Route is { } route && (route.Count > 131 || route.Count == 0 || route[0] != CatalogPath.Root || route[^1] != path || route.Distinct().Count() != route.Count || route.Any(x => !preferences.Accepts(x))))
                throw new InvalidDataException("Invalid catalog route.");
        }
    }
    /// <summary>Loads only the selected document's metadata under the captured catalog filters.</summary>
    public Task<DocumentDetails?> DetailsAsync(int id, CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Run("Catalog.Details", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); ValidateContext(path, preferences);
        var result = await reader.ReadDetailsAsync(id, path, preferences, ct).ConfigureAwait(false);
        if (result is not null && result.DocumentId != id) throw new InvalidDataException("Wrong catalog document."); return result;
    }, token);
    /// <summary>Reads a bounded document-person submenu; provider rechecks the exact source context before revealing names.</summary>
    public Task<LookupPage> DocumentPeopleAsync(DocumentReadContext context, int id, PageRequest page, CancellationToken token) => Run("Catalog.DocumentPeople", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var port = reader as IDocumentPeopleReader ?? throw new NotSupportedException("Document people are unavailable.");
        var result = await port.ReadDocumentPeopleAsync(context, id, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Any(x => x.Id <= 0) || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count)
            throw new InvalidDataException("Invalid document people page.");
        return result;
    }, token);
    /// <summary>Loads one source-link popup viewport with deadlines and validation, without navigating or writing settings.</summary>
    public Task<DocumentLinkTreePage> LinkTreeAsync(DocumentReadContext context, int id, CatalogLinkDirection direction,
        DocumentLinkNodeKey? parent, DocumentLinkViewPreferences preferences, PageRequest page, CancellationToken token) => Run("Catalog.LinkTree", async ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentNullException.ThrowIfNull(preferences); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || parent is { Id: <= 0 } || parent is { Kind: DocumentLinkNodeKind.Document }
            || parent is { } key && !Enum.IsDefined(key.Kind)) throw new ArgumentException("Invalid link tree context.");
        var port = reader as IDocumentLinkTreeReader ?? throw new NotSupportedException("Link tree is unavailable.");
        var result = await port.ReadLinkTreeAsync(context, id, direction, parent, preferences, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Key).Distinct().Count() != result.Items.Count ||
            result.Items.Any(x => x.Key.Id <= 0 || !Enum.IsDefined(x.Key.Kind) ||
                (x.Key.Kind == DocumentLinkNodeKind.Document ? x.DocumentId is not > 0 || x.HasChildren || x.Document?.DocumentId != x.DocumentId : x.DocumentId is not null || x.Document is not null || !x.HasChildren))
            || parent is not null && result.Items.Any(x => x.Key.Kind != DocumentLinkNodeKind.Document)) throw new InvalidDataException("Invalid link tree page.");
        return result;
    }, token);
    /// <summary>Determines the source Links toolbar capability with an authorized presence read, not an eager tree load.</summary>
    public Task<bool> HasDirectLinksAsync(DocumentReadContext context, int id, CancellationToken token) => Run("Catalog.HasLinks", ct =>
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        return (reader as IDocumentLinkTreeReader ?? throw new NotSupportedException("Links are unavailable.")).HasDirectLinksAsync(context, id, ct);
    }, token);
    /// <summary>Loads one direct relation page; a view must explicitly request subsequent levels.</summary>
    public Task<CatalogDocumentPage> LinkedAsync(int id, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => Run("Catalog.Linked", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        var result = await reader.ReadLinkedAsync(id, direction, page, ct).ConfigureAwait(false); ValidatePage(result, page); return result;
    }, token);
    /// <summary>Loads bounded literal catalog names without modifying an existing editor value.</summary>
    public Task<LookupPage> LookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => Run("Catalog.Lookup", async ct =>
    {
        if (!Enum.IsDefined(kind) || text is null || text.Length > 300) throw new ArgumentException("Invalid catalog lookup.");
        var result = await lookups.ReadLookupAsync(kind, text, page, ct).ConfigureAwait(false);
        if (result.Items.Count > page.Size || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count || result.Items.Any(x => x.Id < 0 || x.Id == 0 && kind != LookupKind.CurrentOrganization)) throw new InvalidDataException("Invalid lookup page.");
        return result;
    }, token);
    /// <summary>Explicit owner-scoped initialization/update; a stale snapshot must be refreshed before another attempt.</summary>
    public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Run("Catalog.Preferences", ct => settings.SavePreferencesAsync(value, expected, ct), token);

    /// <summary>Reads a bounded source type-chooser section without applying archive organization/date filters.</summary>
    public Task<LookupPage> TypeLookupAsync(DocumentTypeLookupSection section, int? parentId, string text, PageRequest page, CancellationToken token) => Run("Catalog.TypeLookup", async ct =>
    {
        if (!Enum.IsDefined(section) || text is null || text.Length > 300 ||
            (section == DocumentTypeLookupSection.All ? parentId is not null : parentId is null or <= 0)) throw new ArgumentException("Invalid type lookup context.");
        var result = await TypeLookups.ReadTypeLookupAsync(section, parentId, text, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Restores a related type in the unfiltered main directory without iterating every name page.</summary>
    public Task<int?> LocateTypeLookupAsync(int id, CancellationToken token) => Run("Catalog.LocateType", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); var offset = await TypeLookups.LocateTypeLookupAsync(id, ct).ConfigureAwait(false);
        if (offset is { } value && (value < 0 || value % 100 != 0)) throw new InvalidDataException("Invalid type page offset."); return offset;
    }, token);
    /// <summary>Resolves only a visible selected-name page; no unknown ID is automatically removed from its draft.</summary>
    public Task<IReadOnlyList<LookupEntry>> TypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Run("Catalog.TypeNames", async ct =>
    {
        if (ids is null || ids.Count > 100 || ids.Any(x => x <= 0) || ids.Distinct().Count() != ids.Count) throw new ArgumentException("Invalid type identity page.");
        var captured = ids.ToArray(); if (captured.Length == 0) return Array.Empty<LookupEntry>();
        var result = await TypeLookups.ReadTypeNamesAsync(captured, ct).ConfigureAwait(false); ValidateTypeNames(result, captured.Length);
        if (result.Any(x => !captured.Contains(x.Id))) throw new InvalidDataException("Unexpected type identity."); return result;
    }, token);
    private ITypeLookupReader TypeLookups => lookups as ITypeLookupReader ?? throw new NotSupportedException("Type directory unavailable.");
    /// <summary>Publishes direct children and synonyms for one captured parent under a single dependency deadline.</summary>
    /// <remarks>Reads are sequential for adapters owning one connection; the caller sees both pages only after validation.
    /// This is an independently consistent directory observation, not a database transaction snapshot.</remarks>
    public Task<(LookupPage Children, LookupPage Similar, bool HasChildren)> TypeRelatedAsync(int id, PageRequest children, PageRequest similar, CancellationToken token) => Run("Catalog.TypeRelated", async ct =>
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        var child = await TypeLookups.ReadTypeLookupAsync(DocumentTypeLookupSection.Children, id, "", children, ct).ConfigureAwait(false);
        ValidateTypeNames(child.Items, children.Size);
        var synonyms = await TypeLookups.ReadTypeLookupAsync(DocumentTypeLookupSection.Similar, id, "", similar, ct).ConfigureAwait(false);
        ValidateTypeNames(synonyms.Items, similar.Size);
        bool hasChildren = await TypeLookups.HasTypeChildrenAsync(id, ct).ConfigureAwait(false); return (child, synonyms, hasChildren);
    }, token);
    /// <summary>Rejects malformed provider names before they can become a selectable UI identity.</summary>
    private static void ValidateTypeNames(IReadOnlyList<LookupEntry> items, int limit)
    { if (items.Count > limit || items.Select(x => x.Id).Distinct().Count() != items.Count || items.Any(x => x.Id <= 0 || string.IsNullOrEmpty(x.Caption))) throw new InvalidDataException("Invalid type directory page."); }
    /// <summary>Executes a separately confirmed immutable share request, never a work or ownership transfer.</summary>
    public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Run("Catalog.Share", ct =>
    {
        ValidateContext(request.Path, request.Preferences);
        if (request.RecipientId <= 0 || request.Path.TypeId is null || request.Path.PersonId is null && request.Preferences.CurrentOrganizationId is null)
            throw new ArgumentException("Выберите папку конкретного типа и лица и сотрудника-получателя.");
        return shares.ShareAsync(request, ct);
    }, token);
    private static void ValidateContext(CatalogPath path, CatalogPreferences preferences)
    { ArgumentNullException.ThrowIfNull(path); ArgumentNullException.ThrowIfNull(preferences); if (!preferences.Accepts(path)) throw new ArgumentException("Путь не соответствует текущей группировке каталога."); }
    private static void ValidatePage(CatalogDocumentPage result, PageRequest page)
    { if (result.Items.Count > page.Size || result.Items.Any(x => x.DocumentId <= 0) || result.Items.Select(x => x.DocumentId).Distinct().Count() != result.Items.Count) throw new InvalidDataException("Invalid catalog document page."); }
    /// <summary>Owns only the dependency deadline; caller lifetime and provider errors remain observable.</summary>
    private async Task<T> Run<T>(string operation, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        using var timer = new CancellationTokenSource(deadline); using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = Guid.NewGuid(), ["Operation"] = operation, ["Provider"] = reader.GetType().Name });
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; logger.LogInformation("Catalog operation started");
        try { linked.Token.ThrowIfCancellationRequested(); var result = await action(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { outcome = "TimedOut"; throw new TimeoutException("Catalog deadline exceeded."); }
        catch (Exception error) { logger.LogError(error, "Catalog operation failed: {ExceptionType}", error.GetType().Name); throw; }
        finally { logger.LogInformation("Catalog operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
