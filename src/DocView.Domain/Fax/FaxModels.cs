using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Legacy direction values, preserved independently of mail transport.</summary>
public enum FaxDirection
{
    /// <summary>Received fax (Direction=1).</summary>
    Incoming = 1,
    /// <summary>Sent fax (Direction=2).</summary>
    Outgoing = 2
}
/// <summary>Separate observed operator capabilities; an accessible file alone grants none.</summary>
public sealed record FaxRights(bool Read, bool EditIncoming, bool Save, bool MailResend, bool Send);
/// <summary>Lazy authorized fax row; raw server status is preserved rather than guessed into a transport enum.</summary>
/// <remarks>Status 0 is legacy successful transfer; MarkResend eligibility specifically requires -1.
/// Saved is actual fax-image association, not a mutable server column written by this client.</remarks>
public sealed record FaxSummary(int Id, int FolderId, FaxDirection Direction, short Status, bool Read,
    bool Spam, bool Saved, DateTimeOffset TransferEnded, string Description, string FileName,
    string Sender, string Recipient, Guid Version, FaxRights Rights)
{
    /// <summary>Legacy resend mark is conditional and must not be generalized to other status codes.</summary>
    public bool CanMarkResend => Direction == FaxDirection.Outgoing && Status == -1;
    /// <summary>Excludes names, descriptions and file labels from incidental logs.</summary>
    public override string ToString() => nameof(FaxSummary);
}
/// <summary>Captured operator folder/list intent, independent of active UI selection.</summary>
public sealed record FaxPageRequest(int ActorId, int FolderId, FaxDirection Direction, bool UnsavedOnly, int Offset = 0)
{
    /// <summary>Bounds the list and rejects unknown directions without touching server resources.</summary>
    public bool IsValid() => ActorId > 0 && FolderId > 0 && Enum.IsDefined(Direction) && Offset is >= 0 and <= 1000000;
}
/// <summary>At most 100 rows per page; late files remain visible as rows requiring later explicit locate.</summary>
public sealed record FaxPage(ImmutableArray<FaxSummary> Items, bool HasMore);
/// <summary>Explicit dedicated incoming-fax actions; notification processing performs none of them.</summary>
public enum FaxMutationKind
{
    /// <summary>Replaces Description for a captured incoming fax.</summary>
    Description,
    /// <summary>Sets Spam to the captured boolean, rather than toggling a later UI row.</summary>
    Spam,
    /// <summary>Sets read state only on the captured fax.</summary>
    Read
}
/// <summary>One captured mutation. Providers recheck current operator/row; no new server-owned fields are assigned.</summary>
public sealed record FaxMutation(Guid IntentId, int ActorId, int FaxId, Guid Version, FaxMutationKind Kind,
    string Description = "", bool Value = false);
/// <summary>Captured fax-server request. Real sender mapping is gated until its established contract is available.</summary>
public sealed record FaxSendRequest(Guid IntentId, int ActorId, int FaxId, Guid Version,
    string Recipient, string Number, string Subject)
{
    /// <summary>Validates bounded captures without normalizing a real telephone destination or sending a probe.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && FaxId > 0 && Version != Guid.Empty &&
        Recipient is { Length: > 0 and <= 512 } && Number is { Length: > 0 and <= 64 } && !Number.Any(char.IsControl) &&
        Subject is { Length: <= 998 };
    /// <summary>Keeps real telephone destinations out of incidental formatting.</summary>
    public override string ToString() => nameof(FaxSendRequest);
}
