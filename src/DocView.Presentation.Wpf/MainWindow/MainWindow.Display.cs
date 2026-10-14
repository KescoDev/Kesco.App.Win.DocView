using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly WorkspaceDisplayViewModel display;
    private DocumentListProfile? appliedProfile;
    private bool applyingDisplay, displayReady;
    private DispatcherOperation? pendingLayoutCapture;
    private readonly HashSet<string> pendingLayoutTracks = [];
    private bool lastWindowMaximized = true;

    private static TreeViewItem? FindNavigationItem(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is TreeViewItem item) return item;
            source = source is System.Windows.Media.Visual
                ? System.Windows.Media.VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return null;
    }

    private async Task RunExternalTreeActionAsync(ExternalNavigationNode node)
    {
        if (closing || externalTreeNavigationActive || externalOpening || initializingWorkspace || workspace.IsPreparingNavigation) return;
        externalTreeNavigationActive = true;
        try
        {
            await RunAsync(async () =>
            {
                try { await OpenExternalFoldersAsync(node.Kind, node.ScannerPath); }
                catch (DocView.Application.DeliveryRefusalException error)
                {
                    logger.LogWarning("External tree action refused: {Context}, {Issue}", node.Kind, error.Issue);
                    model.ShowInteractionFailure();
                }
            });
        }
        finally { externalTreeNavigationActive = false; }
    }

    /// <summary>Coalesces completed gestures into one owned capture after the new tracks have been arranged.</summary>
    /// <remarks>DragCompleted precedes WPF layout; reading ActualWidth synchronously can persist the previous size.
    /// Loaded priority follows layout/render. Close flushes the last capture before draining the display queue.</remarks>
    private void QueueLayoutCapture(string track)
    {
        if (!displayReady || closing) return;
        pendingLayoutTracks.Add(track);
        pendingLayoutCapture?.Abort();
        pendingLayoutCapture = Dispatcher.InvokeAsync(() =>
        {
            pendingLayoutCapture = null;
            CaptureLayout();
            pendingLayoutTracks.Clear();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Flushes the last arranged manual state before shutdown disposes the local persistence owner.</summary>
    private void FlushLayoutCapture()
    {
        pendingLayoutCapture?.Abort(); pendingLayoutCapture = null;
        if (!displayReady) return;
        pendingLayoutTracks.Add("Window");
        legacyBody?.UpdateLayout();
        CaptureLayout();
        pendingLayoutTracks.Clear();
    }
    /// <summary>Restores only already-realized tree containers after a refused guard; no timer, source read or eager expansion.</summary>
    private void RestoreTreeSelection(TreeView tree, object? previous, object? rejected)
    {
        restoringTreeSelection = true;
        try
        {
            TreeViewItem? old = null, next = null;
            var pending = new Stack<DependencyObject>(); pending.Push(tree); int remaining = 16384;
            while (pending.TryPop(out var current) && remaining-- > 0)
            {
                if (current is TreeViewItem item)
                {
                    // Action nodes launch dialogs; restoring them would execute the action again.
                    if ((previous is not ExternalNavigationNode || previous is ExternalNavigationNode { ScannerPath: not null }) &&
                        ReferenceEquals(item.DataContext, previous)) old = item;
                    if (ReferenceEquals(item.DataContext, rejected)) next = item;
                }
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(current); i++)
                    pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(current, i));
            }
            next?.SetCurrentValue(TreeViewItem.IsSelectedProperty, false);
            old?.SetCurrentValue(TreeViewItem.IsSelectedProperty, true); old?.BringIntoView();
        }
        finally { restoringTreeSelection = false; }
    }
    private DocumentColumnsWindow? columnsWindow;
    /// <summary>Restores current-page containers from portable selection while suppressing binding-generated commands.</summary>
    private void SyncVisibleSelection()
    {
        if (documents is null || restoringGridSelection || workspace.IsBusy) return;
        var chosen = workspace.VisibleSelection;
        if (chosen.Count == 0 && workspace.Details is { } card && workspace.Documents.FirstOrDefault(x => x.DocumentId == card.DocumentId) is { } current) chosen = [current];
        var actual = documents.SelectedItems.OfType<ArchiveDocumentRow>().ToArray();
        if (actual.Length == chosen.Count && actual.All(row => chosen.Any(value => ReferenceEquals(row, value)))) return;
        restoringGridSelection = true;
        try { documents.SelectedItems.Clear(); foreach (var row in chosen) documents.SelectedItems.Add(row); }
        finally { restoringGridSelection = false; }
    }

    /// <summary>Restores local display state before navigation; model owns message visibility and all asynchronous work.</summary>
    private async Task InitializeDisplayAsync(CancellationToken token)
    {
        await display.InitializeAsync(token); if (closing) return;
        model.ConfigureSort(display.Profile(DocumentListStyle.Work).Sort);
        workspace.Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
        workspace.Search?.ConfigureSort(display.Profile(DocumentListStyle.Found).Sort);
        var layout = display.Current.Layout; messagePlacement = layout.MessagePlacement;
        RestoreWindowPlacement(layout.Window);
        if (legacyBody is not null)
        { legacyBody.ColumnDefinitions[0].Width = new(layout.LeftFraction, GridUnitType.Star); legacyBody.ColumnDefinitions[4].Width = new(1 - layout.LeftFraction, GridUnitType.Star); }
        if (legacyLeft is not null) legacyLeft.RowDefinitions[0].Height = new(layout.TreeHeight);
        displayReady = true; if (model.Messages is { } messages) await messages.SetVisibleAsync(layout.MessagesVisible);
        ApplyMessagePlacement(); ApplyDisplayProfile();
    }
    /// <summary>Applies source-specific columns only when their immutable profile changes; updates sort priorities separately.</summary>
    private void ApplyDisplayProfile()
    {
        if (documents is null || applyingDisplay) return;
        DocumentGridPresentation.Apply(documents);
        var profile = display.Profile(workspace.ListStyle); applyingDisplay = true;
        try
        {
            if (!ReferenceEquals(profile, appliedProfile))
            {
                foreach (var value in profile.Columns.OrderBy(x => x.Position))
                {
                    var column = documents.Columns.Single(x => x.SortMemberPath == value.Field.ToString());
                    column.Width = new(value.Width); column.Visibility = value.Visible ? Visibility.Visible : Visibility.Collapsed; column.DisplayIndex = value.Position;
                }
                appliedProfile = profile;
            }
            foreach (var column in documents.Columns)
            {
                var field = Enum.Parse<DocumentSortField>(column.SortMemberPath); int priority = -1;
                for (int i = 0; i < workspace.Sort.Terms.Count; i++) if (workspace.Sort.Terms[i].Field == field) { priority = i; break; }
                column.CanUserSort = field != DocumentSortField.MessageAt || workspace.IsWork;
                column.SortDirection = priority < 0 ? null : workspace.Sort.Terms[priority].Ascending ?
                    System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending;
                column.Header = DocumentColumnDraft.CaptionFor(field) + (priority < 0 ? "" : $" [{priority + 1}]");
            }
        }
        finally { applyingDisplay = false; }
        ApplyExternalProfile();
    }
    /// <summary>Captures a completed manual column reorder/resize; does not perform file I/O on the event handler.</summary>
    private void CaptureColumns()
    {
        if (!displayReady || applyingDisplay || closing) return;
        var profile = display.Profile(workspace.ListStyle);
        var columns = documents.Columns.Select(column => new DocumentColumnPreference(Enum.Parse<DocumentSortField>(column.SortMemberPath),
            column.DisplayIndex, Math.Clamp(column.ActualWidth, 35, 2000), column.Visibility == Visibility.Visible)).ToArray();
        if (columns.OrderBy(x => x.Field).SequenceEqual(profile.Columns.OrderBy(x => x.Field))) return;
        display.SetProfile(profile with { Columns = Array.AsReadOnly(columns) });
    }

    private void ResetHeaderColumns60()
    {
        var profile = display.Profile(workspace.ListStyle);
        display.SetProfile(profile with { Columns = WorkspaceDisplayPreferences.DefaultProfile(profile.Style).Columns });
        appliedProfile = null;
        ApplyDisplayProfile();
    }
    /// <summary>Captures completed splitter changes into the portable layout snapshot, preserving hidden tracks.</summary>
    private void CaptureLayout()
    {
        if (!displayReady || legacyBody is null || legacyLeft is null || legacyRight is null || !legacyBody.IsVisible) return;
        var old = display.Current.Layout; bool visible = model.Messages?.IsVisible == true;
        double bodyWidth = legacyBody.ColumnDefinitions[0].ActualWidth + legacyBody.ColumnDefinitions[4].ActualWidth;
        var leftWidth = legacyBody.ColumnDefinitions[0].Width; var rightWidth = legacyBody.ColumnDefinitions[4].Width;
        // A temporary small window can clamp a star track to MinWidth. Preserve the manual proportional intent,
        // rather than overwriting it merely because the user restored or resized the outer window.
        double fraction = leftWidth.IsStar && rightWidth.IsStar && leftWidth.Value + rightWidth.Value > 0
            ? leftWidth.Value / (leftWidth.Value + rightWidth.Value)
            : bodyWidth > 0 ? legacyBody.ColumnDefinitions[0].ActualWidth / bodyWidth : old.LeftFraction;
        display.SetLayout(old with
        {
            LeftFraction = pendingLayoutTracks.Contains("Layout.DocumentSplitter") ? Math.Clamp(fraction, .1, .75) : old.LeftFraction,
            TreeHeight = pendingLayoutTracks.Contains("Layout.TreeSplitter") && legacyLeft.RowDefinitions[0].ActualHeight > 0 ? Math.Clamp(legacyLeft.RowDefinitions[0].ActualHeight, 40, 2000) : old.TreeHeight,
            MessagePlacement = messagePlacement,
            MessagesVisible = visible,
            ListMessageHeight = pendingLayoutTracks.Contains("Layout.MessageListSplitter") && visible && messagePlacement == 0 ? Math.Clamp(legacyLeft.RowDefinitions[2].ActualHeight, 24, 2000) : old.ListMessageHeight,
            SideMessageWidth = pendingLayoutTracks.Contains("Layout.MessageSideSplitter") && visible && messagePlacement == 1 ? Math.Clamp(legacyBody.ColumnDefinitions[2].ActualWidth, 80, 3000) : old.SideMessageWidth,
            BottomMessageHeight = pendingLayoutTracks.Contains("Layout.MessageBottomSplitter") && visible && messagePlacement == 2 ? Math.Clamp(legacyRight.RowDefinitions[2].ActualHeight, 40, 2000) : old.BottomMessageHeight,
            Window = pendingLayoutTracks.Contains("Window") ? CaptureWindowPlacement() ?? old.Window : old.Window
        });
    }
    private WorkspaceWindowPlacement? CaptureWindowPlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) || bounds.Width < 720 || bounds.Height < 430) return null;
        return new(Math.Clamp(bounds.Left,-100000,100000),Math.Clamp(bounds.Top,-100000,100000),
            Math.Clamp(bounds.Width,720,16000),Math.Clamp(bounds.Height,430,16000),lastWindowMaximized);
    }
    private void RestoreWindowPlacement(WorkspaceWindowPlacement? value)
    {
        if (value is null) return;
        var desktop = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
        var visible = Rect.Intersect(desktop,new(value.Left,value.Top,value.Width,value.Height));
        if (visible.IsEmpty || visible.Width < 100 || visible.Height < 100) return;
        WindowState = WindowState.Normal; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = value.Left; Top = value.Top; Width = value.Width; Height = value.Height;
        if (value.Maximized) WindowState = WindowState.Maximized;
    }
    /// <summary>Moves the existing InfoGrid using a local profile; all messages remain owned by MessageViewModel.</summary>
    private Task ChangeMessagePlacementAsync(int placement)
    { messagePlacement = placement; display.SetLayout(display.Current.Layout with { MessagePlacement = placement }); ApplyMessagePlacement(); return Task.CompletedTask; }
    /// <summary>Opens a detached source-shaped column editor for the captured style; owner holds its lifetime.</summary>
    private Task OpenColumnsAsync()
    {
        if (closing || columnsWindow is not null) return Task.CompletedTask;
        var originStyle = workspace.ListStyle;
        var profile = display.Profile(originStyle) with { Sort = workspace.IsExternalFile ? display.Profile(DocumentListStyle.DiskImages).Sort : workspace.Sort };
        columnsWindow = new(new(profile), async value =>
        {
            display.SetProfile(value);
            if (!closing && workspace.ListStyle == originStyle && !workspace.IsExternalFile) await workspace.SetSortAsync(value.Sort);
            if (workspace.IsExternalFile) UpdateFolderList();
            appliedProfile = null; ApplyDisplayProfile();
        })
        { Owner = this }; columnsWindow.Closed += (_, _) => columnsWindow = null; columnsWindow.Show(); return Task.CompletedTask;
    }
}
