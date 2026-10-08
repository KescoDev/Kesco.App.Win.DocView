using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly FeatureEntryPoints? featureEntries;
    private readonly Dictionary<string, (Window View, Task Closed)> featureWindows = [];
    private Task OpenFeatureAsync(string key, Func<Window, Window>? factory)
    {
        if (closing || factory is null) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureWindows.Count >= 5) return Task.CompletedTask;
        var window = factory(this);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        featureWindows.Add(key, (window, closed.Task));
        window.Closed += (_, _) => { featureWindows.Remove(key); closed.TrySetResult(); };
        window.Show(); return Task.CompletedTask;
    }
    /// <summary>A failed child drain leaves the same child and parent alive for explicit close retry.</summary>
    private async Task CloseFeatureWindowsAsync()
    {
        foreach (var owned in featureWindows.Values.ToArray())
        {
            owned.View.Close();
            await owned.Closed.WaitAsync(TimeSpan.FromMinutes(3));
        }
    }
}
