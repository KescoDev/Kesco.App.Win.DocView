namespace DocView.Domain;

/// <summary>Captured original navigation context, preserving the source path passed to full-path resolution.</summary>
/// <remarks>Catalog hints are validated through the neutral path codec. Noncatalog hints are opaque context
/// input, not filesystem authority or a fabricated catalog root. Raw values must not be logged or formatted.</remarks>
public sealed class CatalogResolutionHint
{
    /// <summary>Unchanged original context string, consumed only by resolution adapters.</summary>
    public string Value { get; }
    /// <summary>Catalog origin when the captured context uses the original archive marker.</summary>
    public CatalogPath? CatalogPath { get; }
    /// <summary>Captures at most fifty source characters without trimming, normalizing or replacing the hint.</summary>
    public CatalogResolutionHint(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 50 || value.Any(char.IsControl)) throw new ArgumentException("Invalid captured navigation hint.", nameof(value));
        Value = value;
        CatalogPath = value.StartsWith('|') ? global::DocView.Domain.CatalogPath.Parse(value) : null;
    }
    /// <summary>Default formatting excludes the private captured context.</summary>
    public override string ToString() => nameof(CatalogResolutionHint);
}
