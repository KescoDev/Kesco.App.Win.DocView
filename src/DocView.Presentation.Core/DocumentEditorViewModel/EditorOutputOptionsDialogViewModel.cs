using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Detached checked-value selection for one already captured output-options action.</summary>
/// <remarks>The editor surface captures targets/revision before opening its dialog. Checkboxes change
/// only this local mask; acceptance never recaptures pages. No requests/history/files are created here.
/// The View owns disposal; a stale revision disables OK and the owner command still rechecks authority.</remarks>
public sealed class EditorOutputOptionsDialogViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly DocumentEditorViewModel editor;
    private readonly EditorOutputOptionsIntent capture;
    private bool color = true, annotations = true, stamps = true, format = true, completed, disposed;
    /// <summary>Registers one borrowed-editor listener without changing any graph value.</summary>
    public EditorOutputOptionsDialogViewModel(DocumentEditorViewModel editor, EditorOutputOptionsIntent capture)
    {
        this.editor = editor ?? throw new ArgumentNullException(nameof(editor)); this.capture = capture ?? throw new ArgumentNullException(nameof(capture));
        color = capture.Options.Color is not null; annotations = capture.Options.Annotations is not null;
        stamps = capture.Options.Stamps is not null; format = capture.Options.Format is not null;
        editor.PropertyChanged += Changed;
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Include the captured colour value, without replacing original/source colour metadata.</summary>
    public bool Color { get => color; set { color = value; Changed(); } }
    /// <summary>Include the captured annotation output policy, unrelated to visibility.</summary>
    public bool Annotations { get => annotations; set { annotations = value; Changed(); } }
    /// <summary>Include the captured stamp output policy, without granting DB-stamp authority.</summary>
    public bool Stamps { get => stamps; set { stamps = value; Changed(); } }
    /// <summary>Include the captured document format as part of the same history action.</summary>
    public bool Format { get => format; set { format = value; Changed(); } }
    private EditorOutputOptionsIntent Intent => capture with
    {
        Options = new(color ? capture.Options.Color : null,
        annotations ? capture.Options.Annotations : null, stamps ? capture.Options.Stamps : null, format ? capture.Options.Format : null)
    };
    /// <summary>At least one selected value and the original current revision are required.</summary>
    public bool CanConfirm => !disposed && !completed && editor.ApplyOutputOptionsCommand.CanExecute(Intent);
    /// <summary>Safe dialog feedback; no source filenames, annotation labels or native errors.</summary>
    public string Status => disposed || completed ? "" : !Intent.Options.HasChoices ? "Выберите хотя бы один параметр." :
        CanConfirm ? "" : "Редактор занят или страница изменилась. При изменении откройте диалог заново.";
    /// <summary>Returns the original capture with the local mask; the caller owns the subsequent observed command.</summary>
    public bool TryAccept(out EditorOutputOptionsIntent? result)
    {
        result = null; if (!CanConfirm) return false; result = Intent; completed = true; Changed(); return true;
    }
    private void Changed(object? sender = null, PropertyChangedEventArgs? args = null)
    { if (!disposed) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancel/close releases the listener only; it never applies output choices.</summary>
    public void Dispose() { if (disposed) return; disposed = true; editor.PropertyChanged -= Changed; }
}
