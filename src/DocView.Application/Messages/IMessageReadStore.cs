using DocView.Domain;

namespace DocView.Application;

/// <summary>Граница полномочий и изменений отметок прочтения сообщений документа, отдельная от просмотра сообщений только для чтения.</summary>
/// <remarks>Implementations recheck grants and document access on every write. Caller awaits all tasks.
/// One transaction per employee/document tuple, no automatic retry; an exception may leave commit outcome unknown.</remarks>
public interface IMessageReadStore
{
    /// <summary>Фиксирует всех текущих собственных, общих и замещаемых сотрудников для одного выбора независимо от выбранного владельца дерева.</summary>
    Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken cancellationToken);
    /// <summary>Читает существующие настройки исполнителя, используя прежнее значение по умолчанию при отсутствии; начальное создание настроек выполняется отдельно.</summary>
    Task<MessageReadOptions> GetOptionsAsync(CancellationToken cancellationToken);
    /// <summary>Читает текущий диапазон и атомарно отмечает его. Null означает недоступность или отсутствие подходящих основных сообщений, без записи истории.</summary>
    Task<MessageReadReceipt?> MarkAsync(int employeeId, int documentId, bool read, CancellationToken cancellationToken);
    /// <summary>Повторяет зафиксированный полный диапазон и направление; false означает недоступность доступа или зафиксированной максимальной квитанции.</summary>
    Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken cancellationToken);
}
