using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

internal static partial class Program
{
    private static async Task CheckMenuHosts60(Window main)
    {
        var workspace = (ArchiveWorkspaceViewModel)Field(main, "workspace");
        var grid = (DataGrid)Field(main, "documents");
        await Wait(() => grid.Items.Count > 0 && !workspace.IsBusy);
        grid.SelectedItem = grid.Items[0];
        await Wait(() => !workspace.IsCardBusy);
        main.UpdateLayout();
        var selected = grid.SelectedItem;
        var beforeSort = workspace.Sort;
        var header = Visuals(grid).OfType<DataGridColumnHeader>().First(value => value.Column is not null);
        ContextMenu Open(DataGridColumnHeader target)
        {
            var args = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), Instance, null, [target, true], null)!;
            target.RaiseEvent(args);
            return target.ContextMenu;
        }
        var menu = Open(header);
        Check(menu.IsOpen && AutomationProperties.GetAutomationId(menu) == "Columns.HeaderMenu", "HeaderRoutedEventOpensColumnMenu");
        Check(menu.Items.OfType<MenuItem>().Count(item => item.IsCheckable) == grid.Columns.Count, "HeaderListsAllColumns");
        var key = menu.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Columns.Visible.DocumentId");
        Check(!key.IsEnabled, "KeyColumnIsLocked");
        var target = grid.Columns.Single(column => column.SortMemberPath == "Description");
        var toggle = menu.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Columns.Visible.Description");
        toggle.IsChecked = false; toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(target.Visibility == Visibility.Collapsed, "HeaderClickChangesVisibility");
        var reset = menu.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == "Columns.Reset");
        reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(target.Visibility == Visibility.Visible && ReferenceEquals(beforeSort, workspace.Sort), "HeaderResetPreservesSort");
        Check(ReferenceEquals(selected, grid.SelectedItem), "HeaderCommandsPreserveSelectedRow");
        menu.IsOpen = false;

        await Call(main, "OpenExternalDirectoryAsync", System.IO.Path.Combine(proofRoot, "scanner"), IncomingFolderKind.Scanner);
        main.UpdateLayout();
        var files = (DataGrid)Field(main, "externalFileList");
        var fileHeader = Visuals(files).OfType<DataGridColumnHeader>().First(value => value.Column is not null);
        var old = Open(fileHeader);
        Check(old.Items.OfType<MenuItem>().Count(item => item.IsCheckable) == files.Columns.Count, "ScannerHeaderAvailableWithoutProfileStore");
        var oldToggle = old.Items.OfType<MenuItem>().First(item => item.IsCheckable);
        old.IsOpen = false;
        await Call(main, "OpenExternalDirectoryAsync", System.IO.Path.Combine(proofRoot, "other"), IncomingFolderKind.SystemFolder);
        oldToggle.IsChecked = false; oldToggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(files.Columns.All(column => column.Visibility == Visibility.Visible), "OldHeaderCannotChangeReplacementProfile");

        string first = System.IO.Path.Combine(proofRoot, "private-menu-image.tif");
        string second = System.IO.Path.Combine(proofRoot, "private-menu-image-2.tif");
        var encoder = new System.Windows.Media.Imaging.TiffBitmapEncoder();
        var pixels = Enumerable.Repeat((byte)210, 32 * 48 * 3).ToArray();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
            32, 48, 96, 96, System.Windows.Media.PixelFormats.Rgb24, null, pixels, 32 * 3)));
        using (var output = System.IO.File.Create(first)) encoder.Save(output);
        System.IO.File.Copy(first, second);
        Func<bool> captured = () => true;
        await Call(main, "OpenCapturedFiles60Async", new[] { first, second }, captured);
        var runtime = Field(main, "editingResources");
        var opened = (System.Collections.IDictionary)Field(runtime, "localWindows60");
        Check(opened.Count == 2, "CapturedMultiFileHostOpensTwoRealWorkerEditors");
        await Call(main, "OpenCapturedFiles60Async", new[] { first }, captured);
        Check(opened.Count == 2, "RepeatedFileOpenReusesExactWindow");
        await Call(main, "OpenCapturedFiles60Async", new[] { first + ".missing" }, (Func<bool>)(() => false));
        Check(opened.Count == 2, "StaleFileHostActionDoesNotOpenReplacement");
        await Call(main, "ShowCapturedFileProperties60Async", first, captured);
        var properties = System.Windows.Application.Current.Windows.OfType<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "External.FileProperties");
        Check(properties.IsVisible && Visuals(properties).OfType<TextBox>().Any(box => box.Text == first), "FilePropertiesUsesCapturedPhysicalFile");
        properties.Close();
    }
}
