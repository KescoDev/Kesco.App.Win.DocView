using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Owned opaque local source choice and initial output hint; no filename enters portable presentation state.</summary>
/// <remarks>The dialog retains Registration until preparation consumes it or the submitted action actually ends.
/// Disposing it before admission could unregister the source. Disposal never deletes the user's original file.</remarks>
public sealed record DocumentSavePickedSource(IEditingImportRegistration Registration, EditingOutputFormat SuggestedFormat)
{
    /// <summary>Excludes registration implementation details from accidental record diagnostics.</summary>
    public override string ToString() => nameof(DocumentSavePickedSource);
}

/// <summary>Owned desktop interaction ports for source AddDBDoc selection and explicit creation warnings.</summary>
/// <remarks>WPF/Avalonia adapters own their child dialogs, honor caller cancellation/deadlines and return only
/// after actual close. No file decoding, SQL or save synchronization belongs in these UI interactions.</remarks>
public interface IDocumentSaveInteraction
{
    /// <summary>Returns one registered user choice, or null after explicit cancel; caller owns its registration.</summary>
    Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token);
    /// <summary>Confirms exactly the captured warning list; false/cancel never authorizes a save.</summary>
    Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token);
}

/// <summary>Observable new-document dialog phases; unknown dispatch is a distinct state with recovery-only actions.</summary>
public enum DocumentSaveDialogState
{
    /// <summary>Idle raw input may change; no review or dispatch is running.</summary>
    Editing,
    /// <summary>Original settings/template/current type defaults are being loaded by this dialog.</summary>
    LoadingDefaults,
    /// <summary>Original Similar metadata is being read for the reviewed creation candidate.</summary>
    FindingSimilar,
    /// <summary>One owned cancellable picker is awaiting an explicit local source.</summary>
    ChoosingSource,
    /// <summary>Current creation facts and normalized candidate are being checked.</summary>
    Reviewing,
    /// <summary>Only this captured warning list is awaiting explicit acceptance.</summary>
    Confirming,
    /// <summary>The single accepted coordinator action owns preparation and possible dispatch.</summary>
    Saving,
    /// <summary>Unknown or partial result; input/new dispatch is blocked and exact recovery is available.</summary>
    ReconciliationRequired,
    /// <summary>Known operation observations are being read without replay.</summary>
    Recovering,
    /// <summary>Expected backend, physical content and all required steps are confirmed.</summary>
    Completed,
    /// <summary>Owner cancellation and command/source-registration drain completed.</summary>
    Closed,
    /// <summary>Requisites were captured for an outer acquisition owner; no file save was submitted by this dialog.</summary>
    Captured
}
