using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимая строка редактора колонок; диалог меняет ширину и видимость без изменения действующего профиля.</summary>
public sealed class DocumentColumnDraft(DocumentColumnPreference value) : INotifyPropertyChanged
{
    private string language = "ru";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Меняет только подпись метаданных; числовые и логические правки остаются нетронутыми.</summary>
    public void SetLanguage(string code)
    {
        if (!OperatorLanguage.IsSupported(code)) throw new ArgumentException("Unsupported UI language.", nameof(code));
        if (code == language) return; language = code; PropertyChanged?.Invoke(this,new(nameof(Caption)));
    }
    /// <summary>Неизменяемый идентификатор поля, независимый от подписей колонок и SQL.</summary>
    public DocumentSortField Field { get; } = value.Field;
    /// <summary>Выбранная ширина в логических пикселях, проверяемая при принятии.</summary>
    public double Width { get; set; } = value.Width;
    /// <summary>Выбранная видимость; хотя бы одна принятая колонка должна остаться видимой.</summary>
    public bool Visible { get; set; } = value.Visible;
    /// <summary>Русская подпись по исходной системе для таблицы и диалога настроек.</summary>
    public string Caption => UiTextCatalog.Translate(CaptionFor(Field),language);
    /// <summary>Сопоставляет независимые поля с узнаваемыми подписями общего DocGrid.</summary>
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

/// <summary>Независимая от среды модель MVVM исходного SettingsColumnsDialog; принятие создаёт проверенный независимый профиль.</summary>
public sealed class DocumentColumnsViewModel
{
    private DocumentListProfile profile;
    private string language = "ru";
    /// <summary>Переименовывает типизированные метаданные колонок на месте без сброса черновиков, строк, порядка поставщика и подписей источника.</summary>
    public void SetLanguage(string code) { foreach(var row in Columns) row.SetLanguage(code); language = code; }
    /// <summary>Клонирует текущий стиль источника; отмена не требует записи или восстановления.</summary>
    public DocumentColumnsViewModel(DocumentListProfile profile) { this.profile = profile; ResetRows(); }
    /// <summary>Фиксированные ограниченные строки в текущем желаемом порядке колонок.</summary>
    public ObservableCollection<DocumentColumnDraft> Columns { get; } = [];
    /// <summary>Перемещает зафиксированную строку на одну позицию без изменения идентификатора поля.</summary>
    public void Move(DocumentColumnDraft row, int direction)
    { if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction)); int index = Columns.IndexOf(row); if (index >= 0 && index + direction >= 0 && index + direction < Columns.Count) Columns.Move(index, index + direction); }
    /// <summary>Сбрасывает только независимый текущий стиль, включая порядок поставщика по умолчанию.</summary>
    public void Reset() { profile = WorkspaceDisplayPreferences.DefaultProfile(profile.Style); ResetRows(); }
    private void ResetRows() { Columns.Clear(); foreach (var column in profile.Columns.OrderBy(x => x.Position)) { var row=new DocumentColumnDraft(column); row.SetLanguage(language); Columns.Add(row); } }
    /// <summary>Проверяет все значения и удаляет скрытые ключи сортировки в соответствии с порядком видимых колонок исходной системы.</summary>
    public DocumentListProfile Accept()
    {
        var visible = Columns.Where(x => x.Visible).Select(x => x.Field).ToHashSet();
        var result = new DocumentListProfile(profile.Style, new(profile.Sort.Terms.Where(x => visible.Contains(x.Field))),
            Array.AsReadOnly(Columns.Select((row, index) => new DocumentColumnPreference(row.Field, index, row.Width, row.Visible)).ToArray()));
        new WorkspaceDisplayPreferences(new(), [result]).Validate(); return result;
    }
}
