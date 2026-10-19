namespace DocView.Application;

/// <summary>Создаёт ограниченные черновики начала поиска по исходным правилам без предоставления сериализации XML представлению.</summary>
/// <remarks>Called by the main FindID action and nested DocBlock search. Pure adapter work runs off the caller's
/// UI context; the caller owns the Task and cancellation. Literal input is copied unchanged, never executed here.</remarks>
public sealed class SearchEntryDrafts(ISearchCriteriaEditor editor)
{
    /// <summary>Пустая исходная оболочка для начального общего поиска.</summary>
    public const string Empty = "<Options />";
    /// <summary>Создаёт явный вход поиска по коду с исходным одноразовым признаком дочернего редактора.</summary>
    public Task<string> ByIdAsync(CancellationToken token = default) => Task.Run(() => editor.Apply(Empty, null, "КодДокумента",
        new Dictionary<string, string> { ["open"] = "true" }).Xml, token);
    /// <summary>Создаёт один свободный текстовый параметр для ввода DocBlock либо пустую оболочку, требующую явного подтверждения неограниченного поиска.</summary>
    public Task<string> FromTextAsync(string text, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 110000) throw new ArgumentException("Search input exceeds capacity.", nameof(text));
        return Task.Run(() => text.Length == 0 ? Empty : editor.Apply(Empty, null, "СтрокаПоиска", new Dictionary<string, string> { ["value"] = text }).Xml, token);
    }
}
