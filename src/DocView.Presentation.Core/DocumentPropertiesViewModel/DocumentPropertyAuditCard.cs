using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Captured, read-only audit facts for the local author/editor card, never a full employee profile or permission grant.</summary>
/// <remarks>The property ViewModel captures already-loaded original values before opening the owned window.
/// It performs no directory/network read and the card cannot modify audit fields or the property draft.</remarks>
public sealed record DocumentPropertyAuditCard(int DocumentId, int EmployeeId, string EmployeeCaption, bool IsCreator, DateTime TimestampUtc)
{
    /// <summary>Role of this employee in the captured original document revision.</summary>
    public string RoleCaption => IsCreator ? "Автор документа" : "Редактор документа";
    /// <summary>Safe incidental diagnostic representation; names and audit values remain UI output only.</summary>
    public override string ToString() => nameof(DocumentPropertyAuditCard);
}

/// <summary>Portable format-only representation of the original server-owned UTC audit timestamp.</summary>
public static class DocumentPropertyAuditDisplay
{
    /// <summary>Formats an existing UTC audit field as local dd.MM.yyyy HH:mm:ss, or explicitly unavailable for an absent/sentinel value.</summary>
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
