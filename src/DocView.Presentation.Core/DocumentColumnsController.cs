using System.Collections.ObjectModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached column editor row; the dialog may change width/visibility without mutating the live profile.</summary>
public sealed class DocumentColumnDraft(DocumentColumnPreference value)
{
    /// <summary>Immutable field identity, independent of column captions and SQL.</summary>
    public DocumentSortField Field { get; } = value.Field;
    /// <summary>User-chosen width in logical pixels, validated on acceptance.</summary>
    public double Width { get; set; } = value.Width;
    /// <summary>User-chosen visibility; at least one accepted column must remain visible.</summary>
    public bool Visible { get; set; } = value.Visible;
    /// <summary>Source-derived Russian caption used by both grid and settings dialog.</summary>
    public string Caption => CaptionFor(Field);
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
public sealed class DocumentColumnsController
{
    private DocumentListProfile profile;
    /// <summary>Clones the current source style; cancel requires no write or restoration.</summary>
    public DocumentColumnsController(DocumentListProfile profile) { this.profile = profile; ResetRows(); }
    /// <summary>Fixed bounded rows, ordered as the user currently wants the columns.</summary>
    public ObservableCollection<DocumentColumnDraft> Columns { get; } = [];
    /// <summary>Moves a captured row one place without changing its field identity.</summary>
    public void Move(DocumentColumnDraft row, int direction)
    { if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction)); int index = Columns.IndexOf(row); if (index >= 0 && index + direction >= 0 && index + direction < Columns.Count) Columns.Move(index, index + direction); }
    /// <summary>Resets only the detached current style, including its default provider order.</summary>
    public void Reset() { profile = WorkspaceDisplayPreferences.DefaultProfile(profile.Style); ResetRows(); }
    private void ResetRows() { Columns.Clear(); foreach (var column in profile.Columns.OrderBy(x => x.Position)) Columns.Add(new(column)); }
    /// <summary>Validates all values and removes hidden sort keys, matching legacy visible-column ordering.</summary>
    public DocumentListProfile Accept()
    {
        var visible = Columns.Where(x => x.Visible).Select(x => x.Field).ToHashSet();
        var result = new DocumentListProfile(profile.Style, new(profile.Sort.Terms.Where(x => visible.Contains(x.Field))),
            Array.AsReadOnly(Columns.Select((row, index) => new DocumentColumnPreference(row.Field, index, row.Width, row.Visible)).ToArray()));
        new WorkspaceDisplayPreferences(new(), [result]).Validate(); return result;
    }
}
