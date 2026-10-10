using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static async Task<int> ActualNonFaxWindowsAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(75));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        Process? main=null;var checks=new List<string>();var observations=new List<object>();string? failure=null;uint dpi=0;
        try
        {
            PinEntry(args);var start=new ProcessStartInfo(args[2]){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};
            foreach(string value in new[]{"--demo","--synthetic-invocation",Guid.NewGuid().ToString("N"),"--full-page-cache","false","--demo-display-profile",Path.Combine(args[1],"profile.json"),"--log-directory",Path.Combine(args[1],"Logs")})start.ArgumentList.Add(value);
            main=Process.Start(start)!;var root=await WaitWindow(main,"DocView.MainWindow",token);
            GetWindowThreadProcessId((nint)root.Current.NativeWindowHandle,out uint pid);
            if(pid!=(uint)main.Id)throw new InvalidOperationException("ForegroundOwnerIdentityMismatch");
            dpi=GetDpiForWindow((nint)root.Current.NativeWindowHandle);root.SetFocus();
            await Wait(()=>GetForegroundWindow()==(nint)root.Current.NativeWindowHandle,token);checks.Add("ActualOwnedMainFocusedThroughUIA");
            await Wait(()=>Find(root,"Archive.Refresh")?.Current.IsEnabled==true,token);
            Expand(root,"Menu.Settings");await Click(root,"Menu.WorkflowSettings",token);
            var workflow=await WaitWindow(main,"Settings.Workflow.Window",token);
            await Click(workflow,"Settings.Workflow.Defaults",token);await Click(workflow,"Settings.Workflow.Cancel",token);
            await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Settings.Workflow.Window"),token);checks.Add("ActualWorkflowDefaultsCancelOwnedWindowDrained");
            await Wait(()=>Find(root,"Document.1") is not null,token);
            ((SelectionItemPattern)Find(root,"Document.1")!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Wait(()=>Find(root,"Preview.Next")?.Current.IsEnabled==true,token);
            var mainPage=Find(root,"Preview.PageNumber")!;
            var mainThumbnails=Find(root,"Preview.Thumbnails");
            bool Visible(AutomationElement? lane)=>lane is not null&&!lane.Current.IsOffscreen&&lane.Current.BoundingRectangle.Width>0&&lane.Current.BoundingRectangle.Height>0;
            await Click(root,"Preview.Next",token);await Wait(()=>Value(mainPage)=="2",token);
            await Click(root,"Toolbar.NewWindow",token);var child=await WaitWindow(main,"Document.Window",token);
            await Wait(()=>Value(Find(child,"Preview.PageNumber")!)=="1",token);
            observations.Add(new{Step="ChildOpened",CapturedMainPage=Value(mainPage),DescendantSearchPage=Value(Find(root,"Preview.PageNumber")!),ChildPage=Value(Find(child,"Preview.PageNumber")!)});
            if(Value(mainPage)!="2")throw new InvalidOperationException("ChildChangedMainPage");
            checks.Add("ActualMainPage2ChildPage1Independent");
            if(Value(Find(root,"Preview.PageNumber")!)!=Value(mainPage))throw new InvalidOperationException("OwnedWindowLookupCrossedIntoChild");
            checks.Add("OwnedWindowLookupExcludesNestedOwnedChildControls");
            await Click(child,"Preview.Next",token);await Wait(()=>Value(Find(child,"Preview.PageNumber")!)=="2",token);
            bool mainState=Visible(mainThumbnails),childState=Visible(Find(child,"Preview.Thumbnails"));
            await Click(child,"Preview.ShowThumbnails",token);await Wait(()=>Visible(Find(child,"Preview.Thumbnails"))!=childState,token);
            if(Visible(mainThumbnails)!=mainState||Value(mainPage)!="2")throw new InvalidOperationException("ChildDisplayChangeAffectedMain");
            checks.Add("ActualChildThumbnailsAndNavigationIndependent");
            ((WindowPattern)child.GetCurrentPattern(WindowPattern.Pattern)).Close();
            await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Document.Window"),token);
            await Click(root,"Preview.Next",token);await Wait(()=>Value(mainPage)=="3",token);checks.Add("MainNavigationSurvivesChildClose");
            var window=(WindowPattern)root.GetCurrentPattern(WindowPattern.Pattern);
            window.SetWindowVisualState(WindowVisualState.Maximized);await Wait(()=>window.Current.WindowVisualState==WindowVisualState.Maximized,token);
            window.SetWindowVisualState(WindowVisualState.Normal);await Wait(()=>window.Current.WindowVisualState==WindowVisualState.Normal,token);
            if(Value(mainPage)!="3")throw new InvalidOperationException("WindowRestoreChangedPage");
            checks.Add("ActualMaximizeRestorePreservesPage");
            await CloseOwnedAppAsync(main,token);if(main.ExitCode!=0)throw new InvalidOperationException("NonFaxWindowsMainExitFailed");checks.Add("OwnedMainAndChildNormalDrain");
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally{await DrainActual(main);}
        File.WriteAllText(Path.Combine(args[1],"actual-non-fax-windows.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Step=currentStep,Checks=checks,Observations=observations,NativeDpi=dpi,ActualDocViewEntry=true,ExplicitDemo=true,LiveDatabaseWrites=false,FaxChecks=false}));return failure is null?0:1;
    }
}
