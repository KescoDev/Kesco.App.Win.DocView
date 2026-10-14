using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private DocumentMenuWorkAdmission60? menuWork60;

    internal void ConfigureMenuWork60(WorkBatchService service)
    {
        Dispatcher.VerifyAccess();
        if (workspaceStartup is not null || menuWork60 is not null) throw new InvalidOperationException("Configure work menus once before startup.");
        menuWork60 = new(service);
        documentMenuWorkService61 = service;
    }

    internal bool? CaptureWorkMembership60(int documentId) => menuWork60?.Membership(documentId);

    private void AdmitMenuWork60()
    {
        if (closing || initializingWorkspace || workspace.IsExternalFile || workspace.IsBusy || workspace.IsCardBusy)
        { menuWork60?.Select(null, []); return; }
        menuWork60?.Select(shell.OwnEmployeeId, CapturedDocumentIds());
    }

    internal Task OpenCapturedWorkPlacement60Async(IReadOnlyList<int> ids, Func<bool> current)
    {
        var captured = ids.Distinct().Order().ToArray();
        return batchPreparationTask = OpenCapturedWorkPlacementCore60Async(captured, current, false);
    }

    internal Task EndCapturedWork60Async(IReadOnlyList<int> ids, Func<bool> current)
    {
        var captured = ids.Distinct().Order().ToArray();
        return batchPreparationTask = OpenCapturedWorkPlacementCore60Async(captured, current, true);
    }

    private async Task OpenCapturedWorkPlacementCore60Async(int[] captured, Func<bool> current, bool endWork)
    {
        if (closing || workWindow is not null || workViewModel is not null || workBatchFactory is null ||
            shell.OwnEmployeeId is not { } employee || captured.Length is 0 or > WorkBatchService.MaximumDocuments ||
            captured.Any(id => id <= 0) || !current()) return;
        if (!await workspace.PrepareNavigationAsync() || closing || !current() || workWindow is not null || workViewModel is not null) return;
        var operation = workBatchFactory(new WorkFolderKey(employee, null), captured, endWork);
        workViewModel = operation;
        var view = new WorkBatchWindow(operation, logger, messagePreferences?.Current?.ReadOnEndWork ?? 2) { Owner = this };
        workWindow = view;
        view.Closed += async (_, _) =>
        {
            await operation.DisposeAsync();
            if (ReferenceEquals(workWindow, view)) workWindow = null;
            if (ReferenceEquals(workViewModel, operation)) workViewModel = null;
            menuWork60?.Invalidate();
            if (!closing && operation.RequiresOwnerRefresh) await RunAsync(workspace.RefreshAsync);
            UpdateState();
        };
        try { view.Show(); UpdateState(); }
        catch
        {
            await operation.DisposeAsync();
            if (ReferenceEquals(workWindow, view)) workWindow = null;
            if (ReferenceEquals(workViewModel, operation)) workViewModel = null;
            throw;
        }
    }
}
