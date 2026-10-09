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
    private Task OpenExternalFoldersAsync(DocView.Application.LegacyWorkspaceContext kind, string? path = null)
    {
        if (closing || featureEntries?.ExternalFolders is not { } factory) return Task.CompletedTask;
        if (kind == DocView.Application.LegacyWorkspaceContext.SystemFolder && path is null)
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Папка документов", Multiselect = false };
            if (picker.ShowDialog(this) != true) return Task.CompletedTask;
            path = picker.FolderName;
        }
        string? captured = path;
        return OpenCapturedFeatureAsync("External" + kind + ":" + captured, token => factory(this, kind, captured, token));
    }
    private Task OpenIncomingFileAsync(string path) => featureEntries?.NativeIncomingFile is not { } factory
        ? Task.FromException(new DocView.Application.LegacyLaunchException("LaunchFileSourceUnavailable"))
        : OpenCapturedFeatureAsync("IncomingFile:" + path, token => factory(this, path, token));
    private Task OpenNativeFaxAsync(DocView.Domain.FaxDirection direction) => featureEntries?.ExternalFolders is not null
        ? OpenExternalFoldersAsync(direction == DocView.Domain.FaxDirection.Incoming ? DocView.Application.LegacyWorkspaceContext.FaxIn : DocView.Application.LegacyWorkspaceContext.FaxOut)
        : featureEntries?.NativeFax is not { } factory ? OpenFeatureAsync("Fax", featureEntries?.Fax)
        : OpenCapturedFeatureAsync("Fax" + direction, token => factory(this, direction, token));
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
    /// <summary>Captures the selected native image before any await; common menu binding is handed to its owner.</summary>
    internal Task OpenNativeImageDeleteAsync()
    {
        if (closing || nativeSave is null || model.Preview?.ContentContext is not { } origin || model.Preview.SelectedImage is not { } image)
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.CapabilityUnavailable);
        return OpenCapturedFeatureAsync("ImageDelete:" + image.ImageId,
            token => nativeSave.CreateImageDeletionWindowAsync(this, origin, image, token));
    }
    private Task OpenNativeMailAsync(bool history)
    {
        if (!history && featureEntries?.NativeMailSelection is { } selectedFactory)
        {
            if (closing || workspace.ReadContext is not { } context) return Task.CompletedTask;
            int[] ids = documents.SelectedItems.Cast<DocView.Presentation.Core.ArchiveDocumentRow>().Select(row => row.DocumentId).Distinct().ToArray();
            if (ids.Length is < 1 or > 16) return Task.CompletedTask;
            var selected = ids.Length == 1 && model.Preview?.SelectedImage is { } rendition && rendition.DocumentId == ids[0] ? rendition : null;
            return OpenCapturedFeatureAsync("Mail", token => selectedFactory(this, context, ids, selected, token));
        }
        string key = history ? "MailHistory" : "Mail";
        if (history ? featureEntries?.NativeMailHistory is null : featureEntries?.NativeMail is null)
            return OpenFeatureAsync(key, history ? featureEntries?.MailHistory : featureEntries?.Mail);
        if (closing || model.Preview?.ContentContext is not { } origin || model.Preview.SelectedImage is not { } image)
            return Task.CompletedTask;
        return OpenCapturedFeatureAsync(key, token => history ? featureEntries!.NativeMailHistory!(this, origin, image, token) :
            featureEntries!.NativeMail!(this, origin, image, null, token));
    }
    /// <summary>Response uses the history window's original image/context, never the later main selection.</summary>
    internal Task OpenNativeMailResponseAsync(DocView.Domain.DocumentReadContext origin, DocView.Domain.DocumentImageMetadata image,
        DocView.Domain.MailResponseContext response) => featureEntries?.NativeMail is not { } factory || response.ImageId != image.ImageId
        ? Task.CompletedTask : OpenCapturedFeatureAsync("Mail", token => factory(this, origin, image, response, token));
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
            window.Closed += (_, _) => { if (featureWindows.TryGetValue(key, out var owner) && ReferenceEquals(owner.View, window)) featureWindows.Remove(key); closed.TrySetResult(); };
            if (closing) { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); }
            else
            {
                try { window.Show(); }
                catch { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); throw; }
            }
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
