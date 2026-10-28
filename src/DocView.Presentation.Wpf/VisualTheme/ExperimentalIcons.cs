using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Original compact line artwork shared by modern desktop windows. Keeps command identity and icon dimensions.</summary>
/// <remarks>Frozen drawings are shared; each existing Image keeps its own visual ownership. Inherited window flags
/// choose the palette and restore the original bitmap outside the experiment. No fonts or downloaded assets required.</remarks>
internal static class ExperimentalIcons
{
    private static readonly Dictionary<(string, bool), DrawingImage> cache = [];
    private static readonly Dictionary<string, string> paths = new(StringComparer.Ordinal)
    {
        ["search"] = "M10.5,10.5 L14,14 M11.5,7 A4.5,4.5 0 1 1 2.5,7 A4.5,4.5 0 1 1 11.5,7",
        ["refresh"] = "M13,6 A5,5 0 1 0 13,10 M10,6 L13.5,6 L13.5,2.5",
        ["window"] = "M7,2 L2,2 L2,14 L14,14 L14,9 M9,2 L14,2 L14,7 M14,2 L7,9",
        ["folder"] = "M2,5 L2,3 L6,3 L8,5 L14,5 L14,13 L2,13 Z",
        ["folderOpen"] = "M2,6 L2,3 L6,3 L8,5 L13,5 L13,7 M2,7 L15,7 L12,13 L1,13 Z",
        ["archive"] = "M2,3 L14,3 L14,6 L2,6 Z M3,6 L3,14 L13,14 L13,6 M6,9 L10,9",
        ["filter"] = "M2,3 L14,3 L9.5,8 L9.5,13 L6.5,11 L6.5,8 Z",
        ["group"] = "M2,3 L5,3 L5,6 L2,6 Z M8,4.5 L14,4.5 M2,10 L5,10 L5,13 L2,13 Z M8,11.5 L14,11.5",
        ["message"] = "M2,3 L14,3 L14,11 L6,11 L3,14 L3,11 L2,11 Z M5,6 L11,6 M5,8 L9,8",
        ["send"] = "M2,2 L14,8 L2,14 L4,8 Z M4,8 L14,8",
        ["link"] = "M6,10 L4,12 A2.8,2.8 0 0 1 0,8 L4,4 A2.8,2.8 0 0 1 8,4 M8,6 L10,4 A2.8,2.8 0 0 1 14,8 L10,12 A2.8,2.8 0 0 1 6,12 M5,9 L9,5",
        ["undo"] = "M6,3 L2,7 L6,11 M2,7 L10,7 A4,4 0 0 1 10,15",
        ["redo"] = "M10,3 L14,7 L10,11 M14,7 L6,7 A4,4 0 0 0 6,15",
        ["previous"] = "M10,3 L5,8 L10,13",
        ["next"] = "M6,3 L11,8 L6,13",
        ["first"] = "M3,3 L3,13 M11,3 L6,8 L11,13",
        ["last"] = "M13,3 L13,13 M5,3 L10,8 L5,13",
        ["zoomIn"] = "M11,10.5 L14,14 M11.5,7 A4.5,4.5 0 1 1 2.5,7 A4.5,4.5 0 1 1 11.5,7 M4.5,7 L9.5,7 M7,4.5 L7,9.5",
        ["zoomOut"] = "M11,10.5 L14,14 M11.5,7 A4.5,4.5 0 1 1 2.5,7 A4.5,4.5 0 1 1 11.5,7 M4.5,7 L9.5,7",
        ["rotateLeft"] = "M6,2 L2,5 L6,8 M2,5 L10,5 A4.5,4.5 0 0 1 10,14 L7,14",
        ["rotateRight"] = "M10,2 L14,5 L10,8 M14,5 L6,5 A4.5,4.5 0 0 0 6,14 L9,14",
        ["edit"] = "M3,10 L11,2 L14,5 L6,13 L2,14 Z M9,4 L12,7",
        ["thumbnails"] = "M2,2 L6,2 L6,6 L2,6 Z M10,2 L14,2 L14,6 L10,6 Z M2,10 L6,10 L6,14 L2,14 Z M10,10 L14,10 L14,14 L10,14 Z",
        ["properties"] = "M3,2 L10,2 L13,5 L13,14 L3,14 Z M9,2 L9,6 L13,6 M6,9 L10,9 M6,11.5 L10,11.5",
        ["save"] = "M2,2 L12,2 L14,4 L14,14 L2,14 Z M5,2 L5,6 L11,6 L11,2 M5,14 L5,10 L11,10 L11,14",
        ["print"] = "M4,6 L4,2 L12,2 L12,6 M4,12 L2,12 L2,6 L14,6 L14,12 L12,12 M4,10 L12,10 L12,14 L4,14 Z M11,8 L12,8",
        ["scan"] = "M3,6 L12,2 M2,8 L14,8 L14,13 L2,13 Z M4,10.5 L5,10.5",
        ["mail"] = "M2,3 L14,3 L14,13 L2,13 Z M2,4 L8,9 L14,4",
        ["stamp"] = "M5,10 L6,7 L6,4 A2,2 0 0 1 10,4 L10,7 L11,10 M3,10 L13,10 L13,13 L3,13 Z M3,15 L13,15",
        ["lock"] = "M5,7 L5,4 A3,3 0 0 1 11,4 L11,7 M3,7 L13,7 L13,14 L3,14 Z M8,10 L8,12",
        ["person"] = "M11,5 A3,3 0 1 1 5,5 A3,3 0 1 1 11,5 M2,14 C2,8 14,8 14,14",
        ["globe"] = "M14,8 A6,6 0 1 1 2,8 A6,6 0 1 1 14,8 M2,8 L14,8 M8,2 C3,6 3,10 8,14 C13,10 13,6 8,2",
        ["document"] = "M3,2 L10,2 L13,5 L13,14 L3,14 Z M9,2 L9,6 L13,6",
        ["delete"] = "M2,4 L14,4 M6,4 L6,2 L10,2 L10,4 M4,4 L5,14 L11,14 L12,4 M7,7 L7,11 M9,7 L9,11",
        ["up"] = "M3,10 L8,5 L13,10",
        ["down"] = "M3,6 L8,11 L13,6",
        ["bold"] = "M4,2 L9,2 C14,2 14,8 9,8 L4,8 M9,8 C15,8 15,14 9,14 L4,14 L4,2",
        ["italic"] = "M7,2 L13,2 M10,2 L6,14 M3,14 L9,14",
        ["underline"] = "M4,2 L4,8 C4,13 12,13 12,8 L12,2 M3,15 L13,15",
        ["flipX"] = "M8,1 L8,15 M2,12 L6,4 L6,12 Z M14,12 L10,4 L10,12 Z",
        ["flipY"] = "M1,8 L15,8 M4,2 L12,6 L4,6 Z M4,14 L12,10 L4,10 Z",
        ["frame"] = "M2,3 L14,3 L14,13 L2,13 Z",
        ["text"] = "M2,3 L14,3 M8,3 L8,14 M5,14 L11,14",
        ["marker"] = "M3,9 L10,2 L14,6 L7,13 Z M3,9 L2,14 L7,13 M1,15 L11,15",
        ["fragment"] = "M2,1 L2,12 L15,12 M1,4 L12,4 L12,15",
        ["fax"] = "M5,6 L5,2 L13,2 L13,6 M2,6 L14,6 L14,14 L2,14 Z M4,8 L6,8 L6,12 L4,12 Z M9,8 L12,8 M9,11 L12,11"
    };

    internal static void Attach(Image image, string action, ImageSource? legacyDisabled = null)
    {
        string? glyph = Glyph(action); if (glyph is null && legacyDisabled is null) return;
        var binding = new MultiBinding { Converter = new Source(glyph, image.Source, legacyDisabled) };
        binding.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.EnabledProperty), RelativeSource = RelativeSource.Self });
        binding.Bindings.Add(new Binding { Path = new PropertyPath(ExperimentalVisualTheme.DarkProperty), RelativeSource = RelativeSource.Self });
        binding.Bindings.Add(new Binding { Path = new PropertyPath(UIElement.IsEnabledProperty), RelativeSource = RelativeSource.Self });
        image.SetBinding(Image.SourceProperty, binding);
    }

    private static string? Glyph(string action) => action.Split('.').Last() switch
    {
        "SearchFound" or "Search" or "FindDocument" => "search", "Refresh" => "refresh", "NewWindow" => "window",
        "Properties" => "properties", "Grouping" => "group", "Filter" => "filter", "ToggleMessages" or "ShowMessages" => "message",
        "SendMessage" => "send", "Links" or "LinkDocument" => "link", "Goto" or "GotoCatalog" => "archive",
        "GotoWork" or "DiskFolder" or "BrowseFolder" => "folder", "Undo" or "UndoWork" => "undo", "Redo" or "RedoWork" => "redo",
        "Previous" or "PreviousPage" or "PagePrevious" => "previous", "Next" or "NextPage" or "PageNext" or "Go" => "next",
        "First" => "first", "Last" => "last", "ZoomIn" => "zoomIn", "ZoomOut" => "zoomOut",
        "Rotate" or "RotateRight" => "rotateRight", "RotateLeft" => "rotateLeft", "Edit" => "edit",
        "ShowThumbnails" => "thumbnails", "Stamp" => "stamp", "DSP" => "lock", "Print" => "print",
        "Scan" or "GotoScan" => "scan", "Save" or "Prepare" => "save", "Email" => "mail", "ShowWeb" => "globe", "Remove" => "delete",
        "Up" => "up", "Down" or "Menu" => "down", "b" => "bold", "i" => "italic", "u" => "underline", "Send" => "send",
        "ReturnToPreview" => "previous", "FlipHorizontal" => "flipX", "FlipVertical" => "flipY", "Marker" => "marker",
        "Frame" => "frame", "Text" => "text", "Note" => "message", "Fragment" => "fragment", "GotoFax" => "fax", _ => null
    };

    internal static DrawingImage Drawing(string glyph, bool dark)
    {
        if (cache.TryGetValue((glyph, dark), out var image)) return image;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        var brush = new SolidColorBrush(dark ? Color.FromRgb(218, 227, 240) : Color.FromRgb(61, 78, 101));
        var pen = new Pen(brush, 1.25) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse(paths[glyph])));
        image = new DrawingImage(group); image.Freeze(); cache.Add((glyph, dark), image); return image;
    }

    /// <summary>Preserves printed/PDF/main/original variant distinctions with small vector badges.</summary>
    internal static DrawingImage Variant(int index, bool dark)
    {
        string key = "variant" + index;
        if (cache.TryGetValue((key, dark), out var image)) return image;
        if (index == 8) return Drawing("globe", dark);
        bool pdf = index >= 17, printed = index is >= 4 and <= 7;
        int state = pdf ? index - 17 : printed ? index - 4 : index;
        var group = new DrawingGroup(); group.Children.Add(Drawing(printed ? "print" : "document", dark).Drawing);
        var accent = new SolidColorBrush(dark ? Color.FromRgb(133, 187, 250) : Color.FromRgb(36, 99, 168));
        if (pdf) group.Children.Add(new GeometryDrawing(null, new Pen(accent, 1.3), Geometry.Parse("M5,11 L5,7 L8,7 L8,9 L5,9")));
        if ((state & 1) != 0) group.Children.Add(new GeometryDrawing(null, new Pen(accent, 1.5), Geometry.Parse("M9,13 L11,15 L15,10")));
        if ((state & 2) != 0) group.Children.Add(new GeometryDrawing(accent, null, new EllipseGeometry(new Point(2, 3), 1.7, 1.7)));
        image = new DrawingImage(group); image.Freeze(); cache.Add((key, dark), image); return image;
    }

    private sealed class Source(string? glyph, ImageSource original, ImageSource? legacyDisabled) : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] is true ? glyph is null ? original : Drawing(glyph, values[1] is true)
                : values[2] is false && legacyDisabled is not null ? legacyDisabled : original;
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
