using System.Collections.Immutable;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Detached identity/role for one selected person; Locked protects derived or signed raw rows from the ordinary editor.</summary>
public sealed record DocumentPropertyPersonIdentity(int PersonId, byte Position, bool Locked);
/// <summary>One authorized directory display row; null caption/validity means unavailable directory data, never a guessed name.</summary>
public sealed record DocumentPropertyPersonDisplay(int PersonId, byte Position, bool Locked, string? Caption, bool? ValidAtDate);
/// <summary>Bounded people viewport; null at the read port means revoked document authority rather than an empty list.</summary>
public sealed record DocumentPropertyPersonPage(ImmutableArray<DocumentPropertyPersonDisplay> Items, bool HasMore);

/// <summary>Provider-neutral historical person-card display behind document and directory authorization.</summary>
public interface IDocumentPropertyPersonsReader
{
    /// <summary>Reads names/validity only for captured identities, ordering by position/name/ID without loading the full directory.</summary>
    Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int documentId, DateOnly? date,
        ImmutableArray<DocumentPropertyPersonIdentity> identities, PageRequest page, CancellationToken token);
}

/// <summary>Source GetDocPersons display workflow for the property editor's lazy selected-person list.</summary>
/// <remarks>The property owner captures original roles and current editable IDs before each read. No recent-use write or
/// role editing. Historical validity preserves From inclusive/To exclusive, nullable date means valid for visible people.
/// Names are directory-authorized and never logged. One 15-second deadline, caller cancellation, no UI/provider dependency.</remarks>
public sealed class DocumentPropertyPersonsService(IDocumentPropertyPersonsReader reader, ILogger<DocumentPropertyPersonsService> logger)
{
    /// <summary>Combines retained rows with the user's actual editable selection, then reads a bounded display viewport.</summary>
    public async Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, DocumentPropertySnapshot original,
        DocumentPropertyDraft draft, PageRequest page, CancellationToken token)
    {
        DocumentPropertyService.Validate(original, original.DocumentId);
        if (draft.EditablePersonIds.IsDefault || draft.EditablePersonIds.Length > 1024 || draft.EditablePersonIds.Any(x => x <= 0) ||
            draft.EditablePersonIds.Distinct().Count() != draft.EditablePersonIds.Length || page.Size > 100 || draft.Values.Date?.Year < 1753)
            throw new ArgumentException("Invalid property person viewport.");
        var retained = original.Persons.GroupBy(x => x.PersonId).Where(g => g.Any(x => x.Position != 0 || x.SignatureProtected))
            .Select(g => new DocumentPropertyPersonIdentity(g.Key, g.Min(x => x.Position), true)).ToDictionary(x => x.PersonId);
        foreach (int person in draft.EditablePersonIds) retained.TryAdd(person, new(person, 0, false));
        if (retained.Count > 1024) throw new ArgumentException("Property person viewport capacity exceeded.");
        var ids = retained.Values.OrderBy(x => x.PersonId).ToImmutableArray();
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(15));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); string outcome = "Failed"; var operationId = Guid.NewGuid();
        using var scope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = operationId,
            ["Operation"] = "Properties.Persons",
            ["DocumentId"] = original.DocumentId,
            ["Offset"] = page.Offset,
            ["Provider"] = reader.GetType().Name
        });
        logger.LogDebug("Property person display read started");
        try
        {
            var result = await reader.ReadAsync(context, original.DocumentId, draft.Values.Date, ids, page, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (result is not null && (result.Items.IsDefault || result.Items.Length > page.Size ||
                result.Items.Select(x => x.PersonId).Distinct().Count() != result.Items.Length || result.Items.Any(x =>
                    !retained.TryGetValue(x.PersonId, out var identity) || identity.Position != x.Position || identity.Locked != x.Locked ||
                    x.Caption?.Length > 500 || x.Caption is null && x.ValidAtDate is not null) || result.Items.IsEmpty && result.HasMore))
                throw new InvalidDataException("Invalid property person display page.");
            outcome = result is null ? "Unavailable" : "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { outcome = "TimedOut"; throw new DocumentPropertyException(operationId.ToString(), false); }
        catch (Exception error)
        {
            logger.LogWarning("Property person display failed: {ExceptionType}", error.GetType().Name);
            throw new DocumentPropertyException(operationId.ToString(), false);
        }
        finally { logger.LogInformation("Property person display ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }
}
