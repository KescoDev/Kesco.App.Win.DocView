using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Source save-checkbox transitions, separate from settings persistence and post-save actions.</summary>
public sealed partial class DocumentSaveViewModel
{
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
