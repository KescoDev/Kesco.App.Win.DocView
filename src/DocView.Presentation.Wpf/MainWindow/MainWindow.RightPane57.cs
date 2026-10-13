using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private bool HasSingleMainSelection => !closing && (workspace.IsExternalFile
        ? externalFileList?.SelectedItems.Count == 1 && externalFileList.SelectedItem is LocalFileNavigationNode { IsDirectory: false } && externalEditor is not null
        : workspace.SelectedCount == 1);
    private void ApplyRightPaneSelection()
    {
        bool visible = HasSingleMainSelection;
        bool viewerCommandsVisible = visible && !workspace.IsExternalFile && model.Preview?.HasImageContext == true
            && contentSurface?.InlineEditor?.Editor is null;
        if(contentSurface?.HostCommandBand is { } commands) commands.Visibility=viewerCommandsVisible?Visibility.Visible:Visibility.Collapsed;
        if(hostedViewerSeparator is not null)hostedViewerSeparator.Visibility=viewerCommandsVisible?Visibility.Visible:Visibility.Collapsed;
        if (legacyRight is not null) legacyRight.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (legacyBody is null) return;
        foreach (var child in legacyBody.Children.OfType<FrameworkElement>())
        {
            string id = AutomationProperties.GetAutomationId(child);
            if (id == "Layout.DocumentSplitter") child.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (id == "Layout.MessageSideSplitter") child.Visibility = visible && messagePlacement == 1 && model.Messages?.IsVisible == true ? Visibility.Visible : Visibility.Collapsed;
        }
        legacyBody.ColumnDefinitions[1].Width = new(visible ? 8 : 0);
        bool sideVisible = visible && messagePlacement == 1 && model.Messages?.IsVisible == true;
        legacyBody.ColumnDefinitions[2].MinWidth = sideVisible ? 100 : 0;
        legacyBody.ColumnDefinitions[2].Width = new(sideVisible ? display.Current.Layout.SideMessageWidth : 0);
        legacyBody.ColumnDefinitions[3].Width = new(sideVisible ? 8 : 0);
        if(messagePane is not null) messagePane.Visibility = messagePlacement == 0 || visible ? Visibility.Visible : Visibility.Collapsed;
    }
}
