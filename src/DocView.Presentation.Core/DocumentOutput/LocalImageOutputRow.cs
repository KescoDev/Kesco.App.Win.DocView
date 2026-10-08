using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached local output choices; capture never changes the imported source or publishes bytes.</summary>
public sealed class LocalImageOutputRow(OutputSelectionItem source) : INotifyPropertyChanged
{
    private bool selected = true;
    private string name = source.Name.AutomaticBaseName;
    private string first = "1", last = source.Editing!.Pages.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private EditingOutputFormat format = source.Editing!.Format;
    private EditingColorMode color;
    private EditingAnnotationOutput annotations;
    /// <summary>Imported stable identity, not an archive ID.</summary>
    public Guid Id => source.CapturedFacts.ItemId;
    /// <summary>Source caption shown locally, never logged.</summary>
    public string DisplayName => source.Name.RawDisplayName;
    /// <summary>Inspected page count.</summary>
    public int PageCount => source.Editing!.Pages.Length;
    /// <summary>Explicit selection; refused entries are never silently removed.</summary>
    public bool Selected { get => selected; set { selected = value; Changed(); } }
    /// <summary>Requested output basename; platform validates it and appends the selected extension.</summary>
    public string Name { get => name; set { name = value; Changed(); } }
    /// <summary>First page of the explicit inclusive range, numbered from one.</summary>
    public string FirstPage { get => first; set { first = value; Changed(); } }
    /// <summary>Last page of the explicit inclusive range.</summary>
    public string LastPage { get => last; set { last = value; Changed(); } }
    /// <summary>Independent output format.</summary>
    public EditingOutputFormat Format { get => format; set { format = value; Changed(); } }
    /// <summary>Native colour conversion intent.</summary>
    public EditingColorMode Color { get => color; set { color = value; Changed(); } }
    /// <summary>Explicit source annotation layer choice; unsupported fidelity is refused by preparation.</summary>
    public EditingAnnotationOutput Annotations { get => annotations; set { annotations = value; Changed(); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Captures a new immutable graph without mutating the source owner.</summary>
    public OutputSelectionItem Capture()
    {
        bool validFirst = int.TryParse(first, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int start);
        bool validLast = int.TryParse(last, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int end);
        if (Selected && (!validFirst || !validLast || start < 1 || end < start || end > PageCount)) throw new ArgumentException("Invalid page range.");
        var graph = source.Editing! with
        {
            Format = format,
            Pages = source.Editing!.Pages.Select(page => page with { Color = color, AnnotationOutput = annotations }).ToImmutableArray()
        };
        return source with
        {
            IsSelected = selected, Editing = graph,
            Name = source.Name with { RawRequestedName = name, UseAutomaticName = false },
            PageChoice = OutputPageChoice.Selected,
            SelectedPageIds = selected ? graph.Pages.Skip(start - 1).Take(end - start + 1).Select(page => page.Id).ToImmutableArray() : []
        };
    }
}
