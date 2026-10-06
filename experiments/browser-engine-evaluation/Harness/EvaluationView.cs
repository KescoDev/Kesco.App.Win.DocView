using System.IO;
using System.Text.Json;
using System.Windows.Controls;
using DocView.Browser.Contracts;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DocView.BrowserEvaluation;

/// <summary>Experiment-only WPF technical adapter, initialized explicitly on its STA after attachment.</summary>
/// <remarks>Owns one WebView2 control and all event subscriptions. A shared environment/profile belongs to the probe.
/// Initialization cannot cancel native creation: on cancellation the control is disposed and the task is observed
/// with a five-second bound; the independent process supervisor handles native hangs. This in-process adapter
/// intentionally does not implement production child-HWND, IPC or fault isolation.</remarks>
internal sealed class EvaluationView : Grid, IDisposable
{
    private readonly BridgePolicy policy;
    private WebView2? browser;
    private TaskCompletionSource<bool>? navigation;
    private ulong navigationId;
    private bool disposed;
    internal int Accepted { get; private set; }
    internal int Rejected { get; private set; }
    internal int PopupsDenied { get; private set; }
    internal int DownloadsDenied { get; private set; }
    internal int NavigationsDenied { get; private set; }
    internal bool IsReady => !disposed && browser?.CoreWebView2 is not null;
    internal CoreWebView2 Core => browser?.CoreWebView2 ?? throw new InvalidOperationException("NotInitialized");
    internal EvaluationView(Uri origin) { policy = new(origin); }
    /// <summary>Transfers focus only to this owned native view; probe checks actual DOM focus before synthetic input.</summary>
    internal void FocusBrowser() => browser?.Focus();

    /// <summary>Lazy native creation; all settings/handlers precede the first meaningful fixture navigation.</summary>
    internal async Task InitializeAsync(CoreWebView2Environment environment, CancellationToken token)
    {
        Dispatcher.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed, this); token.ThrowIfCancellationRequested();
        if (browser is not null) throw new InvalidOperationException("AlreadyInitialized");
        browser = new WebView2(); Children.Add(browser);
        Task initialization = browser.EnsureCoreWebView2Async(environment);
        try { await initialization.WaitAsync(token); token.ThrowIfCancellationRequested(); }
        catch
        {
            Dispose();
            try { await initialization.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (TimeoutException) { throw new InvalidOperationException("InitializationDrainTimedOut"); }
            catch { }
            throw;
        }
        Core.Settings.IsScriptEnabled = true; Core.Settings.IsWebMessageEnabled = true;
        Core.Settings.AreHostObjectsAllowed = false; Core.Settings.AreDefaultScriptDialogsEnabled = false;
        Core.Settings.AreDefaultContextMenusEnabled = false; Core.Settings.AreDevToolsEnabled = false;
        Core.Settings.IsPasswordAutosaveEnabled = false; Core.Settings.IsGeneralAutofillEnabled = false;
        // Local synthetic fixture only. This is not a production default and not a telemetry-disable switch.
        Core.Settings.IsReputationCheckingRequired = false;
        Core.NavigationStarting += OnNavigationStarting; Core.NavigationCompleted += OnNavigationCompleted;
        Core.FrameNavigationStarting += OnFrameNavigationStarting;
        Core.WebMessageReceived += OnMessage; Core.NewWindowRequested += OnPopup;
        Core.DownloadStarting += OnDownload; Core.PermissionRequested += OnPermission;
        Core.ServerCertificateErrorDetected += OnCertificate; Core.ProcessFailed += OnProcessFailed;
        Core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        Core.WebResourceRequested += OnResource;
    }
    /// <summary>Serial current-navigation completion with caller budget; no page-loaded event is interpreted as saved data.</summary>
    internal async Task NavigateAsync(Uri address, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this); token.ThrowIfCancellationRequested();
        if (navigation is not null) throw new InvalidOperationException("NavigationBusy");
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        navigation = completion;
        try
        {
            Core.Navigate(address.AbsoluteUri);
            if (!await completion.Task.WaitAsync(token)) throw new InvalidOperationException("NavigationFailed");
        }
        finally { if (ReferenceEquals(navigation, completion)) navigation = null; }
    }
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!policy.Allows(e.Uri)) { e.Cancel = true; NavigationsDenied++; return; }
        navigationId = e.NavigationId; policy.Begin(e.Uri);
    }
    private void OnFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    { if (!policy.Allows(e.Uri)) { e.Cancel = true; NavigationsDenied++; } }
    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (disposed || e.NavigationId != navigationId) return;
        bool ready = e.IsSuccess && policy.Complete(Core.Source);
        if (ready && policy.Bootstrap is { } b)
            Core.PostWebMessageAsJson(JsonSerializer.Serialize(new
            { type = "docview-bootstrap", version = 1, sessionId = b.SessionId, capability = b.Capability, callbackUrl = b.CallbackUri, transports = new[] { "embedded-stdio" } }));
        navigation?.TrySetResult(ready);
    }
    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (disposed) return;
        // Core event is the top-level document event. No Frame.WebMessageReceived handler is registered.
        string json; try { json = e.TryGetWebMessageAsString(); } catch (ArgumentException) { Rejected++; return; }
        var proposal = policy.Accept(e.Source, true, json);
        if (proposal is null) { Rejected++; return; }
        if (!policy.Reply(proposal.SessionId, proposal.MessageId)) { Rejected++; return; }
        Accepted++;
        Core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        { type = "docview-selection-reply", version = 1, messageId = proposal.MessageId, state = "completed", code = "synthetic-only" }));
    }
    private void OnPopup(object? sender, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; PopupsDenied++; }
    private void OnDownload(object? sender, CoreWebView2DownloadStartingEventArgs e) { e.Cancel = true; DownloadsDenied++; }
    private static void OnPermission(object? sender, CoreWebView2PermissionRequestedEventArgs e) => e.State = CoreWebView2PermissionState.Deny;
    private static void OnCertificate(object? sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e) => navigation?.TrySetException(new InvalidOperationException("RuntimeProcessFailed"));
    private void OnResource(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (!policy.Allows(e.Request.Uri))
            e.Response = Core.Environment.CreateWebResourceResponse(new MemoryStream(), 403, "Denied", "Content-Length: 0");
    }
    /// <summary>Stops navigation, rejects late callbacks and detaches every handler before native disposal.</summary>
    public void Dispose()
    {
        Dispatcher.VerifyAccess(); if (disposed) return; disposed = true; policy.Close(); navigation?.TrySetCanceled();
        if (browser?.CoreWebView2 is { } core)
        {
            core.Stop(); core.NavigationStarting -= OnNavigationStarting; core.NavigationCompleted -= OnNavigationCompleted;
            core.FrameNavigationStarting -= OnFrameNavigationStarting; core.WebMessageReceived -= OnMessage;
            core.NewWindowRequested -= OnPopup; core.DownloadStarting -= OnDownload; core.PermissionRequested -= OnPermission;
            core.ServerCertificateErrorDetected -= OnCertificate; core.ProcessFailed -= OnProcessFailed; core.WebResourceRequested -= OnResource;
        }
        browser?.Dispose(); Children.Clear();
    }
}
