using System.Globalization;

namespace DocView.Application;

/// <summary>Language offered by the legacy employee-language catalog; the caption is server data.</summary>
public sealed record OperatorLanguageOption(string Code, string Caption);

/// <summary>Source-compatible language boundary scoped to the authenticated operator SID.</summary>
/// <remarks>Reads do not write defaults. Save changes only the original employee-language field;
/// a failed/unknown outcome must be reread, never automatically retried. Owners await every operation.</remarks>
public interface IOperatorLanguageStore
{
    /// <summary>Reads the permitted catalog without translating its captions.</summary>
    Task<IReadOnlyList<OperatorLanguageOption>> ReadOptionsAsync(CancellationToken token);
    /// <summary>Reads the current employee language; null is a missing SID mapping, not a default write.</summary>
    Task<string?> ReadAsync(CancellationToken token);
    /// <summary>Performs one explicit original update; false means no employee row was changed.</summary>
    Task<bool> SaveAsync(string code, CancellationToken token);
}

/// <summary>Supported UI cultures, kept separate from SQL's caption fallback and invariant wire formats.</summary>
public static class OperatorLanguage
{
    /// <summary>Recognizes RU/EN/ET without coercing unknown backend values.</summary>
    public static bool IsSupported(string? code) => code is "ru" or "en" or "et";
    /// <summary>Returns an explicit formatting/UI culture; never changes a process-wide default.</summary>
    public static CultureInfo Culture(string code) => CultureInfo.GetCultureInfo(code switch
    {
        "ru" => "ru-RU", "en" => "en-GB", "et" => "et-EE",
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    });
}
