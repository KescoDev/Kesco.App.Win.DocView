using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable SavePart range/multiple-page choice over an immutable included-page identity order.</summary>
/// <remarks>Created before B13 save review from the exact editor publication. One-based user page numbers
/// are resolved immediately to stable IDs; a later graph must not reinterpret this choice. No page pixels,
/// IO, tasks, editor mutation or resource ownership. The owning WPF/Avalonia dialog serializes edits.
/// This dialog rejects all-page SavePart, matching the source chooser; whole-document Save is separate.</remarks>
public sealed partial class DocumentSavePageSelectionViewModel : INotifyPropertyChanged
{
    private readonly ImmutableArray<Guid> included;
    private readonly HashSet<Guid> includedIds;
    private string from, to;
    private ImmutableArray<Guid> multiple;
    private bool multipleMode;
    private string multipleText;
    private bool multipleValid = true;

    /// <summary>Captures the included order and defaults to the current one-based page, without loading visuals.</summary>
    public DocumentSavePageSelectionViewModel(DocumentEditingSnapshot source, Guid currentPage,
        ImmutableArray<Guid> initiallySelected)
    {
        ArgumentNullException.ThrowIfNull(source);
        _ = DocumentSaveGraphPolicy.Capture(source, new(source.Format, [], []));
        included = source.Pages.Where(page => page.IsIncluded).Select(page => page.Id).ToImmutableArray();
        includedIds = included.ToHashSet();
        int index = included.IndexOf(currentPage);
        if (index < 0 || initiallySelected.IsDefault || initiallySelected.Length > included.Length || initiallySelected.Any(id => !includedIds.Contains(id)) ||
            initiallySelected.Distinct().Count() != initiallySelected.Length)
            throw new ArgumentException("Invalid captured page chooser input.");
        SourceRevision = source.Revision;
        from = to = (index + 1).ToString(CultureInfo.InvariantCulture);
        multiple = Order(initiallySelected); multipleMode = !multiple.IsEmpty;
        multipleText = FormatMultiple();
        Refresh();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Original graph revision required by the Application save preparation gate.</summary>
    public long SourceRevision { get; }
    /// <summary>Number of currently included captured pages; soft-deleted pages have no displayed number.</summary>
    public int PageCount => included.Length;
    /// <summary>Raw first-page entry; invalid text is retained for correction, never coerced.</summary>
    public string From => from;
    /// <summary>Raw last-page entry; an inclusive range must be ordered and entirely inside the capture.</summary>
    public string To => to;
    /// <summary>Chooses explicit multiple selection rather than a contiguous inclusive range.</summary>
    public bool MultipleMode => multipleMode;
    /// <summary>Raw comma/range entry retained even when invalid; stable IDs publish only after complete validation.</summary>
    public string MultipleText => multipleText;
    /// <summary>Current valid ordered IDs, or an empty array while the input cannot be accepted.</summary>
    public ImmutableArray<Guid> SelectedPages { get; private set; } = [];
    /// <summary>Allows only a nonempty proper subset, preserving the source SavePart chooser restriction.</summary>
    public bool CanAccept => !SelectedPages.IsEmpty && SelectedPages.Length < PageCount;
    /// <summary>Short validation message for the source-shaped chooser, without logging document metadata.</summary>
    public string Status { get; private set; } = "";

    /// <summary>Retains raw range entries without trimming, culture-dependent parsing or changing the editor.</summary>
    public void SetRange(string first, string last)
    { ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(last); from = first; to = last; Refresh(); }
    /// <summary>Switches the choice mode, retaining both drafts for an explicit later correction.</summary>
    public void ChooseMultipleMode(bool enabled) { multipleMode = enabled; Refresh(); }
    /// <summary>Captures explicit stable page IDs; duplicates and unknown/excluded pages are rejected atomically.</summary>
    public void SetMultiple(ImmutableArray<Guid> ids)
    {
        if (ids.IsDefault || ids.Length > included.Length || ids.Any(id => !includedIds.Contains(id)) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Invalid captured multiple-page choice.");
        multiple = Order(ids); multipleText = FormatMultiple(); multipleValid = true; Refresh();
    }
    /// <summary>Retains finite raw user input and resolves its union to the captured included-page IDs without clipping or guessing.</summary>
    /// <exception cref="ArgumentException">Input exceeds the declared text limit; the previous draft remains unchanged.</exception>
    public void SetMultipleText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumMultipleTextCharacters) throw new ArgumentException("Page-selection text capacity exceeded.");
        multipleText = text; multipleValid = TryParseMultiple(text, out multiple); Refresh();
    }
    /// <summary>Returns an accepted detached output selection; revision/authority remain Application responsibilities.</summary>
    public DocumentSaveSelection Capture(EditingOutputFormat format, EditingOutputOptions? options = null)
    {
        if (!CanAccept) throw new InvalidOperationException("Choose a nonempty proper page subset.");
        var result = new DocumentSaveSelection(format, SelectedPages, [], options) { RetainPageRemainder = true }; result.Validate(); return result;
    }

    private ImmutableArray<Guid> Order(ImmutableArray<Guid> ids)
    { var chosen = ids.ToHashSet(); return included.Where(chosen.Contains).ToImmutableArray(); }
    private void Refresh()
    {
        SelectedPages = multipleMode ? multiple : ParseRange();
        Status = multipleMode && !multipleValid ? "Исправьте список страниц." : SelectedPages.IsEmpty ? "Выберите страницы." : SelectedPages.Length == PageCount ?
            "Для сохранения части выберите не все страницы." : "";
        PropertyChanged?.Invoke(this, new(null));
    }
    private ImmutableArray<Guid> ParseRange()
    {
        if (!int.TryParse(from, NumberStyles.None, CultureInfo.InvariantCulture, out int first) ||
            !int.TryParse(to, NumberStyles.None, CultureInfo.InvariantCulture, out int last) ||
            first < 1 || last < first || last > included.Length) return [];
        return included.Slice(first - 1, last - first + 1);
    }
}
