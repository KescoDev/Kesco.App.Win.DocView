using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Прежние изображения foldersList, сопоставленные исходным классам узлов с сохранением названий и правил контейнеров.</summary>
internal static class ArchiveTreeHeader
{
    internal static DataTemplate Create()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel)); panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var image = new FrameworkElementFactory(typeof(Image)); image.SetValue(FrameworkElement.WidthProperty, 16d); image.SetValue(FrameworkElement.HeightProperty, 16d);
        image.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 4, 0)); image.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        image.SetValue(UIElement.IsHitTestVisibleProperty, false); image.SetValue(UIElement.FocusableProperty, false);
        var binding = new MultiBinding { Converter = new IconConverter() }; binding.Bindings.Add(new Binding("."));
        binding.Bindings.Add(new Binding(nameof(TreeViewItem.IsExpanded)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TreeViewItem), 1) });
        binding.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.EnabledProperty), RelativeSource = RelativeSource.Self });
        binding.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.DarkProperty), RelativeSource = RelativeSource.Self });
        image.SetBinding(Image.SourceProperty, binding); panel.AppendChild(image);
        var text = new FrameworkElementFactory(typeof(TextBlock)); text.SetBinding(TextBlock.TextProperty, new Binding("Caption"));
        text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); panel.AppendChild(text);
        return new DataTemplate { VisualTree = panel };
    }

    private sealed class IconConverter : IMultiValueConverter
    {
        private static readonly Dictionary<int, BitmapSource> images = [];
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            bool open = values.Length > 1 && values[1] is true;
            int index = values[0] switch
            {
                FolderNode node => node.Key.FolderId is null ? 6 : open ? 1 : 0,
                LocalFileNavigationNode node => LocalFileTreeIcon.Index(node.IsDirectory, open),
                SharedFolderNode { IsPlaceholder: true } => -1,
                SharedFolderNode { Folder: null } => 9,
                SharedFolderNode { Folder.Access: SharedFolderAccess.FullAccess } => open ? 11 : 10,
                SharedFolderNode => open ? 8 : 7,
                SearchNavigationNode { IsPlaceholder: true } => -1,
                SearchNavigationNode node => node.QueryId is null ? 12 : 13,
                CatalogDocumentNode { IsPlaceholder: true } => -1,
                CatalogDocumentNode => 13,
                CatalogNavigationNode { IsPlaceholder: true } => -1,
                CatalogNavigationNode node when node.Item.Path == CatalogPath.Root => 2,
                CatalogNavigationNode node => node.Item.Kind switch { CatalogNodeKind.Type => 13, CatalogNodeKind.SynonymGroup => 16,
                    CatalogNodeKind.Organization => 15, CatalogNodeKind.Person => 14, _ => 17 },
                ExternalNavigationNode node => node.Kind switch { LegacyWorkspaceContext.Scaner => 3,
                    LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut => 4, _ => open ? 1 : 0 },
                _ => -1
            };
            if (index < 0) return DependencyProperty.UnsetValue;
            if (values.Length > 3 && values[2] is true)
                return ExperimentalIcons.Drawing(index switch
                {
                    0 or 7 or 10 => "folder", 1 or 8 or 11 => "folderOpen", 2 or 6 => "archive", 3 => "scan",
                    4 => "print", 9 or 14 or 15 => "person", 12 => "search", 16 => "link", _ => "document"
                }, values[3] is true);
            if (!images.TryGetValue(index, out var source))
            {
                var resource = System.Windows.Application.GetResourceStream(new Uri("/DocView.Presentation.Wpf;component/Assets/Icons/tree-" + index.ToString("00", CultureInfo.InvariantCulture) + ".png", UriKind.Relative))
                    ?? throw new InvalidDataException("Missing packaged tree icon.");
                using var stream = resource.Stream;
                if (stream.Length > 4096) throw new InvalidDataException("Oversized tree icon.");
                source = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames.Single();
                if (source.PixelWidth != 16 || source.PixelHeight != 16) throw new InvalidDataException("Invalid tree icon geometry.");
                source.Freeze(); images.Add(index, source);
            }
            return source;
        }
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
