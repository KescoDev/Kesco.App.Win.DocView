using System.Globalization;

namespace DocView.Domain;

/// <summary>Legacy stable signed-index layering, with deterministic new-layer allocation that survives save/reopen.</summary>
/// <remarks>Used by portable editor visibility/hit testing and the single-consumer add action. Original
/// labels remain untouched; invalid/max indices share the final stable bucket. The native adapter uses this
/// same numeric interpretation. Layer order is not author/access permission and retains no pixels/resources.</remarks>
public static class EditingAnnotationOrder
{
    /// <summary>Parses the captured label; absent/invalid source values remain in the final stable layer bucket.</summary>
    public static int Index(string? label) => int.TryParse(label, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
        ? index : int.MaxValue;

    /// <summary>Returns deferred stable back-to-front layers; reverse this sequence for source-compatible hit testing.</summary>
    public static IOrderedEnumerable<EditingAnnotation> BackToFront(IEnumerable<EditingAnnotation> source)
    {
        ArgumentNullException.ThrowIfNull(source); return source.OrderBy(mark => Index(mark.IndexLabel));
    }

    /// <summary>Allocates one new appended layer label without renumbering originals or overflowing; caller retains it in the add action.</summary>
    /// <remarks>The owning Domain graph passes all current marks including soft-removed ones. The max bucket
    /// still works when exhausted: stable append puts this new layer above existing tied/invalid layers.</remarks>
    internal static string Next(IEnumerable<EditingAnnotation> current)
    {
        int maximum = 0;
        foreach (var mark in current) maximum = Math.Max(maximum, Index(mark.IndexLabel));
        return (maximum == int.MaxValue ? maximum : maximum + 1).ToString(CultureInfo.InvariantCulture);
    }
}
