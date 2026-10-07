using System.Windows.Controls;
using DocView.Browser.Wpf;
using DocView.Browser.Contracts;
using DocView.Presentation.Core;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>WPF/native form lifetime adapter borrowed by the portable electronic-form controller.</summary>
/// <remarks>Owns one browser at a time, attached before asynchronous startup. Controller serializes show/clear on
/// this visual's Dispatcher. Clear awaits the browser process/job before detaching its HWND; no native child outlives
/// the surface. Production navigation is limited to composition's explicit origins. This is read-only B10 navigation;
/// form-save/signature and selector draft sessions retain their separate Application contracts.</remarks>
internal sealed class ElectronicFormDisplay(ContentControl surface, string executable, IReadOnlySet<string> origins, ILogger logger,
    BrowserCompatibilityConfiguration? compatibility = null) : IElectronicFormDisplay
{
    private readonly BrowserCompatibilityConfiguration? routing = compatibility ?? ElectronicFormBrowserComposition.Configuration;
    private NativeBrowserView? current;
    public event Action<ElectronicFormDisplayState>? StateChanged;
    public async Task ShowAsync(Uri address, CancellationToken token)
    {
        surface.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        await ClearAsync(token); token.ThrowIfCancellationRequested();
        var browser = new NativeBrowserView(routing?.SelectExecutable(address, executable) ?? executable, logger); current = browser; browser.StateChanged += Changed; surface.Content = browser;
        try { await browser.ShowAsync(address, origins, null, token); }
        catch { await ClearAsync(CancellationToken.None); throw; }
    }
    public async Task ClearAsync(CancellationToken token)
    {
        surface.Dispatcher.VerifyAccess();
        // Shutdown observes owned native resources even if the superseding navigation token is already canceled.
        var browser = current; current = null;
        if (browser is null) return;
        browser.StateChanged -= Changed;
        try { await browser.DisposeAsync(); } finally { if (ReferenceEquals(surface.Content, browser)) surface.Content = null; }
    }
    private void Changed(object? sender, BrowserNotice notice)
    {
        if (!ReferenceEquals(sender, current)) return;
        if (notice.State == BrowserState.Loaded) StateChanged?.Invoke(ElectronicFormDisplayState.Loaded);
        else if (notice.State == BrowserState.Blocked) StateChanged?.Invoke(ElectronicFormDisplayState.Blocked);
        else if (notice.State is BrowserState.Failed or BrowserState.Closed) StateChanged?.Invoke(ElectronicFormDisplayState.Failed);
    }
}
