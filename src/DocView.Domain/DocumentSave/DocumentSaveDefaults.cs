using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Original process-local save template: type, optional date and ordered persons, never document contents.</summary>
/// <remarks>Applied to a detached new-document draft by B13; name/number/description/protection remain its own choices.
/// This is neither persisted SQL template data nor permission to create a document.</remarks>
public sealed record DocumentSaveTemplate(int TypeId, DateOnly? Date, ImmutableArray<int> PersonIds)
{
    /// <summary>Rejects malformed session state without guessing an existing type/person or loading their captions.</summary>
    public void Validate()
    {
        if (TypeId <= 0 || Date is { Year: < 1753 } || PersonIds.IsDefaultOrEmpty || PersonIds.Length > 1024 ||
            PersonIds.Any(value => value <= 0) || PersonIds.Distinct().Count() != PersonIds.Length)
            throw new ArgumentException("Invalid save template.");
    }

    /// <summary>Returns a new draft with template fields only; current type/person facts still require review.</summary>
    public DocumentPropertyDraft Apply(DocumentPropertyDraft draft)
    {
        Validate(); ArgumentNullException.ThrowIfNull(draft); ArgumentNullException.ThrowIfNull(draft.Values);
        return draft with { Values = draft.Values with { TypeId = TypeId, Date = Date }, EditablePersonIds = PersonIds };
    }
}

/// <summary>Stored optional save choices, distinct from forced message state for the current acquisition route.</summary>
public sealed record DocumentSavePreferences(bool AddToWork, bool OpenSaved, bool SendMessage)
{
    /// <summary>Preserves source OpenSaved dependency and forced notification for message-required/no-work saves.</summary>
    public DocumentSaveOptionChoices ForDialog(bool messageRequired) => new(AddToWork, AddToWork && OpenSaved,
        messageRequired || !AddToWork || SendMessage, AddToWork && !messageRequired);
}

/// <summary>Captured visible save options; message preference is written only when that choice was available.</summary>
/// <remarks>CanChooseMessage describes the original checkbox capability, not whether message dispatch is required.
/// The acquisition route owns messageRequired; options do not authorize sending or choose recipients.</remarks>
public sealed record DocumentSaveOptionChoices(bool AddToWork, bool OpenSaved, bool SendMessage, bool CanChooseMessage)
{
    /// <summary>Applies the source Work checkbox event, retaining forced values when Work is checked again.</summary>
    /// <remarks>Used by B13 portable dialog state. Unchecking Work clears navigation and forces notification;
    /// rechecking enables choices without restoring an older preference. No preference or provider write occurs.</remarks>
    public DocumentSaveOptionChoices ChangeWork(bool value, bool messageRequired)
    {
        Validate();
        return new(value, value && OpenSaved, messageRequired || !value || SendMessage, value && !messageRequired);
    }

    /// <summary>Accepts navigation only while Work is selected; disabled controls cannot introduce an invalid choice.</summary>
    public DocumentSaveOptionChoices ChangeOpenSaved(bool value)
    { Validate(); return this with { OpenSaved = AddToWork && value }; }

    /// <summary>Accepts notification changes only when the source checkbox permits them.</summary>
    public DocumentSaveOptionChoices ChangeSendMessage(bool value)
    { Validate(); return this with { SendMessage = CanChooseMessage ? value : SendMessage }; }

    /// <summary>Checks source dependencies before preferences or optional follow-ups consume the snapshot.</summary>
    public void Validate()
    {
        if (OpenSaved && !AddToWork || CanChooseMessage && !AddToWork || !CanChooseMessage && !SendMessage)
            throw new ArgumentException("Invalid save options.");
    }
}
