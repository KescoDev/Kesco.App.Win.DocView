namespace DocView.Domain;

/// <summary>Authorized message scope used by the archive search, independently of transport or UI.</summary>
public enum MessageSearchScope
{
    /// <summary>Messages visible in the operator's incoming view.</summary>
    Incoming,
    /// <summary>Messages visible in the operator's outgoing view.</summary>
    Outgoing,
    /// <summary>Any authorized message with optional sender and recipient filters.</summary>
    FromTo
}

/// <summary>One message must satisfy every captured participant, date, text and reading filter.</summary>
/// <remarks>Used by B08 XML search. DIV-024 requires both participant lists on the same message.
/// Lists always use OR internally. Both Read and Unread intentionally produce no match, as in legacy.
/// Hierarchy filters retain the legacy current-principal hierarchy and explicit excluded employee.</remarks>
public sealed class MessageSearchCriterion : DocumentCriterion
{
    /// <summary>Incoming/outgoing are relative to the authorized executing operator; FromTo uses authorized general messages.</summary>
    public MessageSearchScope Scope { get; }
    /// <summary>Any listed sender may match; an empty list imposes no sender restriction.</summary>
    public IReadOnlyList<int> Senders { get; }
    /// <summary>Any listed recipient may match; an empty list imposes no recipient restriction.</summary>
    public IReadOnlyList<int> Recipients { get; }
    /// <summary>Optional sending-date interval. Missing-date matching is distinct from an omitted date condition.</summary>
    public DocumentDateCriterion? Date { get; }
    /// <summary>Original literal message text, with no title/number normalization.</summary>
    public string Text { get; }
    /// <summary>Contains rather than legacy prefix matching.</summary>
    public bool ContainsText { get; }
    /// <summary>Requires an existing read timestamp.</summary>
    public bool Read { get; }
    /// <summary>Requires an absent read timestamp.</summary>
    public bool Unread { get; }
    /// <summary>Requires a sender in the executing operator's managers view, excluding this employee.</summary>
    public int? ManagersExcluding { get; }
    /// <summary>Requires a sender in the executing operator's subordinates view, excluding this employee.</summary>
    public int? SubordinatesExcluding { get; }

    /// <summary>Captures bounded immutable inputs before asynchronous dispatch; providers retain authorization.</summary>
    public MessageSearchCriterion(MessageSearchScope scope, IReadOnlyList<int>? senders = null,
        IReadOnlyList<int>? recipients = null, DocumentDateCriterion? date = null, string text = "",
        bool containsText = false, bool read = false, bool unread = false,
        int? managersExcluding = null, int? subordinatesExcluding = null)
    {
        if (!Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(scope));
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 4000) throw new ArgumentException("Message search text exceeds capacity.", nameof(text));
        if (managersExcluding is <= 0 || subordinatesExcluding is <= 0) throw new ArgumentOutOfRangeException(nameof(managersExcluding));
        if (scope != MessageSearchScope.Incoming && (read || unread || managersExcluding.HasValue || subordinatesExcluding.HasValue))
            throw new ArgumentException("Reading and hierarchy filters require incoming scope.");
        Scope = scope;
        Senders = senders is { Count: > 0 } ? new DocumentIdsCriterion(senders).Ids : Array.Empty<int>();
        Recipients = recipients is { Count: > 0 } ? new DocumentIdsCriterion(recipients).Ids : Array.Empty<int>();
        Date = date; Text = text; ContainsText = containsText; Read = read; Unread = unread;
        ManagersExcluding = managersExcluding; SubordinatesExcluding = subordinatesExcluding;
    }
}
