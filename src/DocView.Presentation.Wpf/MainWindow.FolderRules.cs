using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly Func<WorkFolderKey, string, FolderRulesController>? folderRulesFactory;
    private readonly System.Windows.Controls.Button folderRulesCommand;
    private bool CanOpenFolderRules => !closing && workspace.IsWork && workWindow is null && catalogDialog is null &&
        folderController.ActiveEditor is null && history?.IsBusy != true && model.ReadMarks?.IsBusy != true &&
        folderRulesFactory is not null && model.SelectedFolder is { CanManageWork: true, Key.FolderId: not null };

    /// <summary>Captures the selected authorized destination and owns rule windows until queue/children drain.</summary>
    private async Task OpenFolderRulesAsync()
    {
        if (!CanOpenFolderRules || model.SelectedFolder is not { } selected) return;
        var controller = folderRulesFactory!(selected.Key, selected.Name);
        var view = new FolderRulesWindow(controller,
            (kind, value) => lookupFactory(kind, value, LookupValueFormat.Ids, false),
            (owner, text, token) => searchWorkflow is null ? Task.FromException<DocumentDetails?>(new NotSupportedException("Document chooser unavailable.")) :
                searchWorkflow.ChooseFolderRuleDocumentAsync(owner, OwnEmployeeId ?? selected.Key.EmployeeId, text, token)) { Owner = this };
        workWindow = view; UpdateState();
        try { await view.ShowAsync(); }
        finally
        {
            await view.CloseOwnedAsync(); workWindow = null;
            if (!closing && controller.NeedsWorkspaceRefresh) await workspace.RefreshAsync();
            if (!closing) UpdateState();
        }
    }
}
