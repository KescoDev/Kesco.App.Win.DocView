namespace DocView.Domain;

/// <summary>One visible message, with the receipt selected by the legacy visibility rules. Reading this model never marks a receipt.</summary>
public sealed record DocumentMessage(int Id, string Body, DateTime SentAt, int SenderId, string Sender, string Recipients, bool IsRead);

/// <summary>Bounded message page in descending sent-time/identity order. Null page from a provider means lost document access.</summary>
public sealed record MessagePage(IReadOnlyList<DocumentMessage> Items, bool HasMore);

/// <summary>Direct work memberships in one folder, excluding descendants. Unread counts documents, not messages.</summary>
public sealed record FolderCounter(WorkFolderKey Key, int Total, int Unread);
