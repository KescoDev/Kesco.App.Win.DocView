using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DocView.Presentation.Core;

internal sealed class LayoutTrace56 : IDisposable
{
    readonly DocumentEditorViewModel editor;
    readonly ScrollViewer page;
    readonly ConcurrentQueue<object> samples = new();
    readonly System.Threading.Timer timer;
    long sequence;
    internal LayoutTrace56(DocumentEditorViewModel editor, ScrollViewer page, string root)
    {
        this.editor = editor; this.page = page;
        editor.PropertyChanged += Changed; page.ScrollChanged += Scrolled;
        timer = new(_ => File.WriteAllText(Path.Combine(root, "layout-ring.json"), JsonSerializer.Serialize(samples.ToArray())), null, 1000, 1000);
    }
    void Changed(object? sender, PropertyChangedEventArgs args) => Capture("Editor");
    void Scrolled(object sender, ScrollChangedEventArgs args) => Capture("Scroll");
    void Capture(string kind)
    {
        samples.Enqueue(new { Sequence = ++sequence, Kind = kind, Utc = DateTime.UtcNow, editor.CurrentPageNumber,
            Revision = editor.State?.Graph.Revision, editor.IsBusy, editor.IsRendering, Frame = editor.Frame is not null,
            page.ViewportWidth, page.ViewportHeight, page.ExtentWidth, page.ExtentHeight,
            HorizontalBar = page.ComputedHorizontalScrollBarVisibility.ToString(), VerticalBar = page.ComputedVerticalScrollBarVisibility.ToString(),
            LayoutWidth = editor.DisplayLayout?.Width, LayoutHeight = editor.DisplayLayout?.Height });
        while (samples.Count > 128) samples.TryDequeue(out _);
    }
    public void Dispose() { editor.PropertyChanged -= Changed; page.ScrollChanged -= Scrolled; timer.Dispose(); }
}
