using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Existing-document AddEForm action: select present data, launch its authorized server editor, or report unavailable authority.</summary>
public enum ElectronicFormEditorAction
{
    /// <summary>The form already exists; source behavior selects the electronic variant rather than creating another form.</summary>
    SelectExisting,
    /// <summary>No data exists; the allowed external server editor owns actual validation/persistence.</summary>
    LaunchEditor,
    /// <summary>Captured read/write authority is unavailable.</summary>
    Denied,
    /// <summary>Independent property/form reads disagreed; no stale editor is launched.</summary>
    Conflict
}

/// <summary>Frozen client-side editor handoff; an address/navigation completion is never evidence of saved electronic data.</summary>
public sealed record ElectronicFormEditorPlan(ElectronicFormEditorAction Action, ElectronicFormMetadata? Metadata = null,
    Uri? Address = null);

/// <summary>B11 existing-document AddEForm entry point replacing external IE launching with the configured browser adapter.</summary>
/// <remarks>Source DocControl.CreateEForm(false, ID) selects existing data or opens type URL/settings fallback with id.
/// DocDataDALC has no client form-save method: the external web application owns fields, transactions and validation.
/// This service performs no fabricated data INSERT/HTML persistence. Each prepare/observe rechecks document origin;
/// empty/unsafe URL configuration stays a capability error. New-type/child-form creation belongs to the separate B13
/// creation context and must not invent an existing document. Finite read deadline, cancellation, structured timing;
/// URI/page contents are never logged. Production server forms remain deferred integration gates.</remarks>
public sealed class ElectronicFormEditorService(DocumentPropertyService properties, IElectronicFormReader forms,
    IElectronicFormNavigationPolicy policy, ILogger<ElectronicFormEditorService> logger, IWebFormAddressReader? databaseAddresses = null)
{
    /// <summary>Resolves the actual existing-form selection or allowed server-editor URL without creating data.</summary>
    public Task<ElectronicFormEditorPlan> PrepareAsync(DocumentReadContext context, int documentId, bool mainWindow,
        bool showWebPanel, Guid subscription, Uri? fallback, IReadOnlySet<string> origins, CancellationToken token) =>
        Run<ElectronicFormEditorPlan>("EForm.PrepareEditor", documentId, async ct =>
        {
            var original = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            var metadata = await forms.ReadFormAsync(context, documentId, ct).ConfigureAwait(false);
            if (original is null || metadata is null) return new(ElectronicFormEditorAction.Denied);
            Validate(metadata, documentId);
            if (metadata.TypeId != original.Values.TypeId || metadata.HasElectronicData != original.HasElectronicData)
                return new(ElectronicFormEditorAction.Conflict);
            if (metadata.HasElectronicData) return new(ElectronicFormEditorAction.SelectExisting, metadata);
            if (original.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormEditorAction.Denied);
            if (string.IsNullOrWhiteSpace(metadata.UrlTemplate) && databaseAddresses is not null)
                fallback = await databaseAddresses.ReadAsync(WebFormAddressKind.ElectronicForm, ct).ConfigureAwait(false);
            var address = policy.Resolve(new(metadata, subscription, mainWindow, showWebPanel, fallback, origins));
            var current = await properties.ReadAsync(context, documentId, ct).ConfigureAwait(false);
            if (current is null || current.AllowedFields != DocumentPropertyFields.All) return new(ElectronicFormEditorAction.Denied);
            if (!original.HasSameRevision(current)) return new(ElectronicFormEditorAction.Conflict);
            return new(ElectronicFormEditorAction.LaunchEditor, metadata, address);
        }, token);

    /// <summary>Rechecks persisted data after an editor/notification event; a page-loaded event alone cannot produce success.</summary>
    /// <remarks>Existing document ID is fixed by the opener, never read from arbitrary navigation query text. Null means
    /// revocation; HasElectronicData=false means the server has not persisted a form. Caller refreshes its ordinary content
    /// workflow; no guessed history entry or work membership is created by this read.</remarks>
    public Task<ElectronicFormMetadata?> ObserveSavedAsync(DocumentReadContext context, int documentId, CancellationToken token) =>
        Run("EForm.ObserveSaved", documentId, async ct =>
        {
            var metadata = await forms.ReadFormAsync(context, documentId, ct).ConfigureAwait(false);
            if (metadata is not null) Validate(metadata, documentId); return metadata;
        }, token);

    private static void Validate(ElectronicFormMetadata metadata, int documentId)
    {
        if (metadata.DocumentId != documentId || metadata.TypeId <= 0 || metadata.UrlTemplate is null || metadata.UrlTemplate.Length > 2048)
            throw new InvalidDataException("Invalid electronic editor metadata.");
    }
    private async Task<T> Run<T>(string operation, int documentId, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(15));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = operation,
            ["DocumentId"] = documentId,
            ["Provider"] = forms.GetType().Name
        });
        logger.LogInformation("Electronic editor operation started");
        try
        {
            var result = await action(linked.Token).ConfigureAwait(false); linked.Token.ThrowIfCancellationRequested();
            outcome = result is ElectronicFormEditorPlan plan ? plan.Action.ToString() : result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentContentException("Время получения электронной формы истекло."); }
        catch (DocumentContentException) { outcome = "UnavailableConfiguration"; throw; }
        catch (Exception error)
        {
            logger.LogWarning("Electronic editor operation failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentContentException("Не удалось получить электронную форму.");
        }
        finally { logger.LogInformation("Electronic editor operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
