using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Actual input only. F8 acknowledges a completed gesture; it does not invoke product handlers.
    private static async Task RunAttachmentClicksAsync(bool escapeOnly = false)
    {
        var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "click-fixture", NullLoggerFactory.Instance);
        for (int i = 1; i <= 8; i++)
        {
            string name = $"file-{i:00}.tif", path = Path.Combine(root, name);
            FixtureCorpus.WriteTiff(path, 32, 48, 1);
            using var registration = provider.RegisterImport(path);
            await workspace.AddLocalAsync(registration.Selection, name, OutputLocalProvenance.ImageFolder, default);
        }
        var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance);
        var window = new ImageOutputWindow(model, NullLoggerFactory.Instance) { ShowInTaskbar = true };
        TaskCompletionSource? acknowledgment = null;
        window.PreviewKeyDown += (_, e) => { if (e.Key == Key.F8) { e.Handled = true; acknowledgment?.TrySetResult(); } };
        window.Show();
        try
        {
            await Wait(() => model.Items.Count == 8 && model.Items.All(x => x.Editor?.CanEdit == true));
            var tabs = Find<TabControl>(window, "Output.Tabs");
            tabs.SelectedIndex = 1; await Settle(window);
            var files = Find<ListBox>(window, "Output.Attachments");
            var selected = model.Items[0]; files.SelectedItem = selected;
            var original = model.Items.ToArray();
            async Task Gesture(string phase, Func<bool> result)
            {
                acknowledgment = new(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Title = "C03: " + phase + " — F8 to verify";
                File.AppendAllText(Path.Combine(root, "input-phases.txt"), phase + Environment.NewLine);
                await acknowledgment.Task.WaitAsync(TimeSpan.FromSeconds(90));
                await Settle(window);
                Capture(window, phase + ".png");
                Check(result() && model.Items.All(x => x.Included), "C03:" + phase);
            }
            files.Height = 240; files.VerticalAlignment = VerticalAlignment.Top; await Settle(window);
            if (escapeOnly)
            {
                bool escapeSeen = false;
                files.QueryContinueDrag += (_, e) => escapeSeen |= e.EscapePressed;
                await Gesture("drag-escape", () => escapeSeen && tabs.SelectedIndex == 1 && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
                await Gesture("click-after-escape", () => tabs.SelectedIndex == 0 && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
                return;
            }
            await Gesture("blank-area", () => tabs.SelectedIndex == 1 && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
            files.Height = 70; await Settle(window);
            var scroll = Visuals(files).OfType<ScrollViewer>().Single();
            Check(scroll.ScrollableHeight > 0 && Visuals(files).OfType<ScrollBar>().Any(x => x.IsVisible), "C03:RealScrollbarPresent");
            await Gesture("scroll-arrow", () => tabs.SelectedIndex == 1 && scroll.VerticalOffset > 0 && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
            double offset = scroll.VerticalOffset;
            await Gesture("scroll-track", () => tabs.SelectedIndex == 1 && scroll.VerticalOffset != offset && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
            offset = scroll.VerticalOffset;
            await Gesture("scroll-thumb", () => tabs.SelectedIndex == 1 && scroll.VerticalOffset != offset && ReferenceEquals(model.Selected, selected) && model.Items.SequenceEqual(original));
            files.Height = 240; scroll.ScrollToTop(); await Settle(window);
            await Gesture("drag-outside", () => tabs.SelectedIndex == 1 && model.Items.SequenceEqual(original));
            await Gesture("ordinary-row-click", () => tabs.SelectedIndex == 0 && ReferenceEquals(model.Selected, selected));
            tabs.SelectedIndex = 1; await Settle(window);
            var reordered = new[] { original[1], original[0] }.Concat(original.Skip(2)).ToArray();
            await Gesture("drag-second-before-first", () => tabs.SelectedIndex == 1 && model.Items.SequenceEqual(reordered));
            files.SelectedItem = model.Items[0]; files.Focus();
            await Gesture("ctrl-down", () => tabs.SelectedIndex == 1 && ReferenceEquals(model.Items[1], original[1]) && ReferenceEquals(model.Selected, original[1]));
            await Gesture("ctrl-up", () => tabs.SelectedIndex == 1 && ReferenceEquals(model.Items[0], original[1]) && ReferenceEquals(model.Selected, original[1]));
            await Gesture("enter", () => tabs.SelectedIndex == 0 && ReferenceEquals(model.Selected, original[1]));
        }
        finally { await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
    }
}
