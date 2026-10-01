using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One authorized synthetic message; tests supply visibility independently for incoming/outgoing/general views.</summary>
/// <remarks>Owned immutable metadata, without transport or persistence side effects. Text is fixture content,
/// never operational logging. Hierarchy membership is supplied explicitly rather than inferred from IDs.</remarks>
public sealed record SimulatedSearchMessage(int DocumentId, int Sender, int Recipient, DateTime? Sent,
    DateTime? Read, string Text, bool IncomingVisible = false, bool OutgoingVisible = false,
    bool GeneralVisible = true, bool SenderIsManager = false, bool SenderIsSubordinate = false)
{
    /// <summary>Emulates same-message filtering; database authorization and collation remain outside this simulator.</summary>
    internal bool Matches(MessageSearchCriterion criterion) =>
        (criterion.Scope switch { MessageSearchScope.Incoming => IncomingVisible,
            MessageSearchScope.Outgoing => OutgoingVisible, _ => GeneralVisible }) &&
        (criterion.Senders.Count == 0 || criterion.Senders.Contains(Sender)) &&
        (criterion.Recipients.Count == 0 || criterion.Recipients.Contains(Recipient)) &&
        (criterion.Date is null || (criterion.Date.Missing ? Sent is null : Sent.HasValue &&
            (criterion.Date.From is null || Sent >= criterion.Date.From) && (criterion.Date.Until is null || Sent < criterion.Date.Until))) &&
        (criterion.Text.Length == 0 || (criterion.ContainsText ? Text.Contains(criterion.Text, StringComparison.OrdinalIgnoreCase)
            : Text.StartsWith(criterion.Text, StringComparison.OrdinalIgnoreCase))) &&
        (!criterion.Read || Read.HasValue) && (!criterion.Unread || !Read.HasValue) &&
        (criterion.ManagersExcluding is null || SenderIsManager && Sender != criterion.ManagersExcluding) &&
        (criterion.SubordinatesExcluding is null || SenderIsSubordinate && Sender != criterion.SubordinatesExcluding);
}
