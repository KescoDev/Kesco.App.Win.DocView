using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 4) return 2;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(95));
        while (!File.Exists(args[0])) await Task.Delay(20, deadline.Token);
        string evidence = args[1], executable = args[2];
        var checks = new List<string>(); string? failure = null; uint dpi = 0;
        Process? main = null;
        try
        {
            if (!Path.IsPathFullyQualified(executable) || Path.GetFileName(executable) != "DocView.exe" ||
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))) != args[3]) throw new InvalidOperationException("AppHostPinMismatch");
            checks.Add("PinnedActualDocViewExe");
            string assembly = Path.Combine(Path.GetDirectoryName(executable)!, "DocView.Presentation.Wpf.dll");
            string assemblyHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly)));
            string logs = Path.Combine(evidence,"Logs"), profile = Path.Combine(evidence,"profile.json");
            main = Process.Start(new ProcessStartInfo(executable, $"--demo --full-page-cache false --demo-display-profile \"{profile}\" --log-directory \"{logs}\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = evidence }) ?? throw new InvalidOperationException("ActualEntryStartFailed");
            var root = await WaitWindow(main, "DocView.MainWindow", deadline.Token);
            nint hwnd = (nint)root.Current.NativeWindowHandle; dpi = GetDpiForWindow(hwnd);
            checks.Add("ActualMainOwnedHwnd");
            await Wait(() => Find(root,"Archive.SendMessage") is not null,deadline.Token); checks.Add("ActualMainControls");
            // Expanding UIA menus stays in this exact PID/HWND; identical child IDs never
            // resolve against the desktop or another invocation.
            Expand(root,"Menu.Settings");
            checks.Add("SettingsMenuExpanded");
            await Click(root,"Menu.WorkflowSettings",deadline.Token);
            checks.Add("WorkflowMenuInvoked");
            var workflow = await WaitWindow(main,"Settings.Workflow.Window",deadline.Token);
            await Click(workflow,"Settings.Workflow.Defaults",deadline.Token);
            await Click(workflow,"Settings.Workflow.Cancel",deadline.Token);
            await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Settings.Workflow.Window"),deadline.Token);
            checks.Add("ActualWorkflowDetachedDefaultsCancel");
            root = await WaitWindow(main,"DocView.MainWindow",deadline.Token);
            Expand(root,"Menu.Settings"); await Click(root,"Menu.FaxSettings",deadline.Token);
            var fax = await WaitWindow(main,"Settings.Faxes.Window",deadline.Token);
            await Click(fax,"Settings.Faxes.Cancel",deadline.Token); checks.Add("ActualFaxSettingsEntry");
            root = await WaitWindow(main,"DocView.MainWindow",deadline.Token);
            ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Maximized);
            ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Normal);
            await Wait(()=>root.Current.BoundingRectangle.Width>500,deadline.Token); checks.Add("ActualMaximizeRestore");
            ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).Close();
            await main.WaitForExitAsync(deadline.Token);
            if (main.ExitCode!=0) throw new InvalidOperationException("ActualEntryNonzeroExit"); checks.Add("ActualMainNormalExit");
            var stages = Directory.GetFiles(logs,"*.jsonl",SearchOption.AllDirectories).SelectMany(File.ReadLines)
                .Select(x=>JsonDocument.Parse(x)).Where(x=>x.RootElement.TryGetProperty("Properties",out var p)&&p.TryGetProperty("Stage",out _))
                .Select(x=>x.RootElement.GetProperty("Properties")).Select(x=>(Stage:x.GetProperty("Stage").GetString(),Tick:x.GetProperty("Timestamp").GetInt64())).ToArray();
            long Stage(string name) => stages.Single(x=>x.Stage==name).Tick;
            if (!(Stage("SplashFirstPaint") < Stage("ConfigurationStarting") && Stage("ConfigurationStarting") < Stage("ConfigurationLoaded") &&
                  Stage("ConfigurationLoaded") < Stage("SplashClosed"))) throw new InvalidOperationException("ActualStartupStageOrderFailed");
            checks.Add("ActualSplashFirstPaintBeforeConfiguration"); checks.Add("ActualSplashClosedAfterMainReady");
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly))) != assemblyHash) throw new InvalidOperationException("SourceBinaryChangedDuringProof");
            checks.Add("ManagedBinaryStable");
            File.WriteAllText(Path.Combine(evidence,"actual-entry.json"),JsonSerializer.Serialize(new{Success=true,Checks=checks,NativeDpi=dpi,AssemblySha256=assemblyHash,Stages=stages.Select(x=>new{x.Stage,x.Tick}),DatabaseWrites=false,NewPublication=false}));
            return 0;
        }
        catch(Exception error)
        {
            failure = error is InvalidOperationException ? error.Message : error.GetType().Name;
            File.WriteAllText(Path.Combine(evidence,"actual-entry.json"),JsonSerializer.Serialize(new{Success=false,Failure=failure,Checks=checks,NativeDpi=dpi,DatabaseWrites=false,NewPublication=false}));
            return 1; // The finite outer job supervisor owns any surviving descendants.
        }
        finally
        {
            if (main is not null)
            {
                if (!main.HasExited)
                {
                    try
                    {
                        foreach(var window in OwnWindows(main.Id).Where(x=>Id(x) is "DocView.MainWindow" or "Startup.Error.Window"))
                            ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close();
                        using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await main.WaitForExitAsync(drain.Token);
                    }
                    catch(Exception error) when(error is ElementNotAvailableException or InvalidOperationException or OperationCanceledException) { }
                }
                main.Dispose();
            }
        }
    }
    private static AutomationElement? Find(AutomationElement root,string id) => root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
    private static async Task Click(AutomationElement root,string id,CancellationToken token)
    { await Wait(()=>Find(root,id)?.Current.IsEnabled==true,token); ((InvokePattern)Find(root,id)!.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); }
    private static void Expand(AutomationElement root,string id) => ((ExpandCollapsePattern)(Find(root,id)??throw new InvalidOperationException("MenuMissing:"+id)).GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
    private static async Task Wait(Func<bool> predicate,CancellationToken token)
    { while(!predicate()) await Task.Delay(20,token); }
    private static async Task<AutomationElement> WaitWindow(Process process,string id,CancellationToken token)
    {
        while(!process.HasExited)
        {
            var windows=OwnWindows(process.Id);
            if(windows.Any(x=>Id(x)=="Startup.Error.Window")) throw new InvalidOperationException("ActualStartupErrorWindow");
            if(windows.FirstOrDefault(x=>Id(x)==id) is {} window) return window;
            await Task.Delay(20,token);
        }
        throw new InvalidOperationException("OwnerExitedBeforeWindow:"+id);
    }
    private static string? Id(AutomationElement element)
    { try { return element.Current.AutomationId; } catch(ElementNotAvailableException){return null;} }
    private static List<AutomationElement> OwnWindows(int pid)
    {
        var result=new List<AutomationElement>();
        EnumWindows((hwnd,_)=>
        {
            GetWindowThreadProcessId(hwnd,out uint owner);
            if(owner==(uint)pid && IsWindowVisible(hwnd))
            { try { result.Add(AutomationElement.FromHandle(hwnd)); } catch(ElementNotAvailableException){} }
            return true;
        },0);return result;
    }
    private delegate bool EnumCallback(nint hwnd,nint state);
    [DllImport("user32.dll")]private static extern bool EnumWindows(EnumCallback callback,nint state);
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(nint hwnd,out uint processId);
    [DllImport("user32.dll")]private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")]private static extern bool IsWindowVisible(nint hwnd);
}
