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
        ["Path.BrowseFolder"] = "toolbar-08.png",
        ["Archive.SearchFound"] = "toolbar-15.png",
        ["Toolbar.NewWindow"] = "toolbar-23.png",
        ["Toolbar.SavePart"] = "toolbar-32.png",
        ["Toolbar.SaveFragment"] = "toolbar-41.png",
        ["Send.CommonHeader"] = "send-five.png",
        ["Send.RecipientsHeader"] = "send-last.png",
        ["Send.PersonalHeader"] = "send-one.png",
        ["Send.SelectionHeader"] = "send-two.png",
        ["Columns.Up"] = "columns-up.png",
        ["Columns.Down"] = "columns-down.png",
        ["B15.Format.b"] = "html-bold.png",
        ["B15.Format.i"] = "html-italic.png",
        ["B15.Format.u"] = "html-underline.png",
        ["B15.Send"] = "action-email.png",
        ["DiskOutput.Save"] = "action-download.png",
        ["ArchiveOutput.Save"] = "action-download.png",
        ["Output.AddFiles"] = "output-clip.png",
        ["Document.Refresh"] = "toolbar-01.png",
        ["Signatures.Remove"] = "signature-remove.png",
        ["Document.Properties"] = "toolbar-39.png",
        ["Document.SendMessage"] = "toolbar-14.png",
        ["Preview.ShowWeb"] = "toolbar-40.png",
        ["Preview.First"] = "editor-previous.png",
        ["Preview.Last"] = "editor-next.png",
        ["Preview.Go"] = "editor-next.png",
        ["Preview.Edit"] = "vector-pencil",
        ["Editor.ReturnToPreview"] = "viewer-return.png",
        ["Properties.Rights.Previous"] = "editor-previous.png",
        ["Properties.Rights.Next"] = "editor-next.png",
        ["Properties.Persons.Previous"] = "editor-previous.png",
        ["Properties.Persons.Next"] = "editor-next.png",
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
        ["Editor.Menu.Undo"] = "editor-undo.png",
        ["Editor.Menu.Redo"] = "editor-redo.png",
        ["Editor.Menu.RotateLeft"] = "editor-rotate-left.png",
        ["Editor.Menu.RotateRight"] = "editor-rotate-right.png",
        ["Editor.Menu.FlipHorizontal"] = "editor-flip-x.png",
        ["Editor.Menu.FlipVertical"] = "editor-flip-y.png",
        ["Editor.Menu.Create.Marker"] = "toolbar-27.png",
        ["Editor.Menu.Create.Frame"] = "toolbar-28.png",
        ["Editor.Menu.Create.Text"] = "toolbar-29.png",
        ["Editor.Menu.Create.Note"] = "toolbar-30.png",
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
        ["Preview.RotateLeft"] = "editor-rotate-left.png",
        ["Preview.RotateRight"] = "editor-rotate-right.png",
        ["Preview.ShowThumbnails"] = "editor-thumbnails.png",
        ["Preview.Stamp"] = "toolbar-46.png",
        ["Preview.DSP"] = "toolbar-47.png",
        ["Menu.Print"] = "toolbar-13.png",
        ["Menu.Scan"] = "toolbar-11.png",
        ["Menu.GotoScan"] = "toolbar-19.png",
        ["Menu.GotoFax"] = "toolbar-20.png",
        ["Menu.Save"] = "toolbar-12.png",
        ["Menu.Properties"] = "toolbar-39.png",
        ["Toolbar.Properties"] = "toolbar-39.png",
        ["Menu.DiskFolder"] = "toolbar-08.png",
        ["Menu.Email"] = "toolbar-16.png"
    };
    // Fixed trusted set bounds the cache. UI callers create controls on their Dispatcher; frozen sources can be shared.
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.Ordinal);
    private static readonly Dictionary<BitmapSource, BitmapSource> OutputDisabledCache = [];
    /// <summary>Creates a fresh decorative Image for a known action; unknown actions retain their text.</summary>
    internal static Image? Create(string action, bool legacyOutputDisabled = false)
    {
        if (action == "Preview.Edit") return Pencil59();
        if (!Commands.TryGetValue(action, out string? file)) return null;
        if (!Cache.TryGetValue(file, out var source))
        {
            var uri = new Uri("/DocView.Presentation.Wpf;component/Assets/Icons/" + file, UriKind.Relative);
            var resource = System.Windows.Application.GetResourceStream(uri) ?? throw new InvalidDataException("Missing packaged command icon.");
            using (var stream = resource.Stream)
            {
                if (stream.Length > 65536) throw new InvalidDataException("Packaged command icon exceeds bounds.");
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var expected = file switch { "editor-fragment.png" => (Width: 17, Height: 17), "editor-dropdown.png" => (Width: 11, Height: 13),
                    "send-five.png" or "send-last.png" or "send-one.png" or "send-two.png" => (Width: 24, Height: 20), _ => (Width: 16, Height: 16) };
                if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth != expected.Width || decoder.Frames[0].PixelHeight != expected.Height)
                    throw new InvalidDataException("Invalid packaged command icon dimensions.");
                source = decoder.Frames[0]; source.Freeze();
            }
            Cache.Add(file, source);
        }
        var image = new Image { Source = source, Width = source.PixelWidth, Height = source.PixelHeight, Stretch = Stretch.None, Focusable = false, IsHitTestVisible = false };
        var style = new Style(typeof(Image));
        if (!legacyOutputDisabled)
        {
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .4)); style.Triggers.Add(disabled);
        }
        else
        {
            // Modern icon palettes retain their prior opacity behavior. Only Legacy output uses the native matrix.
            var disabled = new MultiTrigger();
            disabled.Conditions.Add(new System.Windows.Condition(UIElement.IsEnabledProperty, false));
            disabled.Conditions.Add(new System.Windows.Condition(ExperimentalVisualTheme.EnabledProperty, true));
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .4)); style.Triggers.Add(disabled);
        }
        image.Style = style;
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        ExperimentalIcons.Attach(image, action, legacyOutputDisabled ? OutputDisabled(source) : null);
        AutomationProperties.SetAutomationId(image, "Icon." + action); DialogCaptions.Name(image, "Иконка команды"); return image;
    }

    /// <summary>WinForms ControlPaint.DrawImageDisabled color matrix over a trusted existing output bitmap.</summary>
    /// <remarks>Alpha and dimensions are retained. Frozen sources bound this cache to the packaged icon allowlist;
    /// the raw assets and enabled appearance are untouched. No screenshot, file or external image is accepted.</remarks>
    private static BitmapSource OutputDisabled(BitmapSource source)
    {
        if (OutputDisabledCache.TryGetValue(source, out var cached)) return cached;
        var rgba = source.Format == PixelFormats.Bgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = checked(source.PixelWidth * 4);
        var pixels = new byte[checked(stride * source.PixelHeight)]; rgba.CopyPixels(pixels, stride, 0);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] == 0) continue;
            byte gray = (byte)Math.Clamp((int)(.2125 * pixels[i + 2] + .2577 * pixels[i + 1] + .0361 * pixels[i] + .38 * 255), 0, 255);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = gray;
        }
        var disabled = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        disabled.Freeze(); OutputDisabledCache.Add(source, disabled); return disabled;
    }
    private static Image Pencil59()
    {
        // Vector geometry stays sharp at fractional/high DPI and uses system theme colors.
        var drawing = new DrawingGroup(); var outline = new Pen(SystemColors.ControlTextBrush, .8);
        drawing.Children.Add(new GeometryDrawing(SystemColors.HighlightBrush, outline, Geometry.Parse("M3,10 L10,3 L13,6 L6,13 Z")));
        drawing.Children.Add(new GeometryDrawing(SystemColors.ControlLightLightBrush, outline, Geometry.Parse("M3,10 L6,13 L2,14 Z")));
        drawing.Children.Add(new GeometryDrawing(SystemColors.ControlTextBrush, null, Geometry.Parse("M2,14 L2.5,12 L4,13.5 Z")));
        drawing.Children.Add(new GeometryDrawing(SystemColors.ControlBrush, outline, Geometry.Parse("M10,3 L12,1 L15,4 L13,6 Z")));
        var source = new DrawingImage(drawing); source.Freeze();
        var image = new Image { Source = source, Width = 16, Height = 16, Stretch = Stretch.Uniform, Focusable = false, IsHitTestVisible = false };
        var style = new Style(typeof(Image)); var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .4)); style.Triggers.Add(disabled); image.Style = style;
        ExperimentalIcons.Attach(image, "Preview.Edit");
        AutomationProperties.SetAutomationId(image, "Icon.Preview.Edit"); DialogCaptions.Name(image, "Редактировать изображение"); return image;
    }
    /// <summary>Replaces a source icon-only command without changing its behavior or accessible caption.</summary>
    internal static void Toolbar(Button button, string action, string caption)
    {
        button.Content = Content(action, caption, iconOnly: true);
        button.ToolTip = caption;
        button.MinWidth = 25; button.MinHeight = 23; button.Height = 23; button.Padding = new Thickness(3, 1, 3, 1);
        button.BorderThickness = new Thickness(0); button.Background = Brushes.Transparent;
        AutomationProperties.SetName(button, caption);
        DesktopLanguagePresentation.Mark(button, FrameworkElement.ToolTipProperty);
        DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
    }
    /// <summary>Keeps a readable caption for ordinary buttons and accessible names when a toolbar displays only the icon.</summary>
    internal static object Content(string action, string caption, bool iconOnly = false, bool legacyOutputDisabled = false)
    {
        var image = Create(action, legacyOutputDisabled); if (image is null) return caption; if (iconOnly) return image;
        image.Margin = new Thickness(0, 0, 5, 0); var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(image);
        row.Children.Add(DialogCaptions.Static(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty)); return row;
    }
}
