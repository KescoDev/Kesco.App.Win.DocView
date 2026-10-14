using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using DocView.Presentation.Core;
using DocView.Domain;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    private static async Task NativeKey60(Window owner, UIElement target, Key key, bool control = false, bool shift = false)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            owner.Activate();
            uint foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _), ownThread = GetCurrentThreadId();
            bool attached = foregroundThread != 0 && foregroundThread != ownThread && AttachThreadInput(ownThread, foregroundThread, true);
            try { SetForegroundWindow(new WindowInteropHelper(owner).Handle); target.Focus(); Keyboard.Focus(target); }
            finally { if (attached) AttachThreadInput(ownThread, foregroundThread, false); }
            await Task.Delay(100);
            if (GetForegroundWindow() == new WindowInteropHelper(owner).Handle && target.IsKeyboardFocusWithin) break;
        }
        Check(GetForegroundWindow() == new WindowInteropHelper(owner).Handle && target.IsKeyboardFocusWithin, "OwnedForeground:" + key);
        byte code = (byte)KeyInterop.VirtualKeyFromKey(key);
        try
        {
            if (control) keybd_event(0x11, 0, 0, 0);
            if (shift) keybd_event(0x10, 0, 0, 0);
            uint extended = key is Key.Down or Key.Up or Key.Left or Key.Right or Key.Home or Key.End ? 1u : 0u;
            keybd_event(code, 0, extended, 0);
            await Task.Delay(60);
            keybd_event(code, 0, extended | 2, 0);
        }
        finally
        {
            if (shift) keybd_event(0x10, 0, 2, 0);
            if (control) keybd_event(0x11, 0, 2, 0);
        }
        await Task.Delay(150);
    }
    private static async Task CheckPremergeRoutes60(Window main)
    {
        main.WindowState = WindowState.Normal;
        var grid = (DataGrid)Field(main, "documents");
        grid.AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, args) =>
            checks.Add($"KeyObserved:{args.Key}:{Keyboard.Modifiers}:selected={grid.SelectedItems.Count}:handled={args.Handled}")), true);
        var workspace = (ArchiveWorkspaceViewModel)Field(main, "workspace");
        await Wait(() => grid.Items.Count > 4 && !workspace.IsBusy);
        grid.SelectedItem = grid.Items[0]; await Wait(() => !workspace.IsCardBusy); main.UpdateLayout();
        Clipboard.SetText("before-native-copy");
        await NativeKey60(main, grid, Key.C, control: true);
        Check(Clipboard.GetText() == ((ArchiveDocumentRow)grid.SelectedItem).DocumentId.ToString(), "NativeCtrlCCopiesSelectedArchiveRow");
        await NativeKey60(main, grid, Key.Down, shift: true);
        Check(grid.SelectedItems.Count == 2, "NativeShiftDownExtendsSelection");
        await NativeKey60(main, grid, Key.C, control: true);
        Check(Clipboard.GetText().Split(',').Length == 2, "NativeCtrlCCopiesMultipleRows");
        await NativeKey60(main, grid, Key.Space, control: true);
        Check(grid.SelectedItems.Count == 1, "NativeCtrlSpaceTogglesCurrentRow");
        await NativeKey60(main, grid, Key.Space, control: true);
        var selected = grid.SelectedItems.Cast<object>().ToArray();
        var row = Visuals(grid).OfType<DataGridRow>().First(value => selected.Contains(value.Item));
        RoutedClick(Visuals(row).OfType<DataGridCell>().First(), MouseButton.Right);
        Check(selected.SequenceEqual(grid.SelectedItems.Cast<object>()), "RoutedRightClickRetainsMultipleSelection");
        grid.SelectedItems.Clear(); await Task.Delay(100);
        Clipboard.SetText("empty-selection"); await NativeKey60(main, grid, Key.C, control: true);
        Check(Clipboard.GetText() == "empty-selection", "EmptySelectionDoesNotCopyArchiveIdentity");

        await CheckMenuHosts60(main); // Real-worker windows, headers, stale captured file, properties.
        var runtime = Field(main, "editingResources");
        var opened = (System.Collections.IDictionary)Field(runtime, "localWindows60");
        foreach (Window window in opened.Values)
        {
            var surface = Field(window, "surface");
            var editor = (DocumentEditorViewModel)Field(surface, "editor");
            var lane = Field(surface, "thumbnails");
            await Wait(() => !editor.IsLoadingThumbnails && editor.VisibleThumbnails.Any(value => value.Frame is not null));
            var property = lane.GetType().GetProperty("ProjectionUpdates", Instance)!;
            long before = (long)property.GetValue(lane)!;
            for (int i = 0; i < 100; i++) Invoke(editor, "Changed");
            Check(before == (long)property.GetValue(lane)!, "HundredUnrelatedEditorNotificationsSkipLaneProjection");
            Check(editor.VisibleThumbnails.All(value => value.Frame is null || value.Frame.Width <= 110 && value.Frame.Height <= 110), "RealWorkerUsesLegacyThumbnailBounds");
        }

        await Call(main, "OpenExternalDirectoryAsync", proofRoot, IncomingFolderKind.SystemFolder);
        var files = (DataGrid)Field(main, "externalFileList");
        await Wait(() => files.Items.OfType<LocalFileNavigationNode>().Any(value => value.FullPath.EndsWith("private-menu-image.tif")));
        files.SelectedItem = files.Items.OfType<LocalFileNavigationNode>().Single(value => value.FullPath.EndsWith("private-menu-image.tif"));
        await Wait(() => !(bool)Field(main, "externalOpening"));
        await Task.Delay(200);
        // Count routed command dispatch without writing an output file or opening a save dialog.
        var shell = (ArchiveShellViewModel)Field(main, "shell");
        var commands = (Dictionary<string, AsyncUiCommand>)Field(shell, "commands");
        commands.TryGetValue("Menu.Save", out var originalSave);
        int saves = 0, subsets = 0;
        commands["Menu.Save"] = new AsyncUiCommand((_, _) => { saves++; return Task.CompletedTask; }, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        var externalSurface = Field(main, "externalEditorSurface");
        var canvas = (FrameworkElement)Field(externalSurface, "page");
        var subset = new MenuItem { Command = new AsyncUiCommand((_, _) => { subsets++; return Task.CompletedTask; }, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance) };
        AutomationProperties.SetAutomationId(subset, "Editor.Menu.SavePart");
        canvas.ContextMenu.Items.Add(subset);
        try
        {
            await NativeKey60(main, files, Key.F2);
            Check(saves == 1 && subsets == 0, "NativeF2DispatchesSaveExactlyOnce");
            await NativeKey60(main, files, Key.F2, control: true);
            Check(saves == 1 && subsets == 1, "NativeCtrlF2DispatchesSubsetExactlyOnce");
        }
        finally
        {
            if (originalSave is null) commands.Remove("Menu.Save"); else commands["Menu.Save"] = originalSave;
            canvas.ContextMenu.Items.Remove(subset);
        }
        await NativeKey60(main, files, Key.F6);
        await Wait(() => System.Windows.Application.Current.Windows.OfType<Window>().Any(value => AutomationProperties.GetAutomationId(value) == "External.FileProperties"));
        var properties = System.Windows.Application.Current.Windows.OfType<Window>().Single(value => AutomationProperties.GetAutomationId(value) == "External.FileProperties");
        var text = Visuals(properties).OfType<TextBox>().First(value => value.Text.EndsWith("private-menu-image.tif"));
        text.SelectAll(); await NativeKey60(properties, text, Key.C, control: true);
        Check(Clipboard.GetText() == text.Text, "NativeTextInputClipboardRemainsLocal");
        properties.Close();
        int count = opened.Count;
        await NativeKey60(main, files, Key.W, control: true);
        Check(opened.Count == count, "NativeExternalCtrlWReusesExactEditorWithoutDuplicateWindow");
    }
}
