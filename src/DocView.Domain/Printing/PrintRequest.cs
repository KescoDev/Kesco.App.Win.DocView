using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DocView.Domain;

/// <summary>Legacy image print orientation, evaluated by the isolated native adapter.</summary>
public enum PrintOrientation
{
    /// <summary>Choose orientation from the page/printer geometry.</summary>
    Auto,
    /// <summary>Book orientation.</summary>
    Portrait,
    /// <summary>Album orientation.</summary>
    Landscape
}
/// <summary>Explicit physical-size intent; Fit and Original must not silently substitute for each other.</summary>
public enum PrintScale
{
    /// <summary>Fit page into the printer area.</summary>
    Fit,
    /// <summary>Retain original physical page size.</summary>
    Original
}
/// <summary>Captured margins in millimetres, distinct from a driver's actual hard margins.</summary>
public sealed record PrintMargins(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Rejects nonfinite, negative or unbounded input before driver interaction.</summary>
    public bool IsValid() => new[] { Left, Top, Right, Bottom }.All(x => double.IsFinite(x) && x is >= 0 and <= 1000);
}
/// <summary>Exact approved electronic template identity; not an arbitrary web address or rendering contract.</summary>
public sealed record PrintFormSelection(int FormId, string Language, string Version);

/// <summary>Immutable B16 submission: B14 page/crop/annotation capture plus copies, layout, group filter and form.</summary>
public sealed record PrintRequest(Guid IntentId, int ActorId, string Printer, short Copies,
    PrintOrientation Orientation, PrintScale Scale, PrintMargins Margins, bool ShowAnnotations,
    ImmutableArray<string> AnnotationGroups, OutputSelection Selection, PrintFormSelection? Form = null)
{
    /// <summary>Validates explicit print-only semantics; Domain output review separately validates source/page identities.</summary>
    public bool IsValid() => IntentId != Guid.Empty && ActorId > 0 && Printer is { Length: > 0 and <= 512 } &&
        !string.IsNullOrWhiteSpace(Printer) && Copies is > 0 and <= 999 && Enum.IsDefined(Orientation) && Enum.IsDefined(Scale) &&
        Margins is not null && Margins.IsValid() && !AnnotationGroups.IsDefault && AnnotationGroups.Length <= 64 &&
        AnnotationGroups.All(x => x is { Length: > 0 and <= 256 }) && AnnotationGroups.Distinct(StringComparer.Ordinal).Count() == AnnotationGroups.Length &&
        Selection is not null && Selection.Transport == OutputTransport.Print &&
        (Form is null || Form.FormId > 0 && Form.Language is { Length: > 0 and <= 16 } && Form.Version is { Length: > 0 and <= 128 });
    /// <summary>Prevents printer, reason and source names appearing in incidental diagnostics.</summary>
    public override string ToString() => nameof(PrintRequest);
}

/// <summary>Source-backed UDC TIFF filename identity; the first number is document ID, despite the legacy group name.</summary>
public sealed record UdcFileIdentity(int DocumentId, int TypeId)
{
    private static readonly Regex Pattern = new(@"^#(?<doc>\d+)(\(\d+\))?(#(?<type>\d+))?(\(\d+\))?\.tif$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    /// <summary>Parses a basename only. Paths, wrong extension and overflow IDs are refused without touching files.</summary>
    public static UdcFileIdentity? Parse(string name)
    {
        if (name is null || name.Length > 256 || name.Contains('/') || name.Contains('\\')) return null;
        var match = Pattern.Match(name);
        if (!match.Success || !int.TryParse(match.Groups["doc"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int doc) || doc <= 0)
            return null;
        var value = match.Groups["type"].Value;
        if (value.Length > 0 && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var type) || type <= 0)) return null;
        return new(doc, value.Length == 0 ? 0 : int.Parse(value, CultureInfo.InvariantCulture));
    }
}
