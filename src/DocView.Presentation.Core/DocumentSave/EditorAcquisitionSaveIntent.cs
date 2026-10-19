using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Borrowed unarchived draft/revision and SaveAll recipe for the common new-document review.</summary>
/// <remarks>The original registered fax supplies defaults and association identity; edited bytes are prepared
/// only by its actual shared owner. Capture performs no IO, grants no permission and transfers no lease.
/// Explicit fragments/subsets/remainders are unavailable until their acquisition contract is assigned.</remarks>
public sealed record EditorAcquisitionSaveIntent(EditedAcquiredFaxDocumentSaveSource Source, DocumentSaveSelection Selection)
{
    /// <summary>Validates finite capture shape before any review or output; an empty page list means all included pages.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Selection);
        Source.Validate(); Selection.Validate();
        if (!Selection.ClientPageIndices.IsEmpty || !Selection.EditingPages.IsEmpty ||
            Selection.Fragment is not null || Selection.RetainPageRemainder)
            throw new ArgumentException("Acquisition editing supports SaveAll only.");
    }

    /// <summary>Excludes original fax metadata and document fingerprints from record diagnostics.</summary>
    public override string ToString() => nameof(EditorAcquisitionSaveIntent);
}
