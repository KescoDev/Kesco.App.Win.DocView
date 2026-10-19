using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Immutable source/actor/documents; a non-Work origin never acquires fabricated Work membership.</summary>
public sealed record CapturedMessageDocumentSelection
{
    /// <summary>Original source authorization context, independent of subsequent navigation.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Authenticated real sender; acting-for never replaces this identity.</summary>
    public int ActorId { get; }
    /// <summary>Original substituted Work owner, otherwise the real operator.</summary>
    public int ActingForEmployeeId => Context is WorkDocumentContext work ? work.Folder.EmployeeId : ActorId;
    /// <summary>Captured ordered identities, limited by the original100-document contract.</summary>
    public ImmutableArray<int> DocumentIds { get; }
    /// <summary>Only an explicitly manageable Work selection permits the original SendAndDel workflow.</summary>
    public WorkFolderKey? RemovalSource { get; }
    /// <summary>Validates/captures metadata only; no authority or effects are inferred from a DTO.</summary>
    public CapturedMessageDocumentSelection(DocumentReadContext context, int actorId, IEnumerable<int> documentIds, bool canRemoveWork = false)
    {
        ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        if (!Supports(context)) throw new ArgumentException("Unsupported message source.", nameof(context));
        var ids = documentIds.ToImmutableArray();
        if (ids.Length is 0 or > 100 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid message selection.", nameof(documentIds));
        if (canRemoveWork && context is not WorkDocumentContext) throw new ArgumentException("Work removal requires its actual source.", nameof(canRemoveWork));
        Context = context; ActorId = actorId; DocumentIds = ids;
        RemovalSource = canRemoveWork ? ((WorkDocumentContext)context).Folder : null;
    }
    /// <summary>Source-valid database contexts only; files/mail/fax rows never masquerade as archive documents.</summary>
    public static bool Supports(DocumentReadContext? context) => context is WorkDocumentContext or CatalogDocumentContext or DocumentNodeContext or SearchResultsContext or SharedDocumentContext;
    /// <inheritdoc />
    public override string ToString() => nameof(CapturedMessageDocumentSelection);
}
