using DocView.Domain;

namespace DocView.Application;

/// <summary>Владеет исходным шаблоном сохранения внутри процесса на время работы приложения, заменяя статические поля TemplateClass.</summary>
/// <remarks>Composition shares one native-session instance across save windows. Call only after required save completion
/// with the captured request/result; review, preparation, recovery without input and simulator results do not update it.
/// No DB/file/logging effects. A short lock publishes all fields together in completion order; no callbacks run under it.</remarks>
public sealed class DocumentSaveTemplateSession
{
    // Protects atomic snapshot publication across concurrently completed save dialogs.
    private readonly object sync = new();
    private DocumentSaveTemplate? snapshot;

    /// <summary>Неизменный снимок, заимствованный новым диалогом сохранения; null означает первоначально снятый флажок шаблона.</summary>
    public DocumentSaveTemplate? Snapshot { get { lock (sync) return snapshot; } }

    /// <summary>Запоминает или очищает шаблон только для полного реального результата именно этой зафиксированной операции.</summary>
    /// <returns>False for partial/unknown/simulator results; the existing template remains unchanged.</returns>
    public bool RecordCompleted(DocumentSaveRequest request, DocumentSaveResult result, bool remember)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(result); request.Validate();
        if (result.OperationId != request.OperationId || !result.CanCheckpointNativeSource) return false;
        DocumentSaveTemplate? value = null;
        if (remember)
        {
            value = new(request.Intent.Properties.Values.TypeId, request.Intent.Properties.Values.Date, request.Intent.Properties.EditablePersonIds);
            value.Validate();
        }
        lock (sync) snapshot = value;
        return true;
    }
}
