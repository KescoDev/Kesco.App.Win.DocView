namespace DocView.Domain;

/// <summary>Immutable source save-dialog continuation choices, distinct from required file/metadata completion.</summary>
/// <remarks>Captured once by B13 Presentation. ReturnToSource preserves the source Yes-handler contract; normal
/// active AddDBDoc uses OK. Remember=false clears the session template after a verified native completion.
/// These flags grant no rights to Work, messages or form persistence; owning ports recheck current authority.</remarks>
public sealed record DocumentSavePostSaveOptions(DocumentSaveOptionChoices Choices, bool RememberTemplate,
    bool OpenInNewWindow, bool CreateElectronicForm, bool CreateSlaveElectronicForm, bool ReturnToSource = false)
{
    /// <summary>Whether the source continuation executes Work/message/new-window/ordinary-form actions.</summary>
    public bool ContinueOnDesktop => !ReturnToSource;
    /// <summary>Original message suppression for a slave form; no recipient or send permission is inferred.</summary>
    public bool OfferMessage => ContinueOnDesktop && Choices.SendMessage && !CreateSlaveElectronicForm;
    /// <summary>Original forced-dialog rule: lack of AddToWork, independently of checkbox enablement.</summary>
    public bool ForceMessage => !Choices.AddToWork;
    /// <summary>Rejects an invalid captured checkbox dependency without IO or changing any choice.</summary>
    public void Validate()
    { ArgumentNullException.ThrowIfNull(Choices); Choices.Validate(); }
}
