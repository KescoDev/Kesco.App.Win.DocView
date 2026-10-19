using DocView.Domain;

namespace DocView.Application;

/// <summary>Authorization and mutation boundary for document message read marks; separate from read-only message browsing.</summary>
/// <remarks>Implementations recheck grants and document access on every write. Caller awaits all tasks.
/// One transaction per employee/document tuple, no automatic retry; an exception may leave commit outcome unknown.</remarks>
public interface IMessageReadStore
{
    /// <summary>Captures all current own/common/substituted employees for one selection action, independent of selected tree owner.</summary>
    Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken cancellationToken);
    /// <summary>Reads existing actor settings, using the legacy default when absent; startup settings creation belongs to B19.</summary>
    Task<MessageReadOptions> GetOptionsAsync(CancellationToken cancellationToken);
    /// <summary>Reads the current range and marks it atomically. Null means unavailable or no matching main messages, with no history entry.</summary>
    Task<MessageReadReceipt?> MarkAsync(int employeeId, int documentId, bool read, CancellationToken cancellationToken);
    /// <summary>Replays the captured whole range and direction; false means access or the captured maximum receipt is no longer available.</summary>
    Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken cancellationToken);
}
