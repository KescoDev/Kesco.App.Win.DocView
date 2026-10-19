namespace DocView.Domain;

/// <summary>Одно видимое сообщение с квитанцией по прежним правилам видимости. Чтение модели не отмечает квитанцию.</summary>
public sealed record DocumentMessage(int Id, string Body, DateTime SentAt, int SenderId, string Sender, string Recipients, bool IsRead);

/// <summary>Ограниченная страница сообщений по убыванию времени отправки и идентификатора. Null от поставщика означает потерю доступа к документу.</summary>
public sealed record MessagePage(IReadOnlyList<DocumentMessage> Items, bool HasMore);

/// <summary>Непосредственные рабочие принадлежности одной папки без потомков. Непрочитанное считается по документам, а не сообщениям.</summary>
public sealed record FolderCounter(WorkFolderKey Key, int Total, int Unread);
