using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached marker/frame/text/note dialog state shared by TIFF and PDF editing views.</summary>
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

    /// <summary>Captures a new source-space mark with legacy defaults; inspection must already be complete.</summary>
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

    /// <summary>Captures the complete selected editable mark without changing its colour/font/width or source identity.</summary>
    /// <exception cref="InvalidOperationException">The selection is unavailable, stale or read-only.</exception>
    public static EditorAnnotationDialogViewModel EditSelected(DocumentEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var intent = editor.CaptureSelectedAnnotation();
        return new(editor, intent, false, editor.ActivePage!.Geometry);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>One of the four legacy authoring modes; neither kind nor identity can be changed by dialog input.</summary>
    public EditingAnnotationKind Kind => captured.Mark.Kind;
    /// <summary>Whether confirmation produces Add instead of Edit; it is not proof of current write permission.</summary>
    public bool IsCreating => creating;
    /// <summary>Text controls belong only to plain text and notes.</summary>
    public bool HasText => Kind is EditingAnnotationKind.Text or EditingAnnotationKind.Note;
    /// <summary>Primary colour/opacity controls represent marker fill, frame stroke or note background.</summary>
    public bool HasPrimaryColor => Kind != EditingAnnotationKind.Text;
    /// <summary>Relative thickness belongs to the frame dialog; notes keep their existing/fixed creation width.</summary>
    public bool HasThickness => Kind == EditingAnnotationKind.Frame;
    /// <summary>Complete local metadata for optional detached preview, hidden after scope change/confirmation/cancel; owns no appearance resources.</summary>
    public EditingAnnotation? Draft => Active && IsCurrent ? DraftValue : null;
    /// <summary>Last synchronous local text input; the View also limits its editor to the Domain character budget.</summary>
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
    /// <summary>Packed ARGB primary appearance; updating it preserves every other style field exactly.</summary>
    public uint PrimaryColor
    {
        get => Active && IsCurrent ? style.PrimaryColor : 0;
        set { if (!Active || !IsCurrent || !HasPrimaryColor || value == style.PrimaryColor) return; if ((value & 0xFFFFFFu) != (style.PrimaryColor & 0xFFFFFFu)) primaryRgbInput = null; style = style with { PrimaryColor = value }; Changed(); }
    }
    /// <summary>Primary alpha slider, independent of RGB and unrelated to permissions or output policy.</summary>
    public byte PrimaryOpacity
    {
        get => (byte)(PrimaryColor >> 24);
        set => PrimaryColor = (style.PrimaryColor & 0x00FFFFFFu) | ((uint)value << 24);
    }
    /// <summary>Text foreground; explicit changes reproduce legacy opaque text, while untouched source alpha is retained.</summary>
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
    /// <summary>Portable point-size font choice; the native writer, not this dialog, proves actual font capability.</summary>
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
    /// <summary>Displayed frame width in thousandths of the shorter source-grid side, clamped only when opening.</summary>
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
    /// <summary>Confirmation is current, locally valid and accepted by the owning observed editor command.</summary>
    public bool CanConfirm => Active && IsCurrent && ValidationMessage.Length == 0 && Command.CanExecute(Intent);
    /// <summary>The captured scope changed; reopening is required rather than silently retargeting this dialog.</summary>
    public bool IsInvalidated => invalidated || !disposed && !IsCurrent;
    /// <summary>Explicit Cancel/close, distinct from successful confirmation.</summary>
    public bool IsCancelled => cancelled;
    /// <summary>Confirmation or cancellation resolved this local dialog; no DB/file save is implied.</summary>
    public bool IsCompleted => completed;
    /// <summary>Safe validation/scope explanation that contains no user-entered content.</summary>
    public string Status => IsInvalidated ? "Страница или права изменились. Откройте диалог заметки заново." : ValidationMessage;

    /// <summary>Transfers one complete revision-bound intent; the caller owns observing the editor command's completion.</summary>
    /// <remarks>No owner mutation or author attribution occurs here. Failure leaves the dialog unconfirmed.
    /// Successful transfer resolves it exactly once, including the last input without deferred timer ticks.</remarks>
    public bool TryAccept(out EditorAnnotationIntent? intent)
    {
        intent = null;
        if (!CanConfirm) { Changed(); return false; }
        intent = Intent; completed = true; editor.PropertyChanged -= EditorChanged; Changed(); return true;
    }
    /// <summary>Resolves without any shared graph mutation, history entry, dirty change or native cleanup.</summary>
    public void Cancel()
    {
        if (completed || disposed) return;
        cancelled = true; completed = true; editor.PropertyChanged -= EditorChanged; Changed();
    }

    private AsyncUiCommand Command => creating ? editor.AddAnnotationCommand : editor.EditAnnotationCommand;
    private EditingAnnotation DraftValue => captured.Mark with { Style = style, Text = text };
    private EditorAnnotationIntent Intent => captured with { Mark = DraftValue };
    private bool Active => !disposed && !invalidated && !completed;
    /// <summary>Also checks the owner's immediate publication through ActiveAnnotations, before delayed view indexing.</summary>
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
    /// <summary>Invalidates only true scope changes; a temporary busy command does not retarget or erase local draft input.</summary>
    private void EditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Active) return;
        if (!IsCurrent) { invalidated = true; editor.PropertyChanged -= EditorChanged; }
        Changed();
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));

    /// <summary>Detaches the borrowed editor listener; the View discards this bounded metadata model on close.</summary>
    public void Dispose()
    {
        if (disposed) return;
        Cancel(); disposed = true; editor.PropertyChanged -= EditorChanged;
    }
}
