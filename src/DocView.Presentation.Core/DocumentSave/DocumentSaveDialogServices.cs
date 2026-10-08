using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Borrowed exact local input for requisites capture only; the outer acquisition owns registration and dispatch.</summary>
public sealed record DocumentSaveCaptureSource(Guid OperationId, LocalDocumentSaveSource Source, EditingOutputFormat Format);

/// <summary>Explicit composition of source type/default/Similar services for one new-document save dialog.</summary>
/// <remarks>Native composition supplies its session template and original settings/Similar services.
/// Stand composition supplies independent fixture choices and type reader only, never native numeric identities
/// or native session effects. The view borrows services; their application lifetime is composition-owned.</remarks>
public sealed record DocumentSaveDialogServices(DocumentCreationTypeService Types,
    DocumentSavePreferencesService? Preferences = null, DocumentSaveTemplate? Template = null,
    DocumentCreationSimilarService? Similar = null, bool MessageRequired = false,
    DocumentSaveOptionChoices? StandChoices = null)
{
    /// <summary>Optional capture-only mode; no coordinator submission or synthetic save result is produced by this dialog.</summary>
    public DocumentSaveCaptureSource? CaptureSource { get; init; }
    /// <summary>Capture-only operation for the registered fax below; its outer owner submits through FaxSaveWorkflow.</summary>
    public Guid? CaptureFaxOperationId { get; init; }
    /// <summary>Exact registered unmodified fax source for this review; no picker substitution or owned file lease.</summary>
    public AcquiredFaxDocumentSaveSource? AcquiredFaxSource { get; init; }
    /// <summary>Rejects mixed native/simulator composition before any preference, file or provider operation.</summary>
    public void Validate(DocumentSaveBackend backend)
    {
        ArgumentNullException.ThrowIfNull(Types); Template?.Validate(); StandChoices?.Validate();
        AcquiredFaxSource?.Validate();
        if (CaptureFaxOperationId is { } faxOperation && (faxOperation == Guid.Empty || AcquiredFaxSource is null || CaptureSource is not null))
            throw new ArgumentException("Invalid requisites-only fax source.");
        if (CaptureSource is { } captured && (captured.OperationId == Guid.Empty || captured.Source?.Selection.Id is not { } id ||
            id == Guid.Empty || !Enum.IsDefined(captured.Format) || AcquiredFaxSource is not null || MessageRequired))
            throw new ArgumentException("Invalid requisites-only source.");
        if (backend == DocumentSaveBackend.SimulatorArchive && (Preferences is not null || Template is not null || Similar is not null) ||
            backend == DocumentSaveBackend.NativeArchive && StandChoices is not null ||
            MessageRequired && StandChoices is { CanChooseMessage: true } ||
            AcquiredFaxSource is not null && (!MessageRequired ||
                (backend == DocumentSaveBackend.SimulatorArchive) != (AcquiredFaxSource.Capture.Facts.Origin is SimulatorDocumentContext)))
            throw new ArgumentException("Mixed save dialog services.");
    }

    /// <summary>Excludes private template and choice values from accidental structured diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveDialogServices);
}
