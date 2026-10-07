using System.Runtime.InteropServices;
using System.Text.Json;

namespace DocView.LegacyIe.RuntimeProof;

/// <summary>Standalone first runtime proof. External pinned-guard supervisor owns its finite native lifetime.</summary>
/// <remarks>No argv addresses, registry writes, plugins, window.external or production pages. The fixed script exists
/// only in this process's owned loopback fixture. Managed Navigating is measured, never claimed as a resource filter.</remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0) return 2;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var form = new Form { Text = "DocView MSHTML runtime proof", ClientSize = new(850, 500) };
        using var browser = new WebBrowser
        {
            Dock = DockStyle.Fill,
            AllowWebBrowserDrop = false,
            IsWebBrowserContextMenuEnabled = false,
            ScriptErrorsSuppressed = true
        };
        form.Controls.Add(browser);
        int exit = 1; Task? run = null;
        form.Shown += (_, _) => run = RunAsync(form, browser, value => exit = value);
        try { Application.Run(form); return run?.IsCompleted == true ? exit : 1; }
        catch { return 1; }
    }

    private static async Task RunAsync(Form form, WebBrowser browser, Action<int> finish)
    {
        var fixture = new RuntimeFixture();
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        TaskCompletionSource? completion = null; Uri? requested = null;
        int blockedNavigations = 0, popupsBlocked = 0;
        var modes = new Dictionary<string, int>(StringComparer.Ordinal);
        bool script = false, normal = false;
        bool negativeCompleted = false;
        string? failure = null, negativeFailure = null;
        void Navigating(object? sender, WebBrowserNavigatingEventArgs e)
        {
            if (e.Url is null || e.Url.GetLeftPart(UriPartial.Authority) != fixture.Origin.GetLeftPart(UriPartial.Authority))
            { e.Cancel = true; blockedNavigations++; }
        }
        void Completed(object? sender, WebBrowserDocumentCompletedEventArgs e)
        {
            if (requested == e.Url && browser.Url == requested && browser.ReadyState == WebBrowserReadyState.Complete)
                completion?.TrySetResult();
        }
        void Popup(object? sender, System.ComponentModel.CancelEventArgs e) { e.Cancel = true; popupsBlocked++; }
        browser.Navigating += Navigating; browser.DocumentCompleted += Completed; browser.NewWindow += Popup;
        try
        {
            fixture.Start();
            foreach (string phase in new[] { "plain", "mode8", "mode11" })
            {
                requested = new(fixture.Origin, "/" + phase);
                completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                browser.Navigate(requested);
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token);
                object? result = browser.Document?.InvokeScript("docviewProof");
                if (Convert.ToInt32(result, System.Globalization.CultureInfo.InvariantCulture) != 171)
                    throw new InvalidOperationException("Fixed fixture script failed.");
                script = true;
                int mode = Convert.ToInt32(browser.Document!.InvokeScript("docviewMode"),
                    System.Globalization.CultureInfo.InvariantCulture);
                if (mode is < 0 or > 11) throw new InvalidOperationException("Invalid numeric document mode.");
                modes.Add(phase, mode);
            }
            // A cancelled cross-origin frame can prevent aggregate ReadyState.Complete.
            // It must not hide the already completed runtime proof or turn the policy failure into PASS.
            requested = new(fixture.Origin, "/negative");
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            browser.Navigate(requested);
            try
            {
                await completion.Task.WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token);
                negativeCompleted = true;
            }
            catch (TimeoutException error) { negativeFailure = error.GetType().Name; }
            // Finite settle interval belongs only to this network probe; native UI remains in Application.Run.
            await Task.Delay(TimeSpan.FromSeconds(2), lifetime.Token);
            form.ClientSize = new(900, 550); browser.Focus();
            normal = true; finish(0);
        }
        catch (Exception error) { failure = error.GetType().Name; finish(1); }
        finally
        {
            browser.Navigating -= Navigating; browser.DocumentCompleted -= Completed; browser.NewWindow -= Popup;
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                RuntimeProofSuccess = normal,
                FixedScriptSucceeded = script,
                NumericDocumentModes = modes,
                ManagedNavigationDenials = blockedNavigations,
                PopupDenials = popupsBlocked,
                NegativeResourceRequests = fixture.NegativeRequests,
                fixture.NegativeConnections,
                fixture.ClientDisconnects,
                NegativeMainDocumentCompleted = negativeCompleted,
                NegativeFailureType = negativeFailure,
                ResourceBoundaryValidated = false,
                RegistryWrites = false,
                ExternalBridge = false,
                MainDocumentCompletionObserved = modes.Count,
                ActualDpi = form.DeviceDpi,
                ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
                Os = Environment.OSVersion.Version.ToString(),
                Runtime = Environment.Version.ToString(),
                FailureType = failure
            }));
            await fixture.DisposeAsync();
            form.Close();
        }
    }
}
