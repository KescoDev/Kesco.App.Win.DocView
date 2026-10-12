using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Size = System.Windows.Size;
using Image = System.Windows.Controls.Image;
using SystemColors = System.Windows.SystemColors;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static int Visuals(string root)
    {
        var app = new System.Windows.Application();
        var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.ArchiveTreeHeader")!;
        var template = (DataTemplate)type.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
        var nodes = new[]
        {
            new FolderNode(new WorkFolderKey(1, null), "Рабочие документы", []),
            new FolderNode(new WorkFolderKey(1, 11), "Папка с документами", []),
            new FolderNode(new WorkFolderKey(1, 12), "Длинная подпись папки с непрочитанными документами", [])
        };
        int assets = 0;
        for (int index = 0; index < 18; index++)
        {
            using var stream = System.Windows.Application.GetResourceStream(new Uri("/DocView.Presentation.Wpf;component/Assets/Icons/tree-" + index.ToString("00") + ".png", UriKind.Relative))!.Stream;
            var bitmap = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.Single();
            if (bitmap.PixelWidth != 16 || bitmap.PixelHeight != 16) throw new InvalidDataException("PackagedLegacyTreeIconMismatch");
            assets++;
        }
        var cases = new List<object>();
        foreach (bool after in new[] { false, true }) foreach (double scale in new[] { 1d, 1.5d, 2d })
        {
            var tree = new TreeView { Background = SystemColors.WindowBrush };
            foreach (var node in nodes)
            {
                var item = new TreeViewItem { Header = after ? node : node.Caption, IsExpanded = false };
                if (after) item.HeaderTemplate = template;
                System.Windows.Automation.AutomationProperties.SetName(item, node.Caption);
                tree.Items.Add(item);
            }
            tree.Measure(new Size(480, 150)); tree.Arrange(new Rect(0, 0, 480, 150)); tree.UpdateLayout();
            var target = new RenderTargetBitmap((int)(480 * scale), (int)(150 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            target.Render(tree); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(target));
            string name = "tree-" + (after ? "after" : "before") + "-" + (int)(100 * scale) + ".png";
            using (var output = File.Create(Path.Combine(root, name))) encoder.Save(output);
            int icons = Descendants(tree).OfType<Image>().Count(x => x.Source is BitmapSource);
            if (after && icons != nodes.Length) throw new InvalidDataException("ActualHeaderIconsMissing");
            cases.Add(new { Image = name, RasterScalePercent = 100 * scale, Icons = icons, SourceCaptions = nodes.Length });
        }
        File.WriteAllText(Path.Combine(root, "visuals.json"), JsonSerializer.Serialize(new
        { Success = true, PackagedSourceIcons = assets, Cases = cases, ActualWpfHeaderTemplate = true, NativePerMonitorDpiVerified = false,
            ControlledRasterRendering = true, ProductionDocumentData = false }));
        app.Shutdown(); return 0;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index); yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
}
