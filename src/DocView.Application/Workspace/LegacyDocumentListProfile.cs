using System.Globalization;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Ограниченное преобразование прежнего текста ColParams в существующие типизированные настройки отображения.</summary>
/// <remarks>Registry/SQL/presentation independent. Never imports captions or raw ordering expressions.
/// The adapter reads only these known styles and fields, preferring legacy new{field} keys.</remarks>
public static class LegacyDocumentListProfile
{
    /// <summary>Исходная папка, общая для Found и FoundQuery; у таблиц без документов сопоставления нет.</summary>
    public static string? FolderFor(DocumentListStyle style) => style switch
    {
        DocumentListStyle.Work => "WorkFolderStyle",
        DocumentListStyle.SharedWork => "SharedWorkFolderStyle",
        DocumentListStyle.FullAccessWork => "FullAccessFolderStyle",
        DocumentListStyle.Found or DocumentListStyle.SavedQuery => "FoundStyle",
        DocumentListStyle.Catalog => "DBDocsStyle",
        _ => null
    };

    /// <summary>Исходные идентификаторы DALC; время сообщения является видимым полем только в WorkFolderStyle.</summary>
    public static string? NameFor(DocumentListStyle style, DocumentSortField field) => field switch
    {
        DocumentSortField.DocumentId => "КодДокумента",
        DocumentSortField.Title => "НазваниеДокумента",
        DocumentSortField.TypeName => "ТипДокумента",
        DocumentSortField.Number => "НомерДокумента",
        DocumentSortField.DocumentDate => "ДатаДокумента",
        DocumentSortField.MessageAt when style == DocumentListStyle.Work => "Сообщение",
        DocumentSortField.IsRead => "Прочитан",
        DocumentSortField.AccountingMarks => "Проведено",
        DocumentSortField.Description => "Описание",
        _ => null
    };

    /// <summary>Возвращает null для отсутствующих, неинициализированных и слишком больших профилей; не пишет и не меняет ввод.</summary>
    public static DocumentListProfile? Import(DocumentListStyle style, string? initialized, string? names,
        string? sort, IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (FolderFor(style) is null || !bool.TryParse(initialized, out bool ready) || !ready ||
            string.IsNullOrEmpty(names) || names.Length > 4096 || options.Count > 18 ||
            options.Any(x => x.Key.Length > 128 || x.Value is null || x.Value.Length > 4096)) return null;
        string[] listed = names.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (listed.Length > 128) return null;
        var defaults = WorkspaceDisplayPreferences.DefaultProfile(style);
        var candidates = new List<(DocumentColumnPreference Column, int Index, int Sequence)>();
        bool imported = false;
        foreach (var column in defaults.Columns)
        {
            string? name = NameFor(style, column.Field);
            int sequence = name is null ? -1 : Array.IndexOf(listed, name);
            if (sequence < 0) { candidates.Add((column, 2048 + column.Position, column.Position)); continue; }
            if (!options.TryGetValue("new" + name, out string? raw)) options.TryGetValue(name!, out raw);
            if (raw is null) { candidates.Add((column, 1024 + sequence, sequence)); continue; }
            string[] parts = raw.Split(';');
            if (parts.Length < 6) { candidates.Add((column, 1024 + sequence, sequence)); continue; }
            int index = int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value is >= 0 and <= 1023 ? value : 1024 + sequence;
            double width = int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pixels) &&
                pixels is >= 35 and <= 2000 ? pixels : column.Width;
            bool visible = bool.TryParse(parts[2], out bool shown) ? shown : column.Visible;
            if (bool.TryParse(parts[4], out bool system) && system) visible = false;
            candidates.Add((column with { Width = width, Visible = visible }, index, sequence));
            imported = true;
        }
        if (!imported) return null;
        bool anyVisible = candidates.Any(x => x.Column.Visible);
        var columns = Array.AsReadOnly(candidates.OrderBy(x => x.Index).ThenBy(x => x.Sequence)
            .ThenBy(x => x.Column.Position).Select((x, position) => x.Column with
            { Position = position, Visible = anyVisible ? x.Column.Visible : defaults.Columns.Single(c => c.Field == x.Column.Field).Visible }).ToArray());
        var profile = new DocumentListProfile(style, ImportSort(style, sort, columns), columns);
        new WorkspaceDisplayPreferences(new(), [profile]).Validate();
        return profile;
    }

    private static DocumentSort ImportSort(DocumentListStyle style, string? text, IReadOnlyList<DocumentColumnPreference> columns)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) return DocumentSort.Default;
        string[] terms = text.Split(',');
        if (terms.Length > 5) return DocumentSort.Default;
        var result = new List<DocumentSortTerm>();
        foreach (string term in terms)
        {
            string[] parts = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is < 1 or > 2) return DocumentSort.Default;
            string name = parts[0];
            if (name.StartsWith('[') && name.EndsWith(']')) name = name[1..^1];
            var matches = columns.Where(x => string.Equals(NameFor(style, x.Field), name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || parts.Length == 2 && !parts[1].Equals("asc", StringComparison.OrdinalIgnoreCase) &&
                !parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase)) return DocumentSort.Default;
            if (result.Any(x => x.Field == matches[0].Field)) return DocumentSort.Default;
            // Исходный SetSort применяет только видимые колонки. ASC является значением DataView по умолчанию без указания направления.
            if (matches[0].Visible) result.Add(new(matches[0].Field, parts.Length == 1 || parts[1].Equals("asc", StringComparison.OrdinalIgnoreCase)));
        }
        return new(result);
    }
}
