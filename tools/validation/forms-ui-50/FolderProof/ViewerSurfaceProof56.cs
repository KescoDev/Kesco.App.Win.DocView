using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

internal static class ViewerSurfaceProof56
{
    internal static async Task<bool> Run(SqlDocumentContentReader reader, ILoggerFactory logs, CancellationToken token)
    {
        await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"), logs.CreateLogger<ProcessPageRenderer>());
        await using var viewer = new PreviewViewModel(new DocumentContentCatalog(reader, reader, renderer, logs.CreateLogger<DocumentContentCatalog>()));
        await viewer.SelectContextAsync(new DocumentNodeContext(119), new DocumentDetails(119, "fixture", "fixture", "", null, "", 0, null, default, default), token);
        var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DocumentContentSurface", true)!;
        var constructor = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var parameters = constructor.GetParameters();
        var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        values[0] = viewer; values[1] = logs.CreateLogger("ViewerSurface.Proof56");
        var surface = (FrameworkElement)constructor.Invoke(values);
        var window = new Window { Content = surface, Width = 780, Height = 650, Title = "DocView owned viewer56 proof" };
        int scrollChanges = 0;
        try
        {
            window.Show();
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task.WaitAsync(TimeSpan.FromSeconds(15), token);
            var scroll = (ScrollViewer)type.GetField("scroll", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!;
            scroll.ScrollChanged += (_, _) => scrollChanges++;
            foreach (var mode in new[] { EditorDisplayMode.FitWidth, EditorDisplayMode.FitHeight, EditorDisplayMode.FitPage, EditorDisplayMode.PixelPercent, EditorDisplayMode.FitWidth })
            {
                viewer.SetDisplayMode(mode); window.Width += 31; window.Height -= 9;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task.WaitAsync(TimeSpan.FromSeconds(15), token);
                await Task.Delay(50, token);
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (viewer.Thumbnails?.Visible.Count is not > 0 || viewer.Thumbnails.Visible.Any(row => row.Frame is null))
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException("Actual viewer thumbnails did not settle.");
                await Task.Delay(30, token);
            }
            if (viewer.Frame is null || scrollChanges > 200) throw new InvalidOperationException("Viewer scrollbar/frame feedback did not settle.");
            return true;
        }
        finally { await ((IAsyncDisposable)surface).DisposeAsync(); window.Content = null; window.Close(); }
    }
}
