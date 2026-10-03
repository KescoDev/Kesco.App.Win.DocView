namespace DocView.Application;

/// <summary>Creates bounded source-compatible search entry drafts without exposing XML serialization to a View.</summary>
/// <remarks>Called by the main FindID action and nested DocBlock search. Pure adapter work runs off the caller's
/// UI context; the caller owns the Task and cancellation. Literal input is copied unchanged, never executed here.</remarks>
public sealed class SearchEntryDrafts(ISearchCriteriaEditor editor)
{
    /// <summary>Empty source envelope for the initial general search.</summary>
    public const string Empty = "<Options />";
    /// <summary>Creates the explicit code-search entry with the source's single-use child-editor flag.</summary>
    public Task<string> ByIdAsync(CancellationToken token = default) => Task.Run(() => editor.Apply(Empty, null, "КодДокумента",
        new Dictionary<string, string> { ["open"] = "true" }).Xml, token);
    /// <summary>Creates one free-text option for DocBlock input, or an empty envelope requiring explicit unrestricted confirmation.</summary>
    public Task<string> FromTextAsync(string text, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 110000) throw new ArgumentException("Search input exceeds capacity.", nameof(text));
        return Task.Run(() => text.Length == 0 ? Empty : editor.Apply(Empty, null, "СтрокаПоиска", new Dictionary<string, string> { ["value"] = text }).Xml, token);
    }
}
