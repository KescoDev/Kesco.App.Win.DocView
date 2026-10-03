namespace DocView.Domain;

/// <summary>Confirmed legacy read/unread tuple. Min/Max retain the original range even when initial unread changes only Max.</summary>
public sealed record MessageReadReceipt(int EmployeeId, int DocumentId, int MinMessageId, int MaxMessageId, bool WasRead);

/// <summary>Current actor's automatic-reading delay. Nonpositive disables; no UI or clock dependency belongs in Domain.</summary>
public sealed record MessageReadOptions(int DelayMilliseconds = 5000);
