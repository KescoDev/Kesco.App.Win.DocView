using System.Windows.Controls;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private readonly ComboBox messagePlacement;
    private WorkspaceDisplayViewModel? preferences;
    private Task placementChanges = Task.CompletedTask;
    private int placementRevision;
    private bool restoringPreference;

    /// <summary>Restores only this new window's presentation; no existing window subscriptions or navigation.</summary>
    internal void AttachPreferences(WorkspaceDisplayViewModel owner)
    {
        if (closing || preferences is not null) return;
        preferences = owner;
        restoringPreference = true;
        try { messagePlacement.SelectedIndex = owner.Current.Layout.SubWindowMessagePlacement; }
        finally { restoringPreference = false; }
    }
    private Task ChangeMessagePlacementAsync(int position)
    {
        if (closing || position is < 0 or > 2) return Task.CompletedTask;
        int revision = ++placementRevision;
        var previous = placementChanges;
        return placementChanges = ChangePlacementCoreAsync(previous, position, revision, !restoringPreference);
    }
    private async Task ChangePlacementCoreAsync(Task previous, int position, int revision, bool persist)
    {
        await Task.Yield(); // Install task ownership before synchronous message/display callbacks.
        await previous;
        if (closing || revision != placementRevision) return;
        try
        {
            await controller.SetMessagePositionAsync(position);
            if (!closing && persist && revision == placementRevision && preferences is { } owner)
                owner.SetLayout(owner.Current.Layout with { SubWindowMessagePlacement = position });
        }
        catch (Exception error) { logger.LogWarning("Document layout operation failed ({ExceptionType})", error.GetType().Name); }
    }
    private async Task InitializeWithPreferencesAsync()
    {
        await placementChanges;
        if (!closing) await controller.RefreshAsync();
    }
}
