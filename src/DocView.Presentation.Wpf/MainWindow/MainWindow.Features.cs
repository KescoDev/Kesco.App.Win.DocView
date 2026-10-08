using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly FeatureEntryPoints? featureEntries;
    /// <summary>Current authenticated native actor for a newly captured feature owner; never a synthetic fallback.</summary>
    internal int NativeFeatureActor => !closing && shell.OwnEmployeeId is > 0 ? shell.OwnEmployeeId.Value :
        throw new InvalidOperationException("Authenticated actor unavailable.");
    private readonly Dictionary<string, (Window View, Task Closed)> featureWindows = [];
    private Task? incomingConstruction;
    private Task OpenIncomingAddAsync()
    {
        if (closing || incomingConstruction is { IsCompleted: false } || featureEntries?.IncomingAdd is not { } factory ||
            workspace.ReadContext is not { } origin || workspace.Details is not { } document) return Task.CompletedTask;
        if (featureWindows.TryGetValue("IncomingAdd", out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureWindows.Count >= 6) return Task.CompletedTask;
        incomingConstruction = OpenAsync(); return incomingConstruction;
        async Task OpenAsync()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(1));
            var window = await factory(this, origin, document.DocumentId, deadline.Token);
            // Construction only reads capture facts. Register ownership before yielding or showing.
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            featureWindows.Add("IncomingAdd", (window, closed.Task));
            window.Closed += (_, _) => { featureWindows.Remove("IncomingAdd"); closed.TrySetResult(); };
            if (closing) { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); }
            else window.Show();
        }
    }
    private Task OpenFeatureAsync(string key, Func<Window, Window>? factory)
    {
        if (closing || factory is null) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureWindows.Count + (incomingConstruction is { IsCompleted: false } ? 1 : 0) >= 6) return Task.CompletedTask;
        var window = factory(this);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        featureWindows.Add(key, (window, closed.Task));
        window.Closed += (_, _) => { featureWindows.Remove(key); closed.TrySetResult(); };
        window.Show(); return Task.CompletedTask;
    }
    /// <summary>A failed child drain leaves the same child and parent alive for explicit close retry.</summary>
    private async Task CloseFeatureWindowsAsync()
    {
        if (incomingConstruction is { } pending)
            try { await pending; }
            catch (OperationCanceledException) { }
            catch (Exception) when (!featureWindows.ContainsKey("IncomingAdd")) { /* Failed read-only capture owns no window. */ }
        foreach (var owned in featureWindows.Values.ToArray())
        {
            owned.View.Close();
            await owned.Closed.WaitAsync(TimeSpan.FromMinutes(3));
        }
    }
}
