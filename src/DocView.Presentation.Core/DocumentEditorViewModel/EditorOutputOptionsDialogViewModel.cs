using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Отдельный выбор отмеченных значений и целевой области для уже зафиксированного действия параметров вывода.</summary>
/// <remarks>The editor surface captures targets/revision before opening its dialog. Checkboxes change
/// only this local mask; acceptance never recaptures pages. No requests/history/files are created here.
/// The View owns disposal; a stale revision disables OK and the owner command still rechecks authority.</remarks>
public sealed class EditorOutputOptionsDialogViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly EditorOutputOptionsIntent capture;
    private readonly EditorOutputOptionsIntent? allPages;
    private bool applyToAll;
    private bool color = true, annotations = true, stamps = true, format = true, completed, disposed;
    /// <summary>Регистрирует одного слушателя заимствованного редактора и необязательную фиксацию всех страниц той же версии и параметров без изменения графа.</summary>
    public EditorOutputOptionsDialogViewModel(DocumentEditorViewModel editor, EditorOutputOptionsIntent capture, EditorOutputOptionsIntent? allPages = null)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); this.capture = capture ?? throw new ArgumentNullException(nameof(capture));
        if (allPages is not null && (allPages.Revision != capture.Revision || allPages.Options != capture.Options))
            throw new ArgumentException("Output scopes must share one captured revision and options.", nameof(allPages));
        this.allPages = allPages;
        color = capture.Options.Color is not null; annotations = capture.Options.Annotations is not null;
        stamps = capture.Options.Stamps is not null; format = capture.Options.Format is not null;
        editor.PropertyChanged += Changed;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Включение зафиксированного значения цвета без замены исходных цветовых метаданных.</summary>
    public bool Color { get => color; set { color = value; Changed(); } }
    /// <summary>Включение зафиксированной политики вывода аннотаций, не связанной с видимостью.</summary>
    public bool Annotations { get => annotations; set { annotations = value; Changed(); } }
    /// <summary>Включение зафиксированной политики вывода штампа без предоставления полномочий штампа БД.</summary>
    public bool Stamps { get => stamps; set { stamps = value; Changed(); } }
    /// <summary>Включение зафиксированного формата документа в то же действие истории.</summary>
    public bool Format { get => format; set { format = value; Changed(); } }
    /// <summary>Признак передачи владельцем неизменяемого варианта всех страниц до открытия окна.</summary>
    public bool CanChooseAllPages => allPages is not null;
    /// <summary>Переключается только между двумя исходными снимками без повторной фиксации страниц после ожидания интерфейса.</summary>
    public bool ApplyToAll { get => applyToAll; set { applyToAll = value && CanChooseAllPages; Changed(); } }
    private EditorOutputOptionsIntent Intent => (applyToAll ? allPages! : capture) with
    {
        Options = new(color ? capture.Options.Color : null,
        annotations ? capture.Options.Annotations : null, stamps ? capture.Options.Stamps : null, format ? capture.Options.Format : null)
    };
    /// <summary>Требуются хотя бы одно выбранное значение и исходная текущая версия.</summary>
    public bool CanConfirm => !disposed && !completed && editor.ApplyOutputOptionsCommand.CanExecute(Intent);
    /// <summary>Безопасные сообщения окна без имён исходных файлов, названий аннотаций и ошибок внешнего кода.</summary>
    public string Status => disposed || completed ? "" : !Intent.Options.HasChoices ? "Выберите хотя бы один параметр." :
        CanConfirm ? "" : "Редактор занят или страница изменилась. При изменении откройте диалог заново.";
    /// <summary>Возвращает выбранную исходную область с локальной маской; последующая наблюдаемая команда принадлежит вызывающему.</summary>
    public bool TryAccept(out EditorOutputOptionsIntent? result)
    {
        result = null; if (!CanConfirm) return false; result = Intent; completed = true; Changed(); return true;
    }
    private void Changed(object? sender = null, PropertyChangedEventArgs? args = null)
    { if (!disposed) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Отмена или закрытие освобождает только слушателя без применения параметров вывода.</summary>
    public void Dispose() { if (disposed) return; disposed = true; editor.PropertyChanged -= Changed; }
}
