using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Business direction selected in the legacy new-form type chooser, independent of link direction.</summary>
public enum ElectronicFormDirection
{
    /// <summary>The type/current-person context does not require incoming/outgoing classification.</summary>
    None,
    /// <summary>The current person receives the document.</summary>
    Incoming,
    /// <summary>The current person issues the document.</summary>
    Outgoing
}

/// <summary>Authorized named form type; the server application owns its fields and persistence.</summary>
public sealed record ElectronicFormType(int TypeId, string Caption, string UrlTemplate, bool RequiresDirection, int ActorId);

/// <summary>One bounded page of form types; null from the port means login/current-person authority is unavailable.</summary>
public sealed record ElectronicFormTypePage(IReadOnlyList<ElectronicFormType> Items, bool HasMore);

/// <summary>Visible service contract eligible for the captured source document, never an arbitrary type or URL identity.</summary>
public sealed record ElectronicFormContract(int DocumentId, string Caption);

/// <summary>One visible contract page and the configured child editor template (URLs code 14).</summary>
public sealed record ElectronicFormContractPage(IReadOnlyList<ElectronicFormContract> Items, bool HasMore, string UrlTemplate);

/// <summary>Read-only directory/server handoff port for B11; no new document or placeholder form is inserted.</summary>
/// <remarks>Providers enforce login, form-type eligibility, current-person existence and exact source context.
/// All pages are bounded in SQL before materialization. Child contracts must be visible and connected to the
/// source through the legacy auto-payment basis type predicate. Caller owns cancellation and returned tasks.</remarks>
public interface IElectronicFormCreationReader
{
    /// <summary>Reads named types with НаличиеФормы&gt;0, by caption/ID, for the currently authorized creation context.</summary>
    Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token);
    /// <summary>Rechecks one selected eligible type and current person, independent of any old chooser page.</summary>
    Task<ElectronicFormType?> ReadTypeAsync(int typeId, int? currentPersonId, CancellationToken token);
    /// <summary>Returns null when the exact source document is unavailable; hidden contracts never become choices.</summary>
    Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token);
    /// <summary>Rechecks one chosen contract's current authorized relationship before opening the child editor.</summary>
    Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int documentId, int contractId, CancellationToken token);
}

/// <summary>Immutable new-type navigation; no fabricated existing-document identity is included.</summary>
public sealed record NewElectronicFormNavigation(ElectronicFormType Type, int? CurrentPersonId,
    ElectronicFormDirection Direction, bool IsMainWindow, IReadOnlySet<string> AllowedOrigins);

/// <summary>Immutable child-editor navigation under independently rechecked source/contract identities.</summary>
public sealed record ChildElectronicFormNavigation(int DocumentId, int ContractId, string UrlTemplate, IReadOnlySet<string> AllowedOrigins);

/// <summary>Pure HTTP(S) URI construction, implemented outside Application; no navigation or persistence side effects.</summary>
public interface IElectronicFormCreationPolicy
{
    /// <summary>Builds currentperson/docDir/docview parameters without inventing a document ID.</summary>
    Uri Resolve(NewElectronicFormNavigation navigation);
    /// <summary>Sets exact separate docid/contractid parameters; excludes legacy ambiguous id replacements.</summary>
    Uri Resolve(ChildElectronicFormNavigation navigation);
}

/// <summary>Client handoff outcome; a launched editor is not a confirmed database mutation.</summary>
public enum ElectronicFormCreationAction
{
    /// <summary>Current metadata authorizes navigation to the configured server editor, without claiming persistence.</summary>
    LaunchEditor,
    /// <summary>Multiple contracts require an explicit user choice.</summary>
    ChooseContract,
    /// <summary>Creation/source authority is unavailable.</summary>
    Denied,
    /// <summary>The source or chosen relationship changed; no stale editor is launched.</summary>
    Conflict,
    /// <summary>No visible eligible service contract is linked to the source.</summary>
    NoContract
}

/// <summary>Frozen handoff or explicit chooser data, with no fake save receipt.</summary>
public sealed record ElectronicFormCreationPlan(ElectronicFormCreationAction Action, Uri? Address = null,
    ElectronicFormContractPage? Contracts = null, int? ContractId = null);

/// <summary>B11 On_AddDocData and child-form preparation; actual new-document saving belongs to the B13 server contract.</summary>
/// <remarks>Finite 15-second read operations, no UI context, no writes/retries, structured IDs/timing without URI or
/// personal text. New-type and child requests remain distinct. Multiple service contracts require explicit selection
/// (DIV-079). Rechecks narrow stale-launch races; the external editor must independently reauthorize at save time.
/// Production editor URLs remain a deferred integration gate and cannot be replaced with fabricated local forms.</remarks>
public sealed class ElectronicFormCreationService(IElectronicFormCreationReader reader, DocumentPropertyService properties,
    IElectronicFormCreationPolicy policy, ILogger<ElectronicFormCreationService> logger)
{
    /// <summary>Loads a visible chooser page without opening the editor or writing recent-use settings.</summary>
    public Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token) =>
        Run("EForm.Types", null, async ct =>
        {
            Person(currentPersonId); Page(page); var result = await reader.ReadTypesAsync(currentPersonId, page, ct).ConfigureAwait(false);
            if (result is not null)
            {
                if (result.Items.Count > page.Size || result.Items.Select(x => x.TypeId).Distinct().Count() != result.Items.Count ||
                    result.HasMore && result.Items.Count == 0) throw new InvalidDataException("Invalid form type page.");
                foreach (var item in result.Items) Type(item);
            }
            return result;
        }, token);

    /// <summary>Reauthorizes the selected form type; does not fabricate DocumentId=0 or mark opening as saving.</summary>
    public Task<ElectronicFormCreationPlan> PrepareNewAsync(int typeId, int? currentPersonId, ElectronicFormDirection direction,
        bool mainWindow, IReadOnlySet<string> origins, CancellationToken token) => Run<ElectronicFormCreationPlan>("EForm.NewEditor", null, async ct =>
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId); Person(currentPersonId);
            if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
            var type = await reader.ReadTypeAsync(typeId, currentPersonId, ct).ConfigureAwait(false);
            if (type is null) return new(ElectronicFormCreationAction.Denied); Type(type);
            if (type.TypeId != typeId) throw new InvalidDataException("Wrong form type identity.");
            if ((type.RequiresDirection || currentPersonId is not null) && direction == ElectronicFormDirection.None)
                throw new DocumentContentException("Выберите входящий или исходящий документ.");
            var address = policy.Resolve(new NewElectronicFormNavigation(type, currentPersonId, direction, mainWindow, origins));
            var current = await reader.ReadTypeAsync(typeId, currentPersonId, ct).ConfigureAwait(false);
            if (current is null) return new(ElectronicFormCreationAction.Denied);
            if (type != current) return new(ElectronicFormCreationAction.Conflict);
            return new(ElectronicFormCreationAction.LaunchEditor, address);
        }, token);

    /// <summary>Loads only visible service contracts for a still-authorized source; owner supplies the next viewport page.</summary>
    public Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page,
        CancellationToken token) => Run("EForm.Contracts", documentId, async ct =>
        {
            Page(page); var original = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (original is null || original.AllowedFields != DocumentPropertyFields.All) return null;
            var result = await reader.ReadContractsAsync(context, documentId, page, ct).ConfigureAwait(false);
            if (result is not null) Contracts(result, page.Size); return result;
        }, token);

    /// <summary>Chooses a sole contract or requests explicit selection, then rechecks exact source/contract before URI handoff.</summary>
    public Task<ElectronicFormCreationPlan> PrepareChildAsync(DocumentReadContext context, int documentId, int? contractId,
        IReadOnlySet<string> origins, CancellationToken token) => Run<ElectronicFormCreationPlan>("EForm.ChildEditor", documentId, async ct =>
        {
            if (contractId is <= 0) throw new ArgumentOutOfRangeException(nameof(contractId));
            var original = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (original is null || original.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormCreationAction.Denied);
            var page = await reader.ReadContractsAsync(context, documentId, new(0, 100), ct).ConfigureAwait(false);
            if (page is null) return new(ElectronicFormCreationAction.Denied); Contracts(page, 100);
            if (contractId is null)
            {
                if (page.Items.Count == 0) return new(ElectronicFormCreationAction.NoContract);
                if (page.Items.Count != 1 || page.HasMore) return new(ElectronicFormCreationAction.ChooseContract, Contracts: page);
                contractId = page.Items[0].DocumentId;
            }
            var chosen = await reader.ReadContractAsync(context, documentId, contractId.Value, ct).ConfigureAwait(false);
            if (chosen is null) return new(ElectronicFormCreationAction.Conflict);
            Contract(chosen); if (chosen.DocumentId != contractId) throw new InvalidDataException("Wrong contract identity.");
            var address = policy.Resolve(new ChildElectronicFormNavigation(documentId, chosen.DocumentId, page.UrlTemplate, origins));
            var current = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (current is null || current.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormCreationAction.Denied);
            if (!original.HasSameRevision(current)) return new(ElectronicFormCreationAction.Conflict);
            if (await reader.ReadContractAsync(context, documentId, chosen.DocumentId, ct).ConfigureAwait(false) is null)
                return new(ElectronicFormCreationAction.Conflict);
            return new(ElectronicFormCreationAction.LaunchEditor, address, ContractId: chosen.DocumentId);
        }, token);

    private static void Person(int? personId) { if (personId is <= 0) throw new ArgumentOutOfRangeException(nameof(personId)); }
    private static void Page(PageRequest page) { if (page.Size > 100) throw new ArgumentOutOfRangeException(nameof(page)); }
    private static void Type(ElectronicFormType type)
    {
        if (type.TypeId <= 0 || type.ActorId <= 0 || type.Caption is null || type.Caption.Length > 512 ||
            type.UrlTemplate is null || type.UrlTemplate.Length > 2048) throw new InvalidDataException("Invalid form type.");
    }
    private static void Contract(ElectronicFormContract item)
    { if (item.DocumentId <= 0 || item.Caption is null || item.Caption.Length > 512) throw new InvalidDataException("Invalid contract."); }
    private static void Contracts(ElectronicFormContractPage page, int size)
    {
        if (page.Items.Count > size || page.Items.Select(x => x.DocumentId).Distinct().Count() != page.Items.Count ||
            page.HasMore && page.Items.Count == 0 || page.UrlTemplate is null || page.UrlTemplate.Length > 2048)
            throw new InvalidDataException("Invalid contract page.");
        foreach (var item in page.Items) Contract(item);
    }
    private async Task<T> Run<T>(string operation, int? documentId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        if (documentId is <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(15));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentId"] = documentId,
            ["Provider"] = reader.GetType().Name
        });
        logger.LogInformation("Electronic form handoff started");
        try
        {
            var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = result is ElectronicFormCreationPlan plan ? plan.Action.ToString() : result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentContentException("Время подготовки электронной формы истекло."); }
        catch (DocumentContentException) { outcome = "UnavailableConfiguration"; throw; }
        catch (Exception error)
        {
            logger.LogWarning("Electronic form handoff failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось подготовить электронную форму.");
        }
        finally { logger.LogInformation("Electronic form handoff ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
