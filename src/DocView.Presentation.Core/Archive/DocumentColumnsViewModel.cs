using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached column editor row; the dialog may change width/visibility without mutating the live profile.</summary>
public sealed class DocumentColumnDraft(DocumentColumnPreference value) : INotifyPropertyChanged
{
    private string language = "ru";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Changes only this metadata caption; numeric and boolean edits stay untouched.</summary>
    public void SetLanguage(string code)
    {
        if (!OperatorLanguage.IsSupported(code)) throw new ArgumentException("Unsupported UI language.", nameof(code));
        if (code == language) return; language = code; PropertyChanged?.Invoke(this,new(nameof(Caption)));
    }
    /// <summary>Immutable field identity, independent of column captions and SQL.</summary>
    public DocumentSortField Field { get; } = value.Field;
    /// <summary>User-chosen width in logical pixels, validated on acceptance.</summary>
    public double Width { get; set; } = value.Width;
    /// <summary>User-chosen visibility; at least one accepted column must remain visible.</summary>
    public bool Visible { get; set; } = value.Visible;
    /// <summary>Source-derived Russian caption used by both grid and settings dialog.</summary>
    public string Caption => UiTextCatalog.Translate(CaptionFor(Field),language);
    /// <summary>Maps portable fields to recognizable shared DocGrid labels.</summary>
    public static string CaptionFor(DocumentSortField field) => field switch
    {
        DocumentSortField.IsRead => "Прочитан",
        DocumentSortField.Title => "Название",
        DocumentSortField.TypeName => "Тип",
        DocumentSortField.Number => "Номер",
        DocumentSortField.DocumentDate => "Дата",
        DocumentSortField.MessageAt => "Сообщение",
        DocumentSortField.AccountingMarks => "Проведено",
        DocumentSortField.Description => "Описание",
        DocumentSortField.DocumentId => "Код",
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
}

/// <summary>Portable MVVM for source SettingsColumnsDialog; acceptance produces a validated detached profile.</summary>
public sealed class DocumentColumnsViewModel
{
    private DocumentListProfile profile;
    private string language = "ru";
    /// <summary>Relabels typed column metadata in place; no resetting drafts, rows, provider order or source captions.</summary>
    public void SetLanguage(string code) { foreach(var row in Columns) row.SetLanguage(code); language = code; }
    /// <summary>Clones the current source style; cancel requires no write or restoration.</summary>
    public DocumentColumnsViewModel(DocumentListProfile profile) { this.profile = profile; ResetRows(); }
    /// <summary>Fixed bounded rows, ordered as the user currently wants the columns.</summary>
    public ObservableCollection<DocumentColumnDraft> Columns { get; } = [];
    /// <summary>Moves a captured row one place without changing its field identity.</summary>
    public void Move(DocumentColumnDraft row, int direction)
    { if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction)); int index = Columns.IndexOf(row); if (index >= 0 && index + direction >= 0 && index + direction < Columns.Count) Columns.Move(index, index + direction); }
    /// <summary>Resets only the detached current style, including its default provider order.</summary>
    public void Reset() { profile = WorkspaceDisplayPreferences.DefaultProfile(profile.Style); ResetRows(); }
    private void ResetRows() { Columns.Clear(); foreach (var column in profile.Columns.OrderBy(x => x.Position)) { var row=new DocumentColumnDraft(column); row.SetLanguage(language); Columns.Add(row); } }
    /// <summary>Validates all values and removes hidden sort keys, matching legacy visible-column ordering.</summary>
    public DocumentListProfile Accept()
    {
        var visible = Columns.Where(x => x.Visible).Select(x => x.Field).ToHashSet();
        var result = new DocumentListProfile(profile.Style, new(profile.Sort.Terms.Where(x => visible.Contains(x.Field))),
            Array.AsReadOnly(Columns.Select((row, index) => new DocumentColumnPreference(row.Field, index, row.Width, row.Visible)).ToArray()));
        new WorkspaceDisplayPreferences(new(), [result]).Validate(); return result;
    }
}
