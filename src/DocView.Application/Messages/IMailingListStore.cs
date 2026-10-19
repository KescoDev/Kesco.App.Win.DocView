using DocView.Domain;

namespace DocView.Application;

/// <summary>Независимый от БД интерфейс управления списками и выбора сотрудников. Реализуется SQL и явными имитирующими адаптерами.</summary>
/// <remarks>Providers recheck current identity/access on every call. Each write owns one transaction;
/// positive IDs/true are committed confirmations, null/false means unavailable. No automatic retries.
/// Returned data is materialized and resource-free; adapters own connections and propagate cancellation.</remarks>
public interface IMailingListStore
{
    /// <summary>Перечисляет видимые собственные, замещаемые и общие списки в постоянном порядке имени и автора с одной дополнительной строкой для проверки продолжения.</summary>
    Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page, bool sortByAuthor, CancellationToken token);
    /// <summary>Читает ещё видимый список и его участников; не более 10000 участников и разрешений, иначе явная ошибка.</summary>
    Task<MailingListDetails?> GetAsync(int id, CancellationToken token);
    /// <summary>Ищет допустимых сотрудников по прежнему сопоставлению имени и логина. Пустой ввод явно открывает ограниченную страницу.</summary>
    Task<SelectionPage<MessageEmployee>> SearchEmployeesAsync(string query, PageRequest page, CancellationToken token);
    /// <summary>Создаёт собственный список либо атомарно заменяет имя и участников существующего собственного списка, сохраняя общий доступ.</summary>
    Task<int?> SaveAsync(int? id, string name, IReadOnlyList<int> members, CancellationToken token);
    /// <summary>Атомарно заменяет разрешения общего доступа собственного списка, сохраняя имя и участников.</summary>
    Task<bool> ShareAsync(int id, IReadOnlyList<int> employees, CancellationToken token);
    /// <summary>Удаляет собственный список, строки участников и общего доступа; вызывающая сторона предварительно получает явное подтверждение пользователя.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken token);
}
