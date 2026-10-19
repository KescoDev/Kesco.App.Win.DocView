namespace DocView.Browser.Contracts;

/// <summary>Ограниченные наблюдения движка; не канал команд от страницы к неуправляемому коду.</summary>
public sealed record BrowserDiagnostic(string Event, Guid NavigationId, string? Address = null,
    bool? MainFrame = null, string? Reason = null, int? Status = null, int? Line = null,
    int? Column = null, string? DocumentMode = null, string? CompatMode = null,
    string? Availability = null)
{
    public void Validate()
    {
        if (string.IsNullOrEmpty(Event) || Event.Length > 64 ||
            !Event.All(x => char.IsAsciiLetterOrDigit(x) || x == '_') ||
            Address?.Length > 4096 || Reason?.Length > 2048 || DocumentMode?.Length > 64 ||
            CompatMode?.Length > 64 || Availability?.Length > 256)
            throw new InvalidDataException("Invalid browser diagnostic.");
    }
    public static string? Bound(string? text, int limit) => text is null ? null : text[..Math.Min(limit, text.Length)];
}
