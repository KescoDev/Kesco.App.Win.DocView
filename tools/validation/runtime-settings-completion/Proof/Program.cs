using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static string currentStep="Admission";
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length==2 && args[0]=="CallbackReceiver")return CallbackReceiver(args[1]);
        if(args.Length==2 && args[0]=="CallbackReceiverSearch")return CallbackReceiver(args[1],1001);
        if(args.Length==5 && args[4] is "Producer" or "NativeSql")return ProducerRun(args,args[4]=="NativeSql");
        if(args.Length==5 && args[4]=="Callback")return CallbackRunAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualCallback")return ActualCallbackAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualNotifications")return ActualNotificationsAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ColdWorker")return ColdWorkerAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualReadiness")return ActualReadinessAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualNonFaxWindows")return ActualNonFaxWindowsAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualSingleInstance")return ActualSingleInstanceAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="NonFaxStandRoot")return NonFaxStandRoot(args);
        if(args.Length==5 && args[4]=="ActualCancel")return ActualCancelAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="ActualForward")return ActualForwardAsync(args).GetAwaiter().GetResult();
        if(args.Length==5 && args[4]=="StartupJoin")return StartupJoin(args);
        return ActualEntryAsync(args).GetAwaiter().GetResult();
    }
    private static async Task<int> ActualEntryAsync(string[] args)
    {
        if (args.Length is not(4 or 5)) return 2;
        bool errorCase=args.Length==5 && args[4]=="ActualError";
        bool legacyCase=args.Length==5 && args[4]=="ActualLegacy";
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
            string launch=errorCase?$"--demo --sql-notifications --log-directory \"{logs}\"":$"--demo --full-page-cache false --demo-display-profile \"{profile}\" --log-directory \"{logs}\"";
            if(legacyCase)launch+=" \"<console/><tray/><test/><console stop='1'/><printdocs ids='1001'/>\"";
            main = Process.Start(new ProcessStartInfo(executable, launch)
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = evidence }) ?? throw new InvalidOperationException("ActualEntryStartFailed");
            if(errorCase)
            {
                var failureWindow=await WaitExactWindow(main,"Startup.Error.Window",deadline.Token);
                await Click(failureWindow,"Startup.Error.Close",deadline.Token);await main.WaitForExitAsync(deadline.Token);
                if(main.ExitCode!=1)throw new InvalidOperationException("ActualFatalStartupExitNotOne");
                checks.Add("ActualFatalWindowClosableAndExitOne");
                File.WriteAllText(Path.Combine(evidence,"actual-entry.json"),JsonSerializer.Serialize(new{Success=true,Checks=checks,AssemblySha256=assemblyHash,ActualFatalStartup=true,DatabaseWrites=false,NewPublication=false}));return 0;
            }
            var root = await WaitWindow(main, "DocView.MainWindow", deadline.Token);
            nint hwnd = (nint)root.Current.NativeWindowHandle; dpi = GetDpiForWindow(hwnd);
            checks.Add("ActualMainOwnedHwnd");
            await Wait(() => Find(root,"Archive.SendMessage") is not null,deadline.Token); checks.Add("ActualMainControls");
            if(legacyCase)
            {
                await Wait(()=>Directory.GetFiles(logs,"*.jsonl",SearchOption.AllDirectories).SelectMany(ReadSharedLines).Any(x=>x.Contains("LaunchOriginalPrintDocsNoOp")),deadline.Token);
                checks.Add("ActualConsoleOnTrayRestoreConsoleOffSourcePrintNoOp");
                ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).Close();await main.WaitForExitAsync(deadline.Token);
                if(main.ExitCode!=0)throw new InvalidOperationException("ActualLegacyExitFailed");
                File.WriteAllText(Path.Combine(evidence,"actual-entry.json"),JsonSerializer.Serialize(new{Success=true,Checks=checks,AssemblySha256=assemblyHash,DatabaseWrites=false,NewPublication=false}));return 0;
            }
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
            foreach(var (caption,expected) in new[]{("English","Settings"),("Eesti","Seaded"),("Русский","Настройки")})
            {
                Expand(root,"Menu.Settings");await Click(root,"Menu.Language",deadline.Token);
                var language=await WaitWindow(main,"Settings.Language.Window",deadline.Token);
                await SelectCaption(language,"Settings.Language.Choice",caption,deadline.Token);
                await Click(language,"Settings.Language.Apply",deadline.Token);
                await Wait(()=>Find(root,"Menu.Settings")?.Current.Name==expected,deadline.Token);checks.Add("ActualLocale."+expected);
            }
            currentStep="Select:WorkDocument.1";
            await Wait(()=>Find(root,"Document.1") is not null,deadline.Token);
            ((SelectionItemPattern)Find(root,"Document.1")!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Click(root,"Preview.Next",deadline.Token);
            var mainPage=Find(root,"Preview.PageNumber")!;
            await Wait(()=>Value(mainPage)=="2",deadline.Token);
            var mainThumb=Find(root,"Preview.ShowThumbnails")!;var mainWeb=Find(root,"Preview.ShowWeb")!;
            await Click(root,"Toolbar.NewWindow",deadline.Token);
            var child=await WaitWindow(main,"Document.Window",deadline.Token);
            await Wait(()=>Value(Find(child,"Preview.PageNumber")!)=="1",deadline.Token);
            if(Value(mainPage)!="2")throw new InvalidOperationException("ChildChangedMainPage");checks.Add("ActualMainPage2ChildPage1DistinctOwnedHwnd");
            await Click(child,"Preview.Next",deadline.Token);await Wait(()=>Value(Find(child,"Preview.PageNumber")!)=="2",deadline.Token);
            await Click(child,"Preview.ShowThumbnails",deadline.Token);
            await SelectCaption(child,"Document.MessagePlacement","Сообщения снизу",deadline.Token);
            await Wait(()=>Find(child,"Document.MessageSplitter") is not null,deadline.Token);
            if(Value(mainPage)!="2"||!mainThumb.Current.IsEnabled||!mainWeb.Current.IsEnabled)throw new InvalidOperationException("ChildVisualChangeAffectedMain");
            checks.Add("ActualChildThumbnailsAndInfoGridIndependent");
            ((WindowPattern)child.GetCurrentPattern(WindowPattern.Pattern)).Close();await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Document.Window"),deadline.Token);
            // Same captured main provider, never a desktop-wide duplicate Preview.PageNumber.
            await Click(root,"Preview.Next",deadline.Token);await Wait(()=>Value(mainPage)=="3",deadline.Token);checks.Add("ActualMainNavigationSurvivesChildDrain");
            for(int iteration=0;iteration<3;iteration++)
            {
                ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Maximized);
                await Wait(()=>((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).Current.WindowVisualState==WindowVisualState.Maximized,deadline.Token);
                ((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Normal);
                await Wait(()=>((WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern)).Current.WindowVisualState==WindowVisualState.Normal,deadline.Token);
                if(Value(mainPage)!="3")throw new InvalidOperationException("MaxRestoreChangedPage");
            }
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
            File.WriteAllText(Path.Combine(evidence,"actual-entry.json"),JsonSerializer.Serialize(new{Success=false,Failure=failure,Step=currentStep,Checks=checks,NativeDpi=dpi,DatabaseWrites=false,NewPublication=false}));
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
                        foreach(var window in OwnWindows(main.Id).OrderBy(x=>Id(x)=="DocView.MainWindow"?1:0))
                        {nint owned=(nint)window.Current.NativeWindowHandle;GetWindowThreadProcessId(owned,out uint pid);if(pid==(uint)main.Id)_=PostMessage(owned,0x10,0,0);}
                        using var drain = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await main.WaitForExitAsync(drain.Token);
                    }
                    catch(Exception error) when(error is ElementNotAvailableException or InvalidOperationException or OperationCanceledException) { }
                }
                main.Dispose();
            }
        }
    }
    private static AutomationElement? Find(AutomationElement root,string id)
    {
        var condition=new PropertyCondition(AutomationElement.AutomationIdProperty,id);
        var direct=root.FindFirst(TreeScope.Descendants,condition);
        // An owned child Window is nested in the main UIA tree and can expose the
        // same Preview.* IDs. PID alone does not distinguish these windows.
        if(direct is not null&&BelongsToWindow(direct,root))return direct;
        if(direct is not null)
            foreach(AutomationElement candidate in root.FindAll(TreeScope.Descendants,condition))
                if(BelongsToWindow(candidate,root))return candidate;
        if(!id.StartsWith("Menu.",StringComparison.Ordinal))return null;
        // WPF menu popups may be separate UIA roots. Search only this actual owner's PID;
        // no foreign window, terminal or sibling process can supply the requested command.
        int pid=root.Current.ProcessId;
        var owned=new PropertyCondition(AutomationElement.ProcessIdProperty,pid);
        foreach(AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children,owned))
            if(window.FindFirst(TreeScope.Subtree,new AndCondition(condition,owned)) is {} popupItem)return popupItem;
        return null;
    }
    private static bool BelongsToWindow(AutomationElement element,AutomationElement root)
    {
        int[] rootId=root.GetRuntimeId();
        AutomationElement? node=element;
        for(int depth=0;depth<128&&node is not null;depth++)
        {
            if(node.GetRuntimeId().SequenceEqual(rootId))return true;
            if(node.Current.ControlType==ControlType.Window)return false;
            node=TreeWalker.RawViewWalker.GetParent(node);
        }
        return false;
    }
    private static string Value(AutomationElement element)=>((ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    private static IReadOnlyList<string> ReadSharedLines(string path)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var reader=new StreamReader(stream);var lines=new List<string>();while(reader.ReadLine() is {} line)lines.Add(line);return lines;
    }
    private static async Task SelectCaption(AutomationElement window,string id,string caption,CancellationToken token)
    {
        currentStep="Select:"+id+":"+caption;
        var combo=Find(window,id)!;var expansion=(ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern);expansion.Expand();
        SelectionItemPattern? Item()
        {
            var item=combo.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.NameProperty,caption));
            for(int depth=0;item is not null && depth<8 && item.Current.ProcessId==window.Current.ProcessId;depth++)
            {if(item.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var pattern))return(SelectionItemPattern)pattern;item=TreeWalker.ControlViewWalker.GetParent(item);}
            return null;
        }
        await Wait(()=>Item() is not null,token);Item()!.Select();expansion.Collapse();
    }
    private static async Task Click(AutomationElement root,string id,CancellationToken token)
    { currentStep="Invoke:"+id;await Wait(()=>Find(root,id)?.Current.IsEnabled==true,token); ((InvokePattern)Find(root,id)!.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); }
    private static void Expand(AutomationElement root,string id){currentStep="Expand:"+id;((ExpandCollapsePattern)(Find(root,id)??throw new InvalidOperationException("MenuMissing:"+id)).GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();}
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
    private static async Task<AutomationElement> WaitExactWindow(Process process,string id,CancellationToken token)
    {while(!process.HasExited){if(OwnWindows(process.Id).FirstOrDefault(x=>Id(x)==id) is {} window)return window;await Task.Delay(20,token);}throw new InvalidOperationException("OwnerExitedBeforeWindow:"+id);}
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
    [DllImport("user32.dll")]private static extern bool PostMessage(nint hwnd,uint message,nint wParam,nint lParam);
}
