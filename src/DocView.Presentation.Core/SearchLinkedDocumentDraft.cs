using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached LinkedDokumentSearchForm state: one anchor and independently selected relation directions/depths.</summary>
/// <remarks>The original ID and flag spelling survive a no-op edit. Choosing an anchor never creates a document
/// link; the resulting attributes describe a search predicate only. Cancel is handled by the owner's XML session.</remarks>
public sealed class SearchLinkedDocumentDraft
{
    private readonly string originalId;
    private readonly Dictionary<string, bool> originalFlags;
    private DocumentDetails? chosen;
    /// <summary>Positive source identity, or null for input requiring explicit repair by the user.</summary>
    public int? Id => chosen?.DocumentId ?? (int.TryParse(originalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null);
    /// <summary>Include documents serving as bases of the anchor.</summary>
    public bool Bases { get; set; }
    /// <summary>Traverse every level of bases rather than only immediate relations.</summary>
    public bool AllBases { get; set; }
    /// <summary>Include documents resulting from the anchor.</summary>
    public bool Results { get; set; }
    /// <summary>Traverse every level of resulting documents.</summary>
    public bool AllResults { get; set; }
    /// <summary>Fallback identity remains visible if authorization prevents reading its caption.</summary>
    public string Caption => chosen is not null ? CaptionFor(chosen) : Id is not null ? $"Код {originalId}" : originalId == "0" ? "" : originalId;
    /// <summary>Copies source defaults without modifying the input XML or resolving document content.</summary>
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
    /// <summary>Accepts only one explicitly selected, revalidated card (DIV-049); this grants no mutation rights.</summary>
    public void Choose(DocumentDetails details)
    { ArgumentNullException.ThrowIfNull(details); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(details.DocumentId); chosen = details; }
    /// <summary>Validates the source invariants and emits only explicit field changes for the owner's atomic patch.</summary>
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
    /// <summary>Shared source-standard caption for name resolution and explicit chooser results; never mutates source text.</summary>
    public static string CaptionFor(DocumentDetails details) => DocumentCaptionFormatter.Standard(new(details.DocumentId,
        details.Title, details.TypeName, details.Number, details.DocumentDate, details.Description));
}
