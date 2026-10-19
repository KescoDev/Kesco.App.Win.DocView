using System.Windows.Controls;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private readonly ComboBox messagePlacement;
    private WorkspaceDisplayViewModel? preferences;
    private Task placementChanges = Task.CompletedTask;
    private readonly LatestOperation placementUpdates = new();
    private bool restoringPreference;

    /// <summary>Восстанавливает только представление нового окна без затрагивания подписок и навигации существующих окон.</summary>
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
        bool persist = !restoringPreference;
        controller.RequestMessagePosition(position);
        return placementChanges = placementUpdates.RunAsync(async token =>
        { await controller.SetMessagePositionAsync(position,token); return position; },
            latest => { if(!closing && persist && preferences is { } owner) owner.SetLayout(owner.Current.Layout with {SubWindowMessagePlacement=latest}); },
            error => logger.LogWarning("Document layout operation failed ({ExceptionType})",error.GetType().Name),_=>{});
    }
    private async Task InitializeWithPreferencesAsync()
    {
        await placementChanges;
        if (!closing) await controller.RefreshAsync();
    }
}
