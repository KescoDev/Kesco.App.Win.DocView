namespace DocView.Domain;

/// <summary>Зарегистрированные каналы распространения изображения; несколько вариантов означают любой выбранный канал.</summary>
[Flags]
public enum ImageDistributionChannel
{
    /// <summary>Зарегистрированная исходящая почта изображения.</summary>
    Email = 1,
    /// <summary>Зарегистрированное сохранение изображения в файл.</summary>
    Download = 2,
    /// <summary>Зарегистрированная печать изображения.</summary>
    Print = 4,
    /// <summary>Успешный исходящий факс; электронная почта исключена.</summary>
    Fax = 8,
    /// <summary>Совпадение с любым поддерживаемым каналом распространения.</summary>
    All = Email | Download | Print | Fax
}

/// <summary>Наличие или отсутствие разрешённого изображения с подходящими событиями распространения.</summary>
/// <remarks>All employee matches, when requested, must occur for the same image and same channel;
/// independent events may satisfy different employees. Negation applies to the whole positive predicate.
/// DIV-010 excludes email from the fax channel and uses identical filters under negation.</remarks>
public sealed class ImageDistributionCriterion : DocumentCriterion
{
    /// <summary>Хотя бы один выбранный канал должен удовлетворять всем подфильтрам.</summary>
    public ImageDistributionChannel Channels { get; }
    /// <summary>Обратить полное положительное условие наличия с сохранением тех же подфильтров.</summary>
    public bool Negated { get; }
    /// <summary>Зафиксированные идентификаторы исполнителей; пустой набор не ограничивает сотрудников.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Требовать подходящие события каждого перечисленного сотрудника в одном изображении и канале.</summary>
    public bool EveryEmployee { get; }
    /// <summary>Включительная нижняя граница даты события; отсутствие не ограничивает.</summary>
    public DateTime? From { get; }
    /// <summary>Исключительная верхняя граница даты события; отсутствие не ограничивает.</summary>
    public DateTime? Until { get; }
    /// <summary>Неизменный буквальный текст назначения; пустое значение не ограничивает назначение.</summary>
    public string Destination { get; }
    /// <summary>True, используемое для новых условий по умолчанию, означает буквальную подстроку; false — начало строки. XML явно задаёт сохранённый режим.</summary>
    public bool ContainsText { get; }

    /// <summary>Фиксирует ограниченное неизменное условие распространения; подстановка текущего сотрудника не подразумевается.</summary>
    public ImageDistributionCriterion(ImageDistributionChannel channels, bool negated, IReadOnlyList<int>? employees = null,
        bool everyEmployee = false, DateTime? from = null, DateTime? until = null, string destination = "", bool containsText = true)
    {
        if (channels == 0 || (channels & ~ImageDistributionChannel.All) != 0) throw new ArgumentOutOfRangeException(nameof(channels));
        ArgumentNullException.ThrowIfNull(destination);
        if (destination.Length > 4000) throw new ArgumentException("Destination criterion exceeds capacity.", nameof(destination));
        employees ??= [];
        Employees = employees.Count == 0 ? [] : new DocumentIdsCriterion(employees).Ids;
        var bounds = new DocumentDateCriterion(from, until);
        Channels = channels; Negated = negated; EveryEmployee = everyEmployee;
        From = bounds.From; Until = bounds.Until; Destination = destination; ContainsText = containsText;
    }
}
