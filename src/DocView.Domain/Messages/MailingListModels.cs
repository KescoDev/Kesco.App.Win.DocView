namespace DocView.Domain;

/// <summary>Идентификатор сотрудника и локализованное имя для получателей сообщений и редакторов рассылок.</summary>
public sealed record MessageEmployee(int Id, string Name);

/// <summary>Видимый список получателей; CanEdit отражает прежнюю возможность интерфейса владельца, перепроверяемую поставщиком записи.</summary>
public sealed record MailingListSummary(int Id, string Name, string Author, bool CanEdit, bool HasShares);

/// <summary>Зафиксированное содержимое видимого списка рассылки. Подробности общего доступа доступны только владельцу.</summary>
public sealed record MailingListDetails(MailingListSummary List, IReadOnlyList<MessageEmployee> Members, IReadOnlyList<MessageEmployee> SharedWith);

/// <summary>Ограниченная страница с признаком продолжения поставщика для управления списками и выбора сотрудников.</summary>
public sealed record SelectionPage<T>(IReadOnlyList<T> Items, bool HasMore);

/// <summary>Прежние инварианты имён и участников, общие для операций рассылок и редакторов.</summary>
public static class MailingListRules
{
    /// <summary>Сохраняет пробелы и повторные имена; старый редактор ограничивает длину, но не нормализует имена.</summary>
    public static void ValidateName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 100)
            throw new ArgumentException("Название должно содержать от 1 до 100 символов.", nameof(name));
    }

    /// <summary>Копирует и устраняет повторные идентификаторы сотрудников; пустой общий доступ отзывает разрешения, пустой список участников недопустим.</summary>
    public static int[] CaptureEmployees(IEnumerable<int> ids, bool allowEmpty)
    {
        int[] result = ids.Distinct().ToArray();
        if ((!allowEmpty && result.Length == 0) || result.Length > 10000 || result.Any(id => id <= 0))
            throw new ArgumentException("Некорректный список сотрудников.", nameof(ids));
        return result;
    }
}
