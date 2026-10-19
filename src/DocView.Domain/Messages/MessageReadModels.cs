namespace DocView.Domain;

/// <summary>Подтверждённое прежнее сочетание прочтения или непрочтения. Min и Max сохраняют исходный диапазон, даже если начальное непрочтение меняет только Max.</summary>
public sealed record MessageReadReceipt(int EmployeeId, int DocumentId, int MinMessageId, int MaxMessageId, bool WasRead);

/// <summary>Задержка автоматического прочтения текущего исполнителя. Неположительное значение отключает; зависимости от интерфейса и часов не относятся к Domain.</summary>
public sealed record MessageReadOptions(int DelayMilliseconds = 5000);
