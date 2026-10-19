using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Отдельное состояние LinkedDokumentSearchForm: один опорный документ и независимо выбранные направления и глубины связей.</summary>
/// <remarks>The original ID and flag spelling survive a no-op edit. Choosing an anchor never creates a document
/// link; the resulting attributes describe a search predicate only. Cancel is handled by the owner's XML session.</remarks>
public sealed class SearchLinkedDocumentDraft
{
    private readonly string originalId;
    private readonly Dictionary<string, bool> originalFlags;
    private DocumentDetails? chosen;
    /// <summary>Положительный исходный идентификатор или null для ввода, требующего явного исправления пользователем.</summary>
    public int? Id => chosen?.DocumentId ?? (int.TryParse(originalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null);
    /// <summary>Включает документы, являющиеся основаниями опорного документа.</summary>
    public bool Bases { get; set; }
    /// <summary>Обходит все уровни оснований вместо только непосредственных связей.</summary>
    public bool AllBases { get; set; }
    /// <summary>Включает документы, являющиеся результатами опорного документа.</summary>
    public bool Results { get; set; }
    /// <summary>Обходит все уровни результирующих документов.</summary>
    public bool AllResults { get; set; }
    /// <summary>Запасной идентификатор остаётся видимым, если права не позволяют прочитать подпись.</summary>
    public string Caption => chosen is not null ? CaptionFor(chosen) : Id is not null ? $"Код {originalId}" : originalId == "0" ? "" : originalId;
    /// <summary>Копирует исходные значения без изменения входного XML и определения содержимого документа.</summary>
    public SearchLinkedDocumentDraft(SearchEditorOption option)
    {
        if (option.Name != "СвязанСДокументом") throw new ArgumentException("Expected a linked document criterion.", nameof(option));
        originalId = option.Attributes.GetValueOrDefault("ID") ?? "";
        bool Flag(string key, bool fallback) => bool.TryParse(option.Attributes.GetValueOrDefault(key), out bool value) ? value : fallback;
        Bases = Flag("Osnovaniya", true); AllBases = Flag("OsnovaniyaAll", false);
        Results = Flag("Vytekayuschie", true); AllResults = Flag("VytekayuschieAll", false);
        originalFlags = new() { ["Osnovaniya"] = Bases, ["OsnovaniyaAll"] = AllBases,
            ["Vytekayuschie"] = Results, ["VytekayuschieAll"] = AllResults };
    }
    /// <summary>Принимает только одну явно выбранную повторно проверенную карточку; прав на изменение это не даёт.</summary>
    public void Choose(DocumentDetails details)
    { ArgumentNullException.ThrowIfNull(details); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(details.DocumentId); chosen = details; }
    /// <summary>Проверяет исходные инварианты и выдаёт только явные изменения полей для атомарного изменения владельцем.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        if (Id is null) throw new ArgumentException("Выберите документ.");
        if (!Bases && !Results) throw new ArgumentException("Выберите основания или вытекающие документы.");
        var result = new Dictionary<string, string>();
        if (chosen is not null && chosen.DocumentId != ParseOriginal()) result["ID"] = chosen.DocumentId.ToString(CultureInfo.InvariantCulture);
        void Add(string key, bool value) { if (originalFlags[key] != value) result[key] = value ? "true" : "false"; }
        Add("Osnovaniya", Bases); Add("OsnovaniyaAll", AllBases); Add("Vytekayuschie", Results); Add("VytekayuschieAll", AllResults);
        return result;
    }
    private int? ParseOriginal() => int.TryParse(originalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : null;
    /// <summary>Общая стандартная исходная подпись для определения имени и явных результатов выбора; исходный текст никогда не меняется.</summary>
    public static string CaptionFor(DocumentDetails details) => DocumentCaptionFormatter.Standard(new(details.DocumentId,
        details.Title, details.TypeName, details.Number, details.DocumentDate, details.Description));
}
