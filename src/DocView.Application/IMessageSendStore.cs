using DocView.Domain;

namespace DocView.Application;

/// <summary>Separates message/recipient-queue commit from the legacy nontransactional dispatch call.</summary>
/// <remarks>Each provider owns its connections/resources and current-principal authorization.
/// A committed queue receipt must survive dispatch failure. Neither operation may automatically retry.</remarks>
public interface IMessageSendStore
{
    /// <summary>Rechecks document/recipient access and commits one message with its queue rows; null means unavailable with no write.</summary>
    Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message, CancellationToken token);
    /// <summary>Applies outgoing rules and requests delivery for an already committed message; false means unavailable.</summary>
    /// <remarks>Delivery may be asynchronous. Failure/cancellation may leave partial dispatch effects; never create the message again implicitly.</remarks>
    Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token);
}

/// <summary>Safe provider failure for the composer; raw database messages, bodies and recipients must not escape.</summary>
public sealed class MessageSendException(string operationId) : Exception("Message send failed.")
{
    /// <summary>Non-sensitive correlation token for operational diagnosis.</summary>
    public string OperationId { get; } = operationId;
}
