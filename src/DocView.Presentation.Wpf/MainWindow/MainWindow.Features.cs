using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly FeatureEntryPoints? featureEntries;
    /// <summary>Current authenticated native actor for a newly captured feature owner; never a synthetic fallback.</summary>
    internal int NativeFeatureActor => !closing && shell.OwnEmployeeId is > 0 ? shell.OwnEmployeeId.Value :
        throw new InvalidOperationException("Authenticated actor unavailable.");
    private readonly Dictionary<string, (Window View, Task Closed)> featureWindows = [];
    private readonly Dictionary<string, Task> featureConstructions = [];
    private Task OpenIncomingAddAsync()
    {
        if (closing || featureEntries?.IncomingAdd is not { } factory ||
            workspace.ReadContext is not { } origin || workspace.Details is not { } document) return Task.CompletedTask;
        return OpenCapturedFeatureAsync("IncomingAdd", token => factory(this, origin, document.DocumentId, token));
    }
    private Task OpenNativePrintAsync()
    {
        if (featureEntries?.NativePrint is not { } factory) return OpenFeatureAsync("Print", featureEntries?.Print);
        if (closing || model.Preview?.ContentContext is not { } origin || model.Preview.SelectedImage is not { } image)
            return Task.CompletedTask;
        return OpenCapturedFeatureAsync("Print", token => factory(this, origin, image, token));
    }
    /// <summary>Captures one immutable source before yielding; parent close observes construction and the actual child drain.</summary>
    private Task OpenCapturedFeatureAsync(string key, Func<CancellationToken, Task<Window>> factory)
    {
        if (closing) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureConstructions.TryGetValue(key, out var pending) && !pending.IsCompleted) return pending;
        if (featureWindows.Count + featureConstructions.Count(entry => !entry.Value.IsCompleted) >= 6) return Task.CompletedTask;
        var construction = OpenAsync(); featureConstructions[key] = construction; return construction;
        async Task OpenAsync()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(1));
            var window = await factory(deadline.Token);
            // Construction only reads capture facts. Register ownership before yielding or showing.
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            featureWindows.Add(key, (window, closed.Task));
            window.Closed += (_, _) => { featureWindows.Remove(key); closed.TrySetResult(); };
            if (closing) { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); }
            else window.Show();
        }
    }
    private Task OpenFeatureAsync(string key, Func<Window, Window>? factory)
    {
        if (closing || factory is null) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureConstructions.TryGetValue(key, out var pending) && !pending.IsCompleted) return pending;
        if (featureWindows.Count + featureConstructions.Count(entry => !entry.Value.IsCompleted) >= 6) return Task.CompletedTask;
        var window = factory(this);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        featureWindows.Add(key, (window, closed.Task));
        window.Closed += (_, _) => { featureWindows.Remove(key); closed.TrySetResult(); };
        window.Show(); return Task.CompletedTask;
    }
    /// <summary>A failed child drain leaves the same child and parent alive for explicit close retry.</summary>
    private async Task CloseFeatureWindowsAsync()
    {
        foreach (var pending in featureConstructions.ToArray())
            try { await pending.Value; }
            catch (OperationCanceledException) { }
            catch (Exception) when (!featureWindows.ContainsKey(pending.Key)) { /* Failed read-only capture owns no window. */ }
        foreach (var owned in featureWindows.Values.ToArray())
        {
            owned.View.Close();
            await owned.Closed.WaitAsync(TimeSpan.FromMinutes(3));
        }
    }
}
