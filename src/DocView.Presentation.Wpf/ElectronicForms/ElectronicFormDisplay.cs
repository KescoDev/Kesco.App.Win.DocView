using System.Windows.Controls;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
    private CancellationTokenSource? exitLifetime;
    private Task? exitObservation;
    public event Action<ElectronicFormDisplayState>? StateChanged;
    public Task ShowAsync(Uri address, CancellationToken token) => ShowCoreAsync(address, false, token);
    public Task ShowDocumentAsync(Uri address, CancellationToken token) => ShowCoreAsync(address, true, token);
    private async Task ShowCoreAsync(Uri address, bool authorizedDocument, CancellationToken token)
    {
        surface.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        await ClearAsync(token); token.ThrowIfCancellationRequested();
        var policy = routing ?? BrowserCompatibilityConfiguration.Parse(null, origins);
        var allowed = new HashSet<string>(origins, StringComparer.Ordinal);
        if (authorizedDocument) allowed.Add(BrowserOrigins.Origin(address));
        if (allowed.Count > 16) throw new DocView.Application.DocumentContentException("Для этой формы настроено слишком много адресов перенаправления (не более 16).");
        var selected = authorizedDocument ? policy.SelectDocumentExecutable(address, executable) : policy.SelectExecutable(address, executable);
        logger.LogInformation("Electronic form browser selected: {BrowserEngine}, address source {AddressSource}",
            authorizedDocument ? policy.EngineForDocument(address) : policy.EngineFor(address), authorizedDocument ? "AuthorizedDocumentType" : "ConfiguredWorkflow");
        var browser = new NativeBrowserView(selected, logger); current = browser; browser.StateChanged += Changed; surface.Content = browser;
        try
        {
            await browser.ShowAsync(address, allowed, null, token);
            token.ThrowIfCancellationRequested();
            exitLifetime = new(); exitObservation = ObserveExitAsync(browser, exitLifetime.Token);
        }
        catch { await ClearAsync(CancellationToken.None); throw; }
    }
    public async Task ClearAsync(CancellationToken token)
    {
        surface.Dispatcher.VerifyAccess();
        // Shutdown observes owned native resources even if the superseding navigation token is already canceled.
        var browser = current;
        if (browser is null) return;
        exitLifetime?.Cancel();
        if (exitObservation is { } observation) await observation;
        exitObservation = null; exitLifetime?.Dispose(); exitLifetime = null;
        browser.StateChanged -= Changed;
        await browser.DisposeAsync();
        if (ReferenceEquals(current, browser)) current = null;
        if (ReferenceEquals(surface.Content, browser)) surface.Content = null;
    }
    // The shared transport aborts its event queue on unexpected EOF. Observe the attached native owner
    // independently so an already accepted form still reports a late exit. This never terminates a PID.
    private async Task ObserveExitAsync(NativeBrowserView browser, CancellationToken token)
    {
        var ids = new HashSet<int>();
        EnumChildWindows(browser.Handle, (handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint id);
            if (id != 0 && id != Environment.ProcessId) ids.Add(checked((int)id));
            return true;
        }, IntPtr.Zero);
        if (ids.Count != 1) { Report(); return; }
        try
        {
            using var native = Process.GetProcessById(ids.Single());
            // Pin this actual lifetime before awaiting; PID reuse cannot turn the observation into a new process.
            _ = native.Handle;
            using var owner = Process.GetCurrentProcess();
            if (native.SessionId != owner.SessionId) { Report(); return; }
            await native.WaitForExitAsync(token);
            if (!token.IsCancellationRequested) Report();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                logger.LogWarning("Electronic form native exit observation failed: {ExceptionType}", error.GetType().Name);
                Report();
            }
        }
        void Report()
        {
            if (!token.IsCancellationRequested && ReferenceEquals(current, browser))
                StateChanged?.Invoke(ElectronicFormDisplayState.Failed);
        }
    }
    private delegate bool EnumCallback(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr handle, EnumCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    private void Changed(object? sender, BrowserNotice notice)
    {
        if (!ReferenceEquals(sender, current)) return;
        if (notice.State == BrowserState.Loaded) StateChanged?.Invoke(ElectronicFormDisplayState.Loaded);
        else if (notice.State == BrowserState.Blocked) StateChanged?.Invoke(ElectronicFormDisplayState.Blocked);
        else if (notice.State is BrowserState.Failed or BrowserState.Closed) StateChanged?.Invoke(ElectronicFormDisplayState.Failed);
    }
}
