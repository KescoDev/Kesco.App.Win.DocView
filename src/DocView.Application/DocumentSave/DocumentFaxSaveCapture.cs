using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Read-only acquisition row/defaults used before opening the common fax save review.</summary>
/// <remarks>Adapters bind actual origin/actor/fax rows; this model grants no file lease, source deletion,
/// archive image identity or dispatch permission. Sender address/names are private draft/display data,
/// never generic journal or logging fields. Transfer date differs from user document date.</remarks>
public sealed record DocumentFaxSaveFacts(DocumentReadContext Origin, int ActorId, DocumentSaveFax Fax, int FolderId,
    DateTime? TransferEndedAt, int? AssociatedImageId, string SenderAddress,
    int SenderPersonId, string SenderName, int RecipientPersonId, string RecipientName)
{
    /// <summary>Optional original fax-view basename for native held-file capture/change detection; never diagnostics.</summary>
    public string SourceFileName { get; init; } = "";
    /// <summary>Rejects malformed actual observations without inventing sender/default/date values.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Origin); ArgumentNullException.ThrowIfNull(Fax);
        if (ActorId <= 0 || Fax.FaxId <= 0 || FolderId <= 0 || AssociatedImageId is <= 0 ||
            SenderPersonId < 0 || RecipientPersonId < 0 || SenderAddress is null || SenderAddress.Length > 4096 ||
            SenderName is null || SenderName.Length > 1024 || RecipientName is null || RecipientName.Length > 1024 ||
            SenderAddress.Contains('\0') || SenderName.Contains('\0') || RecipientName.Contains('\0') ||
            SourceFileName is null || SourceFileName.Length > 2048 || SourceFileName.Contains('\0') ||
            !HasMatchingOrigin(Origin, ActorId, Fax))
            throw new ArgumentException("Invalid fax acquisition facts.");
    }

    /// <summary>Checks acquisition namespace bindings without treating them as provider authorization.</summary>
    internal static bool HasMatchingOrigin(DocumentReadContext origin, int actorId, DocumentSaveFax fax) => origin switch
    {
        SimulatorDocumentContext context => context.ActorId == actorId && context.CatalogId != Guid.Empty,
        FaxAcquisitionContext context => context.ActorId == actorId && context.FaxId == fax.FaxId && context.Incoming == fax.Incoming,
        _ => false
    };
    /// <summary>Prevents address/name data from entering incidental diagnostic formatting.</summary>
    public override string ToString() => nameof(DocumentFaxSaveFacts);
}

/// <summary>Database-neutral fax-row/default reader; production uses the original read-only view/contact query matrix.</summary>
/// <remarks>Used by DocumentFaxSaveCaptureService before source preparation/requisites review. A stand adapter
/// must read explicitly registered private acquisition facts, not grant permission by integer coincidence.
/// Caller owns the awaited task; adapters must propagate cancellation and bound actual dependency calls.
/// An absent row returns null. Returned facts carry no source file path or prepared-content authority.</remarks>
public interface IDocumentFaxSaveFactsReader
{
    /// <summary>Reads the exact captured fax/context and existing sender/recipient defaults without any registration/status write.</summary>
    Task<DocumentFaxSaveFacts?> ReadAsync(DocumentReadContext origin, int actorId, DocumentSaveFax fax, CancellationToken token);
}

/// <summary>Captured unsaved acquisition defaults; common review remains editable and must separately authorize its source/output.</summary>
public sealed record DocumentFaxSaveCapture(Guid CaptureId, DocumentFaxSaveFacts Facts)
{
    /// <summary>Excludes private draft fields from incidental formatting.</summary>
    public override string ToString() => nameof(DocumentFaxSaveCapture);
}

/// <summary>Asynchronous original fax-save entry validation before any file preparation or archive command.</summary>
/// <remarks>Presentation/acquisition composition calls with captured origin/actor/identity. One read has a
/// two-minute deadline and observed timing/errors; no Dispatcher, source open, new image, association or
/// default current-date substitution. Downstream save must recheck association before dispatch/finalization.
/// Production/stand adapters separately own their authorization and numeric namespace contracts.</remarks>
public sealed class DocumentFaxSaveCaptureService(IDocumentFaxSaveFactsReader reader, ILogger<DocumentFaxSaveCaptureService> logger)
{
    private readonly IDocumentFaxSaveFactsReader source = reader ?? throw new ArgumentNullException(nameof(reader));
    private readonly ILogger diagnostics = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>Captures original sender/recipient defaults and actual transfer date only for an existing unassociated fax.</summary>
    public async Task<DocumentFaxSaveCapture> CaptureAsync(DocumentReadContext origin, int actorId, DocumentSaveFax fax, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(fax);
        if (actorId <= 0 || fax.FaxId <= 0 || !DocumentFaxSaveFacts.HasMatchingOrigin(origin, actorId, fax))
            throw new ArgumentException("An actual acquisition origin and actor are required.");
        Guid operation = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed";
        using var correlation = DiagnosticOperationScope.Begin(diagnostics, operation);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try
        {
            try { diagnostics.LogDebug("Fax save capture started for {OperationId}", operation); } catch { }
            var facts = await source.ReadAsync(origin, actorId, fax, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (facts is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            facts.Validate();
            if (facts.Origin != origin || facts.ActorId != actorId || facts.Fax != fax)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (facts.AssociatedImageId is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (facts.TransferEndedAt is null || facts.TransferEndedAt == DateTime.MinValue)
                throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            outcome = "Captured"; return new(operation, facts);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { outcome = "TimedOut"; throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
        catch (DocumentSaveOperationException error) { outcome = error.Issue.ToString(); throw; }
        catch (Exception error)
        {
            try { diagnostics.LogError(error, "Fax save capture failed for {OperationId} with {ExceptionType}", operation, error.GetType().Name); } catch { }
            throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed);
        }
        finally
        {
            try { diagnostics.LogInformation("Fax save capture ended for {OperationId} with {Outcome} in {ElapsedMs} ms", operation, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
