using DocView.Domain;

namespace DocView.Application;

/// <summary>Application-lifetime owner of the original process-local save template, replacing TemplateClass static fields.</summary>
/// <remarks>Composition shares one native-session instance across save windows. Call only after required save completion
/// with the captured request/result; review, preparation, recovery without input and simulator results do not update it.
/// No DB/file/logging effects. A short lock publishes all fields together in completion order; no callbacks run under it.</remarks>
public sealed class DocumentSaveTemplateSession
{
    // Protects atomic snapshot publication across concurrently completed save dialogs.
    private readonly object sync = new();
    private DocumentSaveTemplate? snapshot;

    /// <summary>Immutable snapshot borrowed by a newly opened save dialog; null means the template checkbox starts unchecked.</summary>
    public DocumentSaveTemplate? Snapshot { get { lock (sync) return snapshot; } }

    /// <summary>Remembers/clears template only for a complete native result of exactly this captured operation.</summary>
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
