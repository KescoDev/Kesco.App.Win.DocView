using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Supplies original vector artwork to WPF command buttons and menus through Image.Source.</summary>
/// <remarks>MainWindow creates visuals on its Dispatcher. Only immutable DrawingImage sources are shared;
/// each control owns a distinct Image. The closed command catalog uses no files, external URIs, legacy
/// resources, fonts or deserialization. Unknown commands retain their text. All geometry is authored here
/// in a 16-DIP viewport; WPF scales vectors at the current monitor DPI. This is presentation-only artwork.</remarks>
internal static class CommandIcons
{
    private static readonly IReadOnlyDictionary<string, string> Commands = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Archive.SearchFound"] = "Search", ["Archive.FindDocument"] = "Search", ["Menu.Search"] = "Search", ["Menu.FindDocument"] = "Search",
        ["Archive.Refresh"] = "Refresh", ["Menu.Refresh"] = "Refresh",
        ["Catalog.Grouping"] = "Grouping", ["Menu.Grouping"] = "Grouping",
        ["Catalog.Filter"] = "Filter", ["Menu.Filter"] = "Filter",
        ["Archive.ToggleMessages"] = "Messages", ["Menu.ShowMessages"] = "Messages",
        ["Archive.SendMessage"] = "Send", ["Menu.SendMessage"] = "Send",
        ["Archive.Links"] = "Links", ["Menu.LinkDocument"] = "Links",
        ["Archive.GotoWork"] = "Work", ["Menu.GotoWork"] = "Work",
        ["Catalog.Goto"] = "Catalog", ["Menu.GotoCatalog"] = "Catalog",
        ["Archive.UndoWork"] = "Undo", ["Archive.RedoWork"] = "Redo",
        ["Preview.Previous"] = "Previous", ["Preview.Next"] = "Next",
        ["Archive.PreviousPage"] = "Previous", ["Archive.NextPage"] = "Next",
        ["Menu.PagePrevious"] = "Previous", ["Menu.PageNext"] = "Next",
        ["Preview.ZoomIn"] = "ZoomIn", ["Preview.ZoomOut"] = "ZoomOut",
        ["Menu.ZoomIn"] = "ZoomIn", ["Menu.ZoomOut"] = "ZoomOut",
        ["Preview.Rotate"] = "Rotate", ["Menu.Print"] = "Print",
        ["Menu.Scan"] = "Scan", ["Menu.GotoScan"] = "Scan", ["Menu.GotoFax"] = "Fax",
        ["Menu.Save"] = "Save", ["Menu.Properties"] = "Properties",
        ["Menu.DiskFolder"] = "Folder", ["Menu.Email"] = "Email"
    };

    // Initialization publishes a fixed, frozen catalog; no mutable cache or unbounded command keys.
    private static readonly IReadOnlyDictionary<string, DrawingImage> Sources = CreateSources();

    /// <summary>Creates an independent decorative visual without taking focus or intercepting command input.</summary>
    /// <param name="action">Stable MainWindow command AutomationId; never interpreted as a path or geometry.</param>
    /// <returns>A new Image owned by the caller's control, or null for an unmapped text-only command.</returns>
    internal static Image? Create(string action)
    {
        if (!Commands.TryGetValue(action, out var key)) return null;
        var image = new Image
        {
            Source = Sources[key], Width = 16, Height = 16, Stretch = Stretch.Uniform,
            Focusable = false, IsHitTestVisible = false
        };
        var style = new Style(typeof(Image));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .4));
        style.Triggers.Add(disabled);
        image.Style = style;
        AutomationProperties.SetAutomationId(image, "Icon." + action);
        AutomationProperties.SetName(image, "Иконка команды");
        return image;
    }

    /// <summary>Keeps visible captions alongside images; icon-only toolbars retain names/tooltips on their buttons.</summary>
    internal static object Content(string action, string caption, bool iconOnly = false)
    {
        var image = Create(action);
        if (image is null) return caption;
        if (iconOnly) return image;
        image.Margin = new Thickness(0, 0, 5, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(image);
        row.Children.Add(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    /// <summary>Authors the closed vector catalog once; freezing recursively makes drawings safe to share.</summary>
    private static IReadOnlyDictionary<string, DrawingImage> CreateSources()
    {
        var sources = new Dictionary<string, DrawingImage>(StringComparer.Ordinal);
        Add("Search", "M 10.5,10.5 L 14,14", "M 11.5,6.5 A 5,5 0 1 1 1.5,6.5 A 5,5 0 1 1 11.5,6.5");
        Add("Refresh", "M 13,6 A 5.5,5.5 0 1 0 13,10 M 10,5 L 13,6 L 14,2");
        Add("Grouping", "M 8,5 L 8,8 M 3,8 L 13,8 M 3,8 L 3,10 M 13,8 L 13,10",
            "M 5.5,1.5 L 10.5,1.5 L 10.5,5 L 5.5,5 Z M 1,10 L 5,10 L 5,14 L 1,14 Z M 11,10 L 15,10 L 15,14 L 11,14 Z");
        Add("Filter", "M 2,2 L 14,2 L 9.5,7.5 L 9.5,13 L 6.5,14 L 6.5,7.5 Z");
        Add("Messages", "M 2,2 L 14,2 L 14,10 L 7,10 L 3,14 L 3,10 L 2,10 Z", "M 5,5 L 11,5 M 5,7 L 9,7");
        Add("Send", "M 1.5,7 L 14.5,1.5 L 10,14.5 L 7,9 Z M 7,9 L 14.5,1.5");
        Add("Links", "M 6.5,9.5 L 9.5,6.5 M 6,11 L 4.5,12.5 A 2.8,2.8 0 0 1 1,9 L 4,6 A 2.8,2.8 0 0 1 8,6 M 10,5 L 11.5,3.5 A 2.8,2.8 0 0 1 15,7 L 12,10 A 2.8,2.8 0 0 1 8,10");
        Add("Work", "M 2,5 L 14,5 L 14,14 L 2,14 Z M 5,5 L 5,2 L 11,2 L 11,5 M 2,9 L 14,9 M 7,8 L 9,8 L 9,10 L 7,10 Z");
        Add("Catalog", "M 2,2 L 14,2 L 14,14 L 2,14 Z M 2,6 L 14,6 M 2,10 L 14,10 M 7,4 L 9,4 M 7,8 L 9,8 M 7,12 L 9,12");
        Add("Undo", "M 6,3 L 2,7 L 6,11 M 2,7 L 10,7 A 3.5,3.5 0 0 1 10,14");
        Add("Redo", "M 10,3 L 14,7 L 10,11 M 14,7 L 6,7 A 3.5,3.5 0 0 0 6,14");
        Add("Previous", "M 11,2 L 5,8 L 11,14");
        Add("Next", "M 5,2 L 11,8 L 5,14");
        Add("ZoomIn", "M 10.5,10.5 L 14,14 M 3.5,6.5 L 9.5,6.5 M 6.5,3.5 L 6.5,9.5",
            "M 11.5,6.5 A 5,5 0 1 1 1.5,6.5 A 5,5 0 1 1 11.5,6.5");
        Add("ZoomOut", "M 10.5,10.5 L 14,14 M 3.5,6.5 L 9.5,6.5",
            "M 11.5,6.5 A 5,5 0 1 1 1.5,6.5 A 5,5 0 1 1 11.5,6.5");
        Add("Rotate", "M 12,7 A 5,5 0 1 0 12,11 M 9,6 L 12,7 L 13,3", "M 6,6 L 9,6 L 9,9 L 6,9 Z");
        Add("Print", "M 4,5 L 4,1.5 L 12,1.5 L 12,5 M 4,11 L 2,11 L 2,5 L 14,5 L 14,11 L 12,11 M 4,9 L 12,9 L 12,14.5 L 4,14.5 Z M 11,7 L 12,7");
        Add("Scan", "M 3,8 L 6,2 L 13,5 L 11,8 M 2,9 L 14,9 L 14,14 L 2,14 Z M 5,12 L 11,12");
        Add("Fax", "M 4,6 L 4,2 L 12,2 L 12,6 M 2,6 L 14,6 L 14,14 L 2,14 Z M 4,9 L 5,9 M 4,11 L 5,11 M 8,9 L 12,9 M 8,11 L 12,11");
        Add("Save", "M 2,2 L 12,2 L 14,4 L 14,14 L 2,14 Z M 5,2 L 5,6 L 11,6 L 11,2 M 5,14 L 5,9 L 11,9 L 11,14");
        Add("Properties", "M 3,1.5 L 10,1.5 L 13,4.5 L 13,14.5 L 3,14.5 Z M 10,1.5 L 10,4.5 L 13,4.5 M 6,7 L 10,7 M 6,10 L 10,10 M 6,12 L 9,12");
        Add("Folder", "M 1.5,4 L 1.5,13.5 L 14.5,13.5 L 14.5,5.5 L 7,5.5 L 5.5,2.5 L 1.5,2.5 Z");
        Add("Email", "M 1.5,3 L 14.5,3 L 14.5,13 L 1.5,13 Z M 1.5,3 L 8,8.5 L 14.5,3 M 1.5,13 L 6,7 M 14.5,13 L 10,7");
        return sources;

        // The transparent viewport prevents different geometry bounds from changing the command's size/alignment.
        void Add(string key, params string[] paths)
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            var pen = new Pen(Brushes.SteelBlue, 1.4)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            foreach (var path in paths) group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(path)));
            var source = new DrawingImage(group);
            source.Freeze();
            sources.Add(key, source);
        }
    }
}
