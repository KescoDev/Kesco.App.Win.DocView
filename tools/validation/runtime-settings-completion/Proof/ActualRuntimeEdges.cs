using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int StartupJoin(string[] args)
    {
        var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
        var checks=new List<string>();string? failure=null;
        app.Startup+=async(_,_)=>
        {
            try
            {
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while(!File.Exists(args[0]))await Task.Delay(20,deadline.Token);
                var bootstrap=typeof(DocView.Presentation.Wpf.StartupSplashPresenter).Assembly.GetType("DocView.Presentation.Wpf.Program",true)!;
                var join=bootstrap.GetMethod("ShowAndJoinAsync",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!;
                foreach(bool alreadyCancelled in new[]{false,true})
                {
                    using var cancellation=new CancellationTokenSource();int closed=0;
                    var window=new System.Windows.Window{Width=300,Height=150,Content=new System.Windows.Controls.TextBlock{Text="Owned startup cancellation regression"}};
                    window.Closed+=(_,_)=>closed++;
                    if(alreadyCancelled)cancellation.Cancel();else window.ContentRendered+=(_,_)=>cancellation.Cancel();
                    // Invoke the actual compiled bootstrap join, not a test reimplementation.
                    await ((Task)join.Invoke(null,[app,window,null,cancellation.Token])!).WaitAsync(deadline.Token);
                    if(closed!=1||window.IsVisible)throw new InvalidOperationException("StartupJoinAbandonedOwnedWindow");
                    checks.Add(alreadyCancelled?"CancelledBeforeShowDrainsOnce":"CancelDuringActualContentRenderedDrainsOnce");
                }
            }
            catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
            finally{foreach(System.Windows.Window window in app.Windows.Cast<System.Windows.Window>().ToArray())window.Close();app.Shutdown();}
        };
        app.Run();File.WriteAllText(Path.Combine(args[1],"startup-join.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,ActualCompiledBootstrap=true,SyntheticWindowFixture=true,DatabaseWrites=false}));return failure is null?0:1;
    }
    private static async Task<int> ActualReadinessAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(75));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        Process? main=null;var checks=new List<string>();var observations=new List<object>();string? failure=null;uint dpi=0;
        try
        {
            PinEntry(args);var start=new ProcessStartInfo(args[2]){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};
            foreach(string value in new[]{"--demo","--synthetic-invocation",Guid.NewGuid().ToString("N"),"--demo-substitution","--full-page-cache","false","--demo-display-profile",Path.Combine(args[1],"profile.json"),"--log-directory",Path.Combine(args[1],"Logs")})start.ArgumentList.Add(value);
            main=Process.Start(start)!;var root=await WaitWindow(main,"DocView.MainWindow",token);dpi=GetDpiForWindow((nint)root.Current.NativeWindowHandle);
            await Ready();Expand(root,"SharedFolder.Root");await Wait(()=>Find(root,"SharedFolder.3.301") is not null,token);
            await Select("SharedFolder.3.301");Expand(root,"SharedFolder.3.301");await Select("SharedFolder.3.302");await Select("Folder.1.11");
            nint ownedHwnd=(nint)root.Current.NativeWindowHandle;
            GetWindowThreadProcessId(ownedHwnd,out uint ownerPid);
            if(ownerPid!=(uint)main.Id)throw new InvalidOperationException("ForegroundOwnerIdentityMismatch");
            currentStep="Activate:OwnedMain";
            // UIA asks the actual provider to focus its own window before the external
            // caller requests foreground. A failed native call alone is not proof
            // that the window is inactive: verify the actual foreground HWND.
            bool focusRequested=false;string? focusFailure=null;
            try{root.SetFocus();focusRequested=true;}
            catch(Exception error) when(error is InvalidOperationException or ElementNotAvailableException){focusFailure=error.GetType().Name;}
            bool nativeActivation=GetForegroundWindow()==ownedHwnd||SetForegroundWindow(ownedHwnd);
            observations.Add(new{Step=currentStep,FocusRequested=focusRequested,FocusFailure=focusFailure,NativeActivation=nativeActivation,ForegroundMatchesOwner=GetForegroundWindow()==ownedHwnd});
            if(!nativeActivation&&GetForegroundWindow()!=ownedHwnd)throw new InvalidOperationException("OwnedForegroundUnavailable");
            await Wait(()=>GetForegroundWindow()==ownedHwnd,token);
            Expand(root,"Menu.Settings");
            Observe("BeforeSharedAccess");await Click(root,"Menu.SharedAccess",token);
            var access=await WaitWindow(main,"SharedAccess.Window",token);await Wait(()=>Find(access,"SharedAccess.Add")?.Current.IsEnabled==true,token);
            await Click(access,"SharedAccess.Close",token);await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="SharedAccess.Window"),token);
            checks.Add("ReadOnlyFullAccessOwnerTransitionThenActualGrantDialogReadClose");
            await Select("Folder.1.0");await Wait(()=>Find(root,"Document.1") is not null,token);
            ((SelectionItemPattern)Find(root,"Document.1")!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Wait(()=>Find(root,"Preview.Next")?.Current.IsEnabled==true,token);
            await Click(root,"Catalog.Goto",token);await Ready();
            await Wait(()=>Find(root,"Catalog.Document.1001") is not null,token);
            ((SelectionItemPattern)Find(root,"Catalog.Document.1001")!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Wait(()=>Find(root,"Preview.Next")?.Current.IsEnabled==true,token);checks.Add("ActualCatalogReadinessAfterSharedOwnerTransitions");
            var bounds=Find(root,"Archive.Documents")!.Current.BoundingRectangle;
            if(bounds.Width<=0||bounds.Height<=0||bounds.Bottom>root.Current.BoundingRectangle.Bottom)throw new InvalidOperationException("CatalogGridOutsideOwnedMain");
            checks.Add("AvailableNativeDpiCatalogGridContained");await CloseOwnedAppAsync(main,token);
            if(main.ExitCode!=0)throw new InvalidOperationException("ReadinessMainExitFailed");checks.Add("OwnedMainNormalDrain");
            async Task Ready()=>await Wait(()=>Find(root,"Archive.Refresh")?.Current.IsEnabled==true,token);
            async Task Select(string id){currentStep="Select:"+id;await Wait(()=>Find(root,id) is not null,token);((SelectionItemPattern)Find(root,id)!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();await Ready();Observe(id);}
            void Observe(string step)
            {
                // Safe fixture IDs and UI state only; no document captions, paths or live native values.
                observations.Add(new{Step=step,ForegroundMatchesOwner=GetForegroundWindow()==(nint)root.Current.NativeWindowHandle,SettingsExpanded=Find(root,"Menu.Settings") is {} settings&&settings.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expand)?((ExpandCollapsePattern)expand).Current.ExpandCollapseState.ToString():null,Elements=new[]{"Folder.1.11","SharedFolder.3.301","SharedFolder.3.302","Archive.Refresh","Folder.Share","Menu.SharedAccess"}.Select(id=>
                {
                    var item=Find(root,id);bool? selected=null;
                    if(item is not null&&item.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var pattern))selected=((SelectionItemPattern)pattern).Current.IsSelected;
                    return new{Id=id,Found=item is not null,Enabled=item?.Current.IsEnabled,Offscreen=item?.Current.IsOffscreen,Selected=selected};
                }).ToArray()});
            }
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally{await DrainActual(main);}
        File.WriteAllText(Path.Combine(args[1],"actual-readiness.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Step=currentStep,Checks=checks,Observations=observations,NativeDpi=dpi,ExplicitDemo=true,DatabaseWrites=false,OriginalNativeFailureReproduced=false}));return failure is null?0:1;
    }
    private static async Task<int> ActualCancelAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        Process? main=null;string? failure=null;bool cancelled=false;
        try
        {
            PinEntry(args);var start=new ProcessStartInfo(args[2]){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};
            foreach(string value in new[]{"--demo","--synthetic-invocation",Guid.NewGuid().ToString("N"),"--log-directory",Path.Combine(args[1],"Logs")})start.ArgumentList.Add(value);
            main=Process.Start(start)!;
            while(!main.HasExited)
            {
                // UIA construction can consume the entire fast splash lifetime.
                // Capture only this child's visible titleless cabinet HWND through native metadata.
                nint splash=0;
                EnumWindows((hwnd,_)=>
                {
                    GetWindowThreadProcessId(hwnd,out uint pid);
                    if(pid==(uint)main.Id&&IsWindowVisible(hwnd)&&(GetWindowLongPtr(hwnd,-16).ToInt64()&0x00C00000)==0)
                    {var title=new StringBuilder(256);GetWindowText(hwnd,title,title.Capacity);if(title.ToString()=="Архив документов")splash=hwnd;}
                    return true;
                },0);
                if(splash!=0){cancelled=PostMessage(splash,0x10,0,0);break;}
                await Task.Delay(1,token); // Observe actual HWND readiness; no artificial startup delay.
            }
            if(!cancelled)throw new InvalidOperationException("ActualStartupCancelWindowNotObserved");
            await main.WaitForExitAsync(token);if(main.ExitCode!=0)throw new InvalidOperationException("ActualStartupCancelExitFailed");
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally{await DrainActual(main);}
        File.WriteAllText(Path.Combine(args[1],"actual-cancel.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,ActualSplashCloseRequested=cancelled,DatabaseWrites=false,ArtificialStartupDelay=false}));return failure is null?0:1;
    }
    private static async Task<int> ActualForwardAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(45));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);var checks=new List<string>();string? failure=null;Process? main=null;
        try
        {
            PinEntry(args);string deployment=Path.Combine(args[1],"owned-forward-deployment");Directory.CreateDirectory(deployment);
            // This is an invocation-owned byte copy for entry admission, never a package publication.
            // No helper/browser assets are needed: forwarding returns before configuration or WPF.
            foreach(string file in Directory.GetFiles(Path.GetDirectoryName(args[2])!))File.Copy(file,Path.Combine(deployment,Path.GetFileName(file)));
            string exe=Path.Combine(deployment,"DocView.exe");if(Hash(exe)!=args[3])throw new InvalidOperationException("ForwardCopyPinMismatch");
            OpenDocumentLaunch? received=null;int executions=0;
            await using var dispatcher=new LegacyLaunchDispatcher((command,ct)=>{ct.ThrowIfCancellationRequested();received=command as OpenDocumentLaunch;Interlocked.Increment(ref executions);return Task.FromResult(new LegacyLaunchReceipt(Guid.Empty,LegacyLaunchOutcome.Completed,"OwnedForwardConsumer"));},NullLogger<LegacyLaunchDispatcher>.Instance);
            var invocation=Guid.NewGuid();
            await using var owner=WindowsLaunchIpc.TryStart(deployment,dispatcher.Submit,NullLogger.Instance,invocation)??throw new InvalidOperationException("OwnPrivateForwardRouteUnavailable");
            var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};start.ArgumentList.Add("<opendoc imageid='121' page='3'/>");
            start.ArgumentList.Add("--demo");start.ArgumentList.Add("--synthetic-invocation");start.ArgumentList.Add(invocation.ToString("N"));
            main=Process.Start(start)!;bool visible=false;
            while(!main.HasExited){visible|=OwnWindows(main.Id).Count!=0;await Task.Delay(5,token);}
            if(main.ExitCode!=0||visible||executions!=0)throw new InvalidOperationException("ForwardEntryStartedUiOrBypassedReadiness");checks.Add("ActualDocViewForwardBeforeConfigSplashSqlAndReady");
            dispatcher.MarkReady();await Wait(()=>Volatile.Read(ref executions)==1,token);
            if(received!=new OpenDocumentLaunch(null,121,3))throw new InvalidOperationException("ForwardRequestFieldsLost");checks.Add("AuthenticatedOwnWindowsPeerRequestedImagePagePreserved");
            dispatcher.BeginShutdown();await owner.DisposeAsync();await dispatcher.DisposeAsync();checks.Add("OwnListenerQueueAndForwardProcessDrained");
            string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally{await DrainActual(main);}
        File.WriteAllText(Path.Combine(args[1],"actual-forward.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,ActualDocViewEntry=true,ResidentConsumer="Controlled owned queue",DatabaseWrites=false,NewPublication=false}));return failure is null?0:1;
    }
    private static void PinEntry(string[] args)
    {if(Path.GetFileName(args[2])!="DocView.exe"||Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))!=args[3])throw new InvalidOperationException("AppHostPinMismatch");}
    private static async Task DrainActual(Process? process)
    {
        if(process is null)return;
        try{if(!process.HasExited){using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(5));try{await CloseOwnedAppAsync(process,drain.Token);}catch(OperationCanceledException){}}}
        finally{process.Dispose();}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowText(nint hwnd,StringBuilder text,int count);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]private static extern nint GetWindowLongPtr(nint hwnd,int index);
    [DllImport("user32.dll")]private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]private static extern nint GetForegroundWindow();
}
