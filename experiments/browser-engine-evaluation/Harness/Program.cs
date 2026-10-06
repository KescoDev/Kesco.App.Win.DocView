using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace DocView.BrowserEvaluation;

/// <summary>Explicit synthetic-only probe entry point; build and headless tests never initialize a browser.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 4 || !Regex.IsMatch(args[1], "^[a-z0-9-]{1,40}$") ||
            !Regex.IsMatch(args[2], "^[a-z0-9-]{1,40}$") || !int.TryParse(args[3], out int count) || count is < 1 or > 3) return 2;
        string scenario = args[0], run = args[1], profile = args[2];
        if (scenario is not ("normal" or "absent" or "init-failure" or "cancel" or "owner-close" or "hang")) return 2;
        string root = FindRoot(); string output = Path.Combine(root, ".local", "runs", run);
        if (!Directory.Exists(output)) return 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exit = 1; Task? work = null;
        app.Startup += (_, _) => work = RunAsync(app, scenario, count, Path.Combine(root, ".local", "profiles", profile), output, value => exit = value);
        try { app.Run(); }
        catch { return 1; }
        if (work is null || !work.IsCompletedSuccessfully) return 1;
        return exit;
    }
    private static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Core", "Evaluation.Core.csproj"))) return dir.FullName;
        throw new InvalidOperationException("ExperimentRootMissing");
    }
    private static async Task RunAsync(System.Windows.Application app, string scenario, int count, string profile, string output, Action<int> setExit)
    {
        var measurements = new Dictionary<string, object?> { ["scenario"] = scenario, ["views"] = count, ["sdk"] = "1.0.4258.31" };
        Window? window = null; var views = new List<EvaluationView>();
        using var owner = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var start = Stopwatch.StartNew();
        async Task Stage(string value) => await File.WriteAllTextAsync(Path.Combine(output, "stage.txt"), value);
        try
        {
            // No native initialization until the independent supervisor owns our process tree.
            using (var admission = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                while (!File.Exists(Path.Combine(output, "gate"))) await Task.Delay(25, admission.Token);
            await Stage("Detection");
            string runtime;
            try
            {
                runtime = scenario == "absent" ? "" : CoreWebView2Environment.GetAvailableBrowserVersionString(null,
                    new CoreWebView2EnvironmentOptions { ReleaseChannels = CoreWebView2ReleaseChannels.Stable });
            }
            catch (WebView2RuntimeNotFoundException) { runtime = ""; }
            if (runtime.Length == 0)
            { measurements["outcome"] = "Unavailable"; setExit(scenario == "absent" ? 0 : 3); return; }
            measurements["runtime"] = runtime;
            await using var fixture = new FixtureServer();
            var panel = new UniformGrid { Rows = 1, Columns = count };
            window = new Window { Title = "DocView browser evaluation — synthetic only", Width = 1050, Height = 650, Content = panel };
            window.Closing += (_, _) => owner.Cancel();
            for (int i = 0; i < count; i++) { var view = new EvaluationView(fixture.Origin); views.Add(view); panel.Children.Add(view); }
            measurements["lazyBeforeInitialize"] = views.All(v => !v.IsReady);
            window.Show();
            await Stage("EnvironmentCreation");
            if (scenario == "hang") { await Task.Delay(Timeout.InfiniteTimeSpan, owner.Token); return; }
            var options = new CoreWebView2EnvironmentOptions
            { IsCustomCrashReportingEnabled = true, AllowSingleSignOnUsingOSPrimaryAccount = false, ReleaseChannels = CoreWebView2ReleaseChannels.Stable };
            Task<CoreWebView2Environment> creation = CoreWebView2Environment.CreateAsync(
                scenario == "init-failure" ? Path.Combine(output, "missing-runtime") : null, profile, options);
            CoreWebView2Environment environment;
            try { environment = await creation.WaitAsync(owner.Token); }
            catch (OperationCanceledException)
            {
                // Observe non-cancellable native creation; independent supervisor owns the finite process-level bound.
                try { await creation.WaitAsync(TimeSpan.FromSeconds(5)); } catch (TimeoutException) { throw new InvalidOperationException("EnvironmentDrainTimedOut"); } catch { }
                throw;
            }
            measurements["environmentMs"] = start.Elapsed.TotalMilliseconds;
            await Stage("ViewInitialization");
            if (scenario == "cancel")
            {
                Task initialization = views[0].InitializeAsync(environment, owner.Token);
                owner.Cancel(); await initialization; owner.Token.ThrowIfCancellationRequested();
            }
            foreach (var view in views) await view.InitializeAsync(environment, owner.Token);
            await Stage("ViewsInitialized");
            if (scenario == "owner-close")
            {
                Task pending = views[0].NavigateAsync(new(fixture.Origin, "form"), owner.Token);
                window.Close();
                try { await pending; } catch (OperationCanceledException) when (owner.IsCancellationRequested) { }
                measurements["pendingNavigationObserved"] = pending.IsCompleted;
                measurements["outcome"] = "OwnerClosed"; setExit(0); return;
            }
            foreach (var view in views)
            {
                await view.NavigateAsync(new(fixture.Origin, "static"), owner.Token);
                await Stage("StaticLoaded");
                Require(await view.Core.ExecuteScriptAsync("!!document.querySelector('#document')") == "true", "StaticDocument");
                measurements.TryAdd("firstStaticLoadedMs", start.Elapsed.TotalMilliseconds);
                await view.NavigateAsync(new(fixture.Origin, "redirect"), owner.Token);
                Require(view.Core.Source.EndsWith("/static", StringComparison.Ordinal), "Redirect");
                await view.NavigateAsync(new(fixture.Origin, "form"), owner.Token);
                await Stage("FormLoaded");
                await UntilAsync(async () => await view.Core.ExecuteScriptAsync("!!bootstrap") == "true", owner.Token);
                Require(await view.Core.ExecuteScriptAsync("document.querySelector('#form').checkValidity()") == "false", "Validation");
                await view.Core.ExecuteScriptAsync("document.querySelector('#value').value='synthetic';document.querySelector('#form').requestSubmit();");
                await UntilAsync(async () => await view.Core.ExecuteScriptAsync("document.querySelector('#state').textContent==='acknowledged'") == "true", owner.Token);
                Require(view.Accepted == 1, "SaveBridge");
                await Stage("FormSaved");
                Require(await view.Core.ExecuteScriptAsync("document.cookie.includes('fixture=synthetic')") == "true", "Cookie");
                await view.Core.ExecuteScriptAsync("chrome.webview.postMessage('invalid');window.open('/static');");
                await UntilAsync(() => Task.FromResult(view.PopupsDenied == 1 && view.Rejected >= 1), owner.Token);
                await view.Core.ExecuteScriptAsync("const a=document.createElement('a');a.href='/download';a.download='fixture.txt';a.click();");
                await UntilAsync(() => Task.FromResult(view.DownloadsDenied == 1), owner.Token);
                await view.Core.ExecuteScriptAsync("location.href='https://example.invalid/';");
                await UntilAsync(() => Task.FromResult(view.NavigationsDenied >= 1), owner.Token);
                Require(!view.Core.Source.StartsWith("https:", StringComparison.Ordinal), "OriginDenied");
            }
            window.Width = 850; window.Height = 550; window.UpdateLayout(); window.Activate(); views[0].FocusBrowser();
            await views[0].Core.ExecuteScriptAsync("document.querySelector('#value').value='';document.querySelector('#value').focus();");
            await UntilAsync(async () => await views[0].Core.ExecuteScriptAsync("document.hasFocus()&&document.activeElement.id==='value'") == "true", owner.Token);
            var keyboard = NativeInput.SendSyntheticCharacter(window, 'Z'); bool input = keyboard.Sent;
            if (input) await UntilAsync(async () => await views[0].Core.ExecuteScriptAsync("document.querySelector('#value').value==='Z'") == "true", owner.Token);
            measurements["keyboardInput"] = input;
            if (!input) { measurements["keyboardBlocker"] = keyboard.Code; measurements["keyboardNativeError"] = keyboard.NativeError; }
            var dpi = VisualTreeHelper.GetDpi(window);
            measurements["dpiX"] = dpi.PixelsPerInchX; measurements["resizeExtent"] = views[0].ActualWidth;
            Require(views[0].ActualWidth > 0 && views[0].ActualHeight > 0, "Resize");
            measurements["loadedAndSavedMs"] = start.Elapsed.TotalMilliseconds;
            measurements["saves"] = fixture.Saves; measurements["accepted"] = views.Sum(v => v.Accepted);
            measurements["popupsDenied"] = views.Sum(v => v.PopupsDenied); measurements["downloadsDenied"] = views.Sum(v => v.DownloadsDenied);
            Require(fixture.Saves == count, "SaveCount");
            measurements["outcome"] = "Completed"; setExit(0);
            await Stage("Completed");
            // A finite observation interval for supervisor process/network sampling; not a traffic-isolation claim.
            await Task.Delay(TimeSpan.FromSeconds(2), owner.Token);
            await Stage("ObservationDone");
        }
        catch (OperationCanceledException) when (owner.IsCancellationRequested)
        { measurements["outcome"] = scenario == "cancel" ? "Cancelled" : "TimedOut"; setExit(scenario == "cancel" ? 0 : 1); }
        catch (Exception error)
        {
            measurements["outcome"] = scenario == "init-failure" && error is WebView2RuntimeNotFoundException ? "InitializationUnavailable" : "Failed";
            measurements["errorType"] = error.GetType().Name; setExit(scenario == "init-failure" && error is WebView2RuntimeNotFoundException ? 0 : 1);
        }
        finally
        {
            try
            {
                await Stage("DisposeViews");
                foreach (var view in views) view.Dispose(); window?.Close();
                await Stage("ViewsDisposed");
                measurements["ownerReleased"] = views.All(v => !v.IsReady); measurements["elapsedMs"] = start.Elapsed.TotalMilliseconds;
                await File.WriteAllTextAsync(Path.Combine(output, "result.json"), JsonSerializer.Serialize(measurements, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { setExit(1); }
            finally { app.Shutdown(); }
        }
    }
    private static async Task UntilAsync(Func<Task<bool>> predicate, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token); wait.CancelAfter(TimeSpan.FromSeconds(5));
        while (!await predicate()) await Task.Delay(25, wait.Token);
    }
    private static void Require(bool value, string code) { if (!value) throw new InvalidOperationException(code); }
}
