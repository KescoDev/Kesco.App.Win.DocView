using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Отдельное состояние диалога маркера, рамки, текста или заметки, общее для представлений редактирования TIFF и PDF.</summary>
/// <remarks>The owning View uses this model on its serialized presentation context, flushes its last input
/// before TryAccept, and observes the returned intent through the editor's Add/EditAnnotationCommand.
/// This model borrows the editor, owns only bounded metadata and one subscription, and never performs
/// native/IO/SQL work or mutates the shared graph. Cancel/Dispose detach without a rollback or timer.
/// Application still rechecks revision/authority and assigns the current author at actual execution.</remarks>
public sealed partial class EditorAnnotationDialogViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly EditorAnnotationIntent captured;
    private readonly bool creating;
    private readonly double thicknessBasePixels, sourceUnitsPerPixel;
    private EditingAnnotationStyle style;
    private string? text;
    private int relativeThickness;
    private bool disposed, invalidated, completed, cancelled;

    private EditorAnnotationDialogViewModel(DocumentEditorViewModel editor, EditorAnnotationIntent captured,
        bool creating, EditingPageGeometry geometry)
    {
        this.editor = editor; this.captured = captured; this.creating = creating;
        style = captured.Mark.Style!; text = captured.Mark.Text;
        if (captured.Mark.Kind == EditingAnnotationKind.Frame)
        {
            (thicknessBasePixels, sourceUnitsPerPixel) = ThicknessGrid(geometry, captured.Mark.Bounds!.Value);
            relativeThickness = (int)Math.Clamp(Math.Floor(style.LineWidth / sourceUnitsPerPixel * 1000 / thicknessBasePixels), 0, 1000);
        }
        if (!Command.CanExecute(captured)) throw new InvalidOperationException("Annotation dialog scope is unavailable.");
        editor.PropertyChanged += EditorChanged;
    }

    /// <summary>Фиксирует новую отметку в координатах источника с исходными значениями прежней системы; исследование должно быть уже завершено.</summary>
    /// <exception cref="ArgumentException">The kind/bounds cannot form an editable source-space annotation.</exception>
    /// <exception cref="InvalidOperationException">The current inspected page is unavailable for editing.</exception>
    public static EditorAnnotationDialogViewModel Create(DocumentEditorViewModel editor, EditingAnnotationKind kind,
        EditingRectangle sourceBounds)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var page = editor.ActivePage ?? throw new InvalidOperationException("No active annotation page.");
        if (!page.Geometry.AllowsCrop(sourceBounds)) throw new ArgumentException("Invalid annotation bounds.", nameof(sourceBounds));
        var style = Defaults(kind, page.Geometry, sourceBounds);
        var intent = editor.CreateAnnotationIntent(kind, sourceBounds, style,
            kind is EditingAnnotationKind.Text or EditingAnnotationKind.Note ? "" : null);
        return new(editor, intent, true, page.Geometry);
    }

    /// <summary>Фиксирует выбранную редактируемую отметку целиком, не меняя её цвет, шрифт, толщину или исходный идентификатор.</summary>
    /// <exception cref="InvalidOperationException">The selection is unavailable, stale or read-only.</exception>
    public static EditorAnnotationDialogViewModel EditSelected(DocumentEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var intent = editor.CaptureSelectedAnnotation();
        return new(editor, intent, false, editor.ActivePage!.Geometry);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Один из четырёх режимов создания прежней системы; ввод диалога не может изменить вид или идентификатор.</summary>
    public EditingAnnotationKind Kind => captured.Mark.Kind;
    /// <summary>Указывает, создаёт ли подтверждение Add вместо Edit; не доказывает наличие текущего разрешения записи.</summary>
    public bool IsCreating => creating;
    /// <summary>Элементы управления текстом относятся только к обычному тексту и заметкам.</summary>
    public bool HasText => Kind is EditingAnnotationKind.Text or EditingAnnotationKind.Note;
    /// <summary>Основные цвет и непрозрачность задают заливку маркера, линию рамки или фон заметки.</summary>
    public bool HasPrimaryColor => Kind != EditingAnnotationKind.Text;
    /// <summary>Относительная толщина относится к диалогу рамки; заметки сохраняют существующую или фиксированную при создании толщину.</summary>
    public bool HasThickness => Kind == EditingAnnotationKind.Frame;
    /// <summary>Полные локальные метаданные необязательного отдельного просмотра, скрываемые после смены области, подтверждения или отмены; не владеют ресурсами оформления.</summary>
    public EditingAnnotation? Draft => Active && IsCurrent ? DraftValue : null;
    /// <summary>Последний синхронный локальный ввод текста; View также ограничивает редактор допустимым числом символов Domain.</summary>
    /// <remarks>NUL may remain visible as invalid draft input, but confirmation is disabled. Excess length
    /// is refused before retention rather than truncated, and document contents never enter diagnostic text.</remarks>
    public string Text
    {
        get => Active && IsCurrent ? text ?? "" : "";
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!HasText || value.Length > DocumentEditingState.MaximumAnnotationTextCharacters)
                throw new ArgumentException("Invalid annotation text input.", nameof(value));
            if (!Active || !IsCurrent || text == value) return;
            text = value; Changed();
        }
    }
    /// <summary>Упакованное основное оформление ARGB; обновление точно сохраняет все остальные поля стиля.</summary>
    public uint PrimaryColor
    {
        get => Active && IsCurrent ? style.PrimaryColor : 0;
        set { if (!Active || !IsCurrent || !HasPrimaryColor || value == style.PrimaryColor) return; if ((value & 0xFFFFFFu) != (style.PrimaryColor & 0xFFFFFFu)) primaryRgbInput = null; style = style with { PrimaryColor = value }; Changed(); }
    }
    /// <summary>Основной регулятор альфа-канала, независимый от RGB и не связанный с разрешениями или правилами вывода.</summary>
    public byte PrimaryOpacity
    {
        get => (byte)(PrimaryColor >> 24);
        set => PrimaryColor = (style.PrimaryColor & 0x00FFFFFFu) | ((uint)value << 24);
    }
    /// <summary>Цвет текста; явные изменения воспроизводят непрозрачный текст прежней системы, а нетронутый исходный альфа-канал сохраняется.</summary>
    public uint TextColor
    {
        get => Active && IsCurrent ? style.SecondaryColor : 0;
        set
        {
            if (!Active || !IsCurrent || !HasText) return;
            uint opaque = value | 0xFF000000u;
            if (opaque == style.SecondaryColor) return;
            textRgbInput = null;
            style = style with { SecondaryColor = opaque }; Changed();
        }
    }
    /// <summary>Переносимый выбор размера шрифта в пунктах; фактическую поддержку шрифта доказывает собственный модуль записи, а не этот диалог.</summary>
    public EditingAnnotationFont? Font
    {
        get => Active && IsCurrent ? style.Font : null;
        set
        {
            if (!Active || !IsCurrent || !HasText) return;
            ArgumentNullException.ThrowIfNull(value); value.Validate();
            if (value == style.Font) return;
            if (value.Family != style.Font?.Family) fontFamilyInput = null;
            if (value.PointSize != style.Font?.PointSize) fontSizeInput = null;
            style = style with { Font = value }; Changed();
        }
    }
    /// <summary>Отображаемая толщина рамки в тысячных долях короткой стороны исходной сетки, ограничиваемая только при открытии.</summary>
    /// <remarks>Reading this rounded value never changes original width. An explicit setter applies the
    /// legacy truncation/two-pixel minimum; PDF stores the result in native points, raster in source pixels.</remarks>
    public int RelativeThickness
    {
        get => relativeThickness;
        set
        {
            if (!HasThickness || value is < 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(value));
            if (!Active || !IsCurrent) return;
            double width = SourceWidth(value, thicknessBasePixels, sourceUnitsPerPixel);
            if (relativeThickness == value && style.LineWidth == width) return;
            relativeThickness = value; style = style with { LineWidth = width }; Changed();
        }
    }
    /// <summary>Подтверждение актуально, локально допустимо и принято наблюдаемой командой владеющего редактора.</summary>
    public bool CanConfirm => Active && IsCurrent && ValidationMessage.Length == 0 && Command.CanExecute(Intent);
    /// <summary>Зафиксированная область изменилась; требуется повторное открытие вместо незаметного переназначения диалога.</summary>
    public bool IsInvalidated => invalidated || !disposed && !IsCurrent;
    /// <summary>Явная отмена или закрытие, отличные от успешного подтверждения.</summary>
    public bool IsCancelled => cancelled;
    /// <summary>Подтверждение или отмена завершили локальный диалог; сохранение базы данных или файла не подразумевается.</summary>
    public bool IsCompleted => completed;
    /// <summary>Безопасное объяснение проверки или области без пользовательского содержимого.</summary>
    public string Status => IsInvalidated ? "Страница или права изменились. Откройте диалог заметки заново." : ValidationMessage;

    /// <summary>Передаёт одно полное намерение, привязанное к версии; вызывающий код отвечает за наблюдение завершения команды редактора.</summary>
    /// <remarks>No owner mutation or author attribution occurs here. Failure leaves the dialog unconfirmed.
    /// Successful transfer resolves it exactly once, including the last input without deferred timer ticks.</remarks>
    public bool TryAccept(out EditorAnnotationIntent? intent)
    {
        intent = null;
        if (!CanConfirm) { Changed(); return false; }
        intent = Intent; completed = true; editor.PropertyChanged -= EditorChanged; Changed(); return true;
    }
    /// <summary>Завершает без изменения общего графа, записи истории, признака изменений или очистки собственных ресурсов.</summary>
    public void Cancel()
    {
        if (completed || disposed) return;
        cancelled = true; completed = true; editor.PropertyChanged -= EditorChanged; Changed();
    }

    private AsyncUiCommand Command => creating ? editor.AddAnnotationCommand : editor.EditAnnotationCommand;
    private EditingAnnotation DraftValue => captured.Mark with { Style = style, Text = text };
    private EditorAnnotationIntent Intent => captured with { Mark = DraftValue };
    private bool Active => !disposed && !invalidated && !completed;
    /// <summary>Также проверяет немедленную публикацию владельца через ActiveAnnotations до отложенного индексирования представления.</summary>
    private bool IsCurrent => editor.IsCurrentAnnotationIntent(captured.Page, captured.Revision) &&
        (creating || editor.SelectedAnnotation?.Id == captured.Mark.Id);
    private string ValidationMessage
    {
        get
        {
            if (!Active) return "";
            if (HasInvalidStyleInput) return "Проверьте семейство, размер шрифта и RGB-цвет (6 шестнадцатеричных цифр).";
            try { DraftValue.Validate(); return ""; }
            catch (ArgumentException) { return "Проверьте текст и параметры заметки."; }
        }
    }
    /// <summary>Делает недействительными только реальные изменения области; временно занятая команда не переназначает и не стирает локальный ввод черновика.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Active) return;
        if (!IsCurrent) { invalidated = true; editor.PropertyChanged -= EditorChanged; }
        Changed();
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Отсоединяет заимствованный обработчик редактора; View отбрасывает эту ограниченную модель метаданных при закрытии.</summary>
    public void Dispose()
    {
        if (disposed) return;
        Cancel(); disposed = true; editor.PropertyChanged -= EditorChanged;
    }
}
