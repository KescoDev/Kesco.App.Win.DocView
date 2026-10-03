using DocView.Domain;

namespace DocView.Application;

/// <summary>Separates message/recipient-queue commit from the legacy nontransactional dispatch call.</summary>
/// <remarks>Each provider owns its connections/resources and current-principal authorization.
/// A committed queue receipt must survive dispatch failure. Neither operation may automatically retry.</remarks>
public interface IMessageSendStore
{
    /// <summary>Rechecks document access and existence of every selected recipient inside the transaction before any insert (DIV-003); null means unavailable with no write.</summary>
    Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message, CancellationToken token);
    /// <summary>Applies outgoing rules and requests delivery for an already committed message; false means unavailable.</summary>
    /// <remarks>Delivery may be asynchronous. Failure/cancellation may leave partial dispatch effects; never create the message again implicitly.</remarks>
    Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token);
}

/// <summary>Dispatch adapter for a committed message; production launch and explicit stand emulation have separate implementations.</summary>
public interface IMessageDispatcher
{
    /// <summary>Applies outgoing rules and starts delivery; failure can leave partial effects and must never be retried implicitly.</summary>
    Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token);
}

/// <summary>Authorized compose context: the real operator and initial unchecked document subscribers.</summary>
public sealed record MessageComposeContext(int CurrentEmployeeId,IReadOnlyList<MessageEmployee> Subscribers)
{
    /// <summary>Legacy read-only preference for single-document Send (without removal); missing settings default to true.</summary>
    public bool GoToNext {get;init;}=true;
}

/// <summary>Read-only composer initialization; no message mark or write is hidden in this lookup.</summary>
public interface IMessageComposeReader
{
    /// <summary>Rechecks all selected documents and returns at most 10000 distinct subscribers; null denotes unavailable documents/operator.</summary>
    Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents,CancellationToken token);
}

/// <summary>Safe provider failure for the composer; raw database messages, bodies and recipients must not escape.</summary>
public sealed class MessageSendException(string operationId) : Exception("Message send failed.")
{
    /// <summary>Non-sensitive correlation token for operational diagnosis.</summary>
    public string OperationId { get; } = operationId;
}
