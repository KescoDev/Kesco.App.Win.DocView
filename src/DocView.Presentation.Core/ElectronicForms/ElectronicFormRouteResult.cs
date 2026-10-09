using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Observed route outcome, independent of a window being visible or a server form being saved.</summary>
public enum ElectronicFormRouteState
{
    /// <summary>No completed request.</summary>
    Pending,
    /// <summary>Actual configured editor navigation completed; persistence is not inferred.</summary>
    EditorOpened,
    /// <summary>Fresh authorized persisted form was selected in its captured viewer.</summary>
    SelectedPersisted,
    /// <summary>A current authorized chooser requires an explicit selection.</summary>
    ChoiceRequired,
    /// <summary>Current document/contract authority was denied.</summary>
    Denied,
    /// <summary>Captured facts changed.</summary>
    Conflict,
    /// <summary>No contract or allowed configured route is available.</summary>
    Unavailable,
    /// <summary>Caller or owned window cancelled the route.</summary>
    Cancelled,
    /// <summary>The finite initialization deadline elapsed.</summary>
    TimedOut,
    /// <summary>Route/owned browser failed; save receipt is unaffected.</summary>
    Failed
}

/// <summary>Typed completed route observation; editor opening never becomes persisted-form confirmation.</summary>
public sealed record ElectronicFormRouteResult(ElectronicFormRouteState State)
{
    /// <summary>Route initialized successfully, possibly awaiting explicit contract choice.</summary>
    public bool Accepted => State is ElectronicFormRouteState.EditorOpened or ElectronicFormRouteState.SelectedPersisted or ElectronicFormRouteState.ChoiceRequired;
    /// <summary>Only a fresh persisted-form read/selection confirms this fact.</summary>
    public bool PersistedFormConfirmed => State == ElectronicFormRouteState.SelectedPersisted;
    /// <summary>Maps an optional route failure without undoing or replaying the native Save.</summary>
    public DocumentSaveIssue SaveIssue => State switch
    {
        ElectronicFormRouteState.EditorOpened or ElectronicFormRouteState.SelectedPersisted or ElectronicFormRouteState.ChoiceRequired => DocumentSaveIssue.None,
        ElectronicFormRouteState.Denied => DocumentSaveIssue.Denied,
        ElectronicFormRouteState.Conflict => DocumentSaveIssue.Conflict,
        ElectronicFormRouteState.Cancelled => DocumentSaveIssue.Cancelled,
        ElectronicFormRouteState.TimedOut => DocumentSaveIssue.TimedOut,
        ElectronicFormRouteState.Unavailable => DocumentSaveIssue.CapabilityUnavailable,
        _ => DocumentSaveIssue.DependencyFailed
    };
}

/// <summary>Captured continuation evidence separating window registration, initialization, route and server persistence.</summary>
public sealed record CommittedSaveFormResult(CommittedSaveFormHandoff Capture, bool OwnershipRegistered, ElectronicFormRouteResult Route);
