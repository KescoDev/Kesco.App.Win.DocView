using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Exact borrowed B12 source and detached selected-page output recipe for opening a B13 save dialog.</summary>
/// <remarks>Capturing this value performs no output, IO or mutation. The registry reserves the existing owner
/// only when preparation runs; missing or changed drafts must fail, never reopen or substitute another graph.
/// No lease is transferred to Presentation. Private source metadata must not be formatted into diagnostics.</remarks>
public sealed record EditorArchiveSaveIntent(EditingDocumentSaveSource Source, DocumentSaveSelection Selection)
{
    /// <summary>Builds ordinary replacement of the captured rendition, preserving main/storage/printed facts in its source baseline.</summary>
    public DocumentSaveRequest CreateReplacementRequest(Guid operationId, int actorId, int archiveId, DocumentMergeFacts target)
    {
        Validate(); ArgumentNullException.ThrowIfNull(target); target.Validate();
        var baseline = Source.Baseline;
        if (actorId != baseline.Properties.ActorId || target.Origin != baseline.Origin ||
            !target.Properties.HasSameRevision(baseline.Properties) ||
            target.Images.SingleOrDefault(image => image.ImageId == baseline.Image.ImageId) != baseline.Image ||
            !Selection.EditingPages.IsEmpty || !Selection.ClientPageIndices.IsEmpty || Selection.Fragment is not null ||
            Selection.RetainPageRemainder || Selection.Options is not null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var properties = target.Properties;
        var input = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
            string.IsNullOrEmpty(properties.Values.Number), [.. properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId)]);
        // The legacy reduced FileUpdate matrix sends Main=0 and omits storage/printed arguments.
        // Existing main pointer and associations are checked through the captured source and durable receipt.
        var request = new DocumentSaveRequest(operationId, actorId, baseline.Origin, properties, Source,
            new(DocumentSaveMode.ReplaceImage, archiveId, baseline.Image.DocumentId, baseline.Image.ImageId,
                null, false, null, input), Selection, [], null, []);
        request.Validate(); return request;
    }

    /// <summary>Checks finite capture identity/geometry shape without claiming present source or server authority.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Selection); Selection.Validate();
        if (Source.DraftId == Guid.Empty || Source.GraphRevision < 0 || Source.Baseline is not { Origin: not null, Image: not null, Properties: not null } baseline ||
            baseline.Image.ImageId <= 0 || baseline.Image.DocumentId <= 0 || baseline.Properties.ActorId <= 0 ||
            baseline.Properties.DocumentId != baseline.Image.DocumentId || !Selection.ClientPageIndices.IsEmpty)
            throw new ArgumentException("Invalid editing save capture.");
    }

    /// <summary>Excludes private source metadata from accidental record diagnostics.</summary>
    public override string ToString() => nameof(EditorArchiveSaveIntent);
}
