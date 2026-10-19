using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированные сведения аудита только для чтения в локальной карточке автора или редактора; не полный профиль сотрудника и не разрешение доступа.</summary>
/// <remarks>The property ViewModel captures already-loaded original values before opening the owned window.
/// It performs no directory/network read and the card cannot modify audit fields or the property draft.</remarks>
public sealed record DocumentPropertyAuditCard(int DocumentId, int EmployeeId, string EmployeeCaption, bool IsCreator, DateTime TimestampUtc)
{
    /// <summary>Роль сотрудника в зафиксированной исходной версии документа.</summary>
    public string RoleCaption => IsCreator ? "Автор документа" : "Редактор документа";
    /// <summary>Безопасное представление для случайной диагностики; имена и значения аудита остаются только выводом интерфейса.</summary>
    public override string ToString() => nameof(DocumentPropertyAuditCard);
}

/// <summary>Независимое от среды представление только для форматирования исходной серверной отметки времени аудита UTC.</summary>
public static class DocumentPropertyAuditDisplay
{
    /// <summary>Форматирует существующее поле аудита UTC в местное dd.MM.yyyy HH:mm:ss либо явно обозначает недоступность отсутствующего или служебного значения.</summary>
    /// <remarks>SQL returns raw UTC values with Unspecified kind. As in the existing property view,
    /// the field's contract determines UTC; this does not mutate stored values or optimistic revision comparisons.
    /// The optional zone makes display conversion testable without changing the machine's timezone.</remarks>
    public static string Format(DateTime? timestampUtc, TimeZoneInfo? zone = null)
    {
        if (timestampUtc is not { } timestamp || timestamp == DateTime.MinValue) return "Недоступно";
        var utc = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, zone ?? TimeZoneInfo.Local).ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
