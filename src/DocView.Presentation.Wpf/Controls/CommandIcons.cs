using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.Presentation.Wpf;

/// <summary>Command artwork packaged as ordinary immutable WPF image resources, independent of legacy resource mechanisms.</summary>
/// <remarks>Only the fixed command/file allowlist is accepted. Sources are checked into Assets/Icons with
/// provenance. Decodes each small image once using OnLoad, disposes its stream and freezes the BitmapSource.
/// Each call creates a new Image element; visual ownership is never shared between buttons. No filesystem,
/// remote URI, serialized legacy resource object or application data enters this loader.</remarks>
internal static class CommandIcons
{
    private static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
    {
        ["Archive.SearchFound"] = "toolbar-15.png",
        ["Archive.FindDocument"] = "toolbar-15.png",
        ["Menu.Search"] = "toolbar-15.png",
        ["Menu.FindDocument"] = "toolbar-15.png",
        ["Archive.Refresh"] = "toolbar-01.png",
        ["Menu.Refresh"] = "toolbar-01.png",
        ["Catalog.Grouping"] = "toolbar-22.png",
        ["Menu.Grouping"] = "toolbar-22.png",
        ["Catalog.Filter"] = "toolbar-24.png",
        ["Menu.Filter"] = "toolbar-24.png",
        ["Archive.ToggleMessages"] = "toolbar-42.png",
        ["Menu.ShowMessages"] = "toolbar-42.png",
        ["Archive.SendMessage"] = "toolbar-14.png",
        ["Menu.SendMessage"] = "toolbar-14.png",
        ["Archive.Links"] = "toolbar-31.png",
        ["Menu.LinkDocument"] = "toolbar-31.png",
        ["Archive.GotoWork"] = "toolbar-18.png",
        ["Menu.GotoWork"] = "toolbar-18.png",
        ["Catalog.Goto"] = "toolbar-17.png",
        ["Menu.GotoCatalog"] = "toolbar-17.png",
        ["Archive.UndoWork"] = "undo.png",
        ["Archive.RedoWork"] = "redo.png",
        ["Editor.Undo"] = "editor-undo.png",
        ["Editor.Redo"] = "editor-redo.png",
        ["Editor.Previous"] = "editor-previous.png",
        ["Editor.Next"] = "editor-next.png",
        ["Editor.ZoomIn"] = "editor-zoom-in.png",
        ["Editor.ZoomOut"] = "editor-zoom-out.png",
        ["Editor.RotateLeft"] = "editor-rotate-left.png",
        ["Editor.RotateRight"] = "editor-rotate-right.png",
        ["Editor.FlipHorizontal"] = "editor-flip-x.png",
        ["Editor.FlipVertical"] = "editor-flip-y.png",
        ["Editor.ShowThumbnails"] = "editor-thumbnails.png",
        ["Editor.Fragment"] = "editor-fragment.png",
        ["Editor.PageRanges.Menu"] = "editor-dropdown.png",
        ["Editor.Prepare"] = "toolbar-12.png",
        ["Preview.Previous"] = "toolbar-09.png",
        ["Preview.Next"] = "toolbar-10.png",
        ["Archive.PreviousPage"] = "toolbar-09.png",
        ["Archive.NextPage"] = "toolbar-10.png",
        ["Menu.PagePrevious"] = "toolbar-09.png",
        ["Menu.PageNext"] = "toolbar-10.png",
        ["Preview.ZoomIn"] = "toolbar-02.png",
        ["Preview.ZoomOut"] = "toolbar-03.png",
        ["Menu.ZoomIn"] = "toolbar-02.png",
        ["Menu.ZoomOut"] = "toolbar-03.png",
        ["Preview.Rotate"] = "toolbar-07.png",
        ["Preview.ShowThumbnails"] = "editor-thumbnails.png",
        ["Preview.Stamp"] = "toolbar-46.png",
        ["Preview.DSP"] = "toolbar-47.png",
        ["Menu.Print"] = "toolbar-13.png",
        ["Menu.Scan"] = "toolbar-11.png",
        ["Menu.GotoScan"] = "toolbar-19.png",
        ["Menu.GotoFax"] = "toolbar-20.png",
        ["Menu.Save"] = "toolbar-12.png",
        ["Menu.Properties"] = "toolbar-39.png",
        ["Menu.DiskFolder"] = "toolbar-08.png",
        ["Menu.Email"] = "toolbar-16.png"
    };
    // Fixed trusted set bounds the cache. UI callers create controls on their Dispatcher; frozen sources can be shared.
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.Ordinal);
    /// <summary>Creates a fresh decorative Image for a known action; unknown actions retain their text.</summary>
    internal static Image? Create(string action)
    {
        if (action == "Toolbar.NewWindow") return CreateWindowIcon();
        if (!Commands.TryGetValue(action, out string? file)) return null;
        if (!Cache.TryGetValue(file, out var source))
        {
            var uri = new Uri("/DocView.Presentation.Wpf;component/Assets/Icons/" + file, UriKind.Relative);
            var resource = System.Windows.Application.GetResourceStream(uri) ?? throw new InvalidDataException("Missing packaged command icon.");
            using (var stream = resource.Stream)
            {
                if (stream.Length > 65536) throw new InvalidDataException("Packaged command icon exceeds bounds.");
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var expected = file switch { "editor-fragment.png" => (Width: 17, Height: 17), "editor-dropdown.png" => (Width: 11, Height: 13), _ => (Width: 16, Height: 16) };
                if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth != expected.Width || decoder.Frames[0].PixelHeight != expected.Height)
                    throw new InvalidDataException("Invalid packaged command icon dimensions.");
                source = decoder.Frames[0]; source.Freeze();
            }
            Cache.Add(file, source);
        }
        var image = new Image { Source = source, Width = source.PixelWidth, Height = source.PixelHeight, Stretch = Stretch.None, Focusable = false, IsHitTestVisible = false };
        var style = new Style(typeof(Image)); var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .4)); style.Triggers.Add(disabled); image.Style = style;
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        AutomationProperties.SetAutomationId(image, "Icon." + action); AutomationProperties.SetName(image, "Иконка команды"); return image;
    }
    /// <summary>Creates the missing new-window outline directly in WPF without borrowing the unrelated Properties image.</summary>
    /// <remarks>This small original vector drawing has no third-party artwork or serialized legacy resource dependency.
    /// Each button owns its Image; the frozen drawing can safely be used at any monitor DPI.</remarks>
    private static Image CreateWindowIcon()
    {
        var drawing = new DrawingGroup(); var pen = new Pen(SystemColors.ControlTextBrush, 1);
        drawing.Children.Add(new GeometryDrawing(SystemColors.WindowBrush, pen, new RectangleGeometry(new Rect(1, 1, 10, 9))));
        drawing.Children.Add(new GeometryDrawing(SystemColors.WindowBrush, pen, new RectangleGeometry(new Rect(5, 5, 10, 10))));
        drawing.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(5, 8), new Point(15, 8))));
        var source = new DrawingImage(drawing); source.Freeze();
        var image = new Image { Source = source, Width = 16, Height = 16, Focusable = false, IsHitTestVisible = false };
        AutomationProperties.SetAutomationId(image, "Icon.Toolbar.NewWindow"); AutomationProperties.SetName(image, "Иконка нового окна");
        return image;
    }
    /// <summary>Keeps a readable caption for ordinary buttons and accessible names when a toolbar displays only the icon.</summary>
    internal static object Content(string action, string caption, bool iconOnly = false)
    {
        var image = Create(action); if (image is null) return caption; if (iconOnly) return image;
        image.Margin = new Thickness(0, 0, 5, 0); var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(image);
        row.Children.Add(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center }); return row;
    }
}
