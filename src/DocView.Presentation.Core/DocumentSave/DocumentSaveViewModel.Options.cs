using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Source save-checkbox transitions, separate from settings persistence and post-save actions.</summary>
public sealed partial class DocumentSaveViewModel
{
    /// <summary>Desktop window intent is available only for a normal editable continuation, never source-only Return.</summary>
    public bool CanChooseOpenInNewWindow => CanEdit && PostSave is { ContinueOnDesktop: true };

    /// <summary>Session template intent requires an existing editable options capture; this flag performs no persistence.</summary>
    public bool CanChooseRememberTemplate => CanEdit && PostSave is not null;

    /// <summary>Captures the original independent new-window choice; actual authority is rechecked after native completion.</summary>
    public void ChooseOpenInNewWindow(bool value)
    {
        if (!CanChooseOpenInNewWindow || PostSave is not { } plan) return;
        UpdatePostSave(plan with { OpenInNewWindow = value });
    }

    /// <summary>Captures session-only remember/clear intent without storing current fields or starting a follow-up.</summary>
    public void ChooseRememberTemplate(bool value)
    {
        if (!CanChooseRememberTemplate || PostSave is not { } plan) return;
        UpdatePostSave(plan with { RememberTemplate = value });
    }

    /// <summary>The source navigation checkbox is available only for an editable Work save.</summary>
    public bool CanChooseOpenSaved => CanEdit && PostSave is { Choices.AddToWork: true };

    /// <summary>The acquisition and Work selection determine whether notification is a user choice.</summary>
    public bool CanChooseSendMessage => CanEdit && PostSave is { Choices.CanChooseMessage: true };

    /// <summary>Applies the source Work event without reloading preferences or restoring earlier checkbox values.</summary>
    public void ChooseAddToWork(bool value)
    {
        if (!CanEdit || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeWork(value, defaults.MessageRequired) });
    }

    /// <summary>Captures the enabled navigation intent; disabled input cannot turn navigation on.</summary>
    public void ChooseOpenSaved(bool value)
    {
        if (!CanChooseOpenSaved || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeOpenSaved(value) });
    }

    /// <summary>Captures a notification choice only when source acquisition rules permit editing it.</summary>
    public void ChooseSendMessage(bool value)
    {
        if (!CanChooseSendMessage || PostSave is not { } plan) return;
        UpdatePostSave(plan with { Choices = plan.Choices.ChangeSendMessage(value) });
    }
}
