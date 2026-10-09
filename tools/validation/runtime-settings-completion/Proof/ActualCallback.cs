using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static async Task<int> ActualCallbackAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(80));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        string? failure=null;var checks=new List<string>();Process? main=null;
        using var receiver=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"CallbackReceiverSearch \""+args[1]+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]})!;
        string assembly=Path.Combine(Path.GetDirectoryName(args[2])!,"DocView.Presentation.Wpf.dll");string binary=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly)));
        try
        {
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))!=args[3])throw new InvalidOperationException("AppHostPinMismatch");
            await Wait(()=>File.Exists(Path.Combine(args[1],"callback-hwnd.txt")),token);
            string handle=File.ReadAllText(Path.Combine(args[1],"callback-hwnd.txt"));
            string command=$"<search options='&lt;Options&gt;&lt;Option name=&quot;КодДокумента&quot; value=&quot;1001&quot;/&gt;&lt;/Options&gt;' wndHandle='{handle}'/>";
            var start=new ProcessStartInfo(args[2]){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};
            foreach(string arg in new[]{"--demo","--full-page-cache","false","--log-directory",Path.Combine(args[1],"Logs"),command})start.ArgumentList.Add(arg);
            main=Process.Start(start)!;
            var editor=await WaitWindow(main,"Found.Window",token);await Click(editor,"Found.Search",token);
            var choice=await WaitWindow(main,"Launch.Choice.Window",token);var grid=Find(choice,"Launch.Choice.Documents")!;
            AutomationElement? Row()=>grid.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.DataItem));
            await Wait(()=>Row() is not null,token);((SelectionItemPattern)Row()!.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Click(choice,"Launch.Choice.Accept",token);await receiver.WaitForExitAsync(token);
            if(receiver.ExitCode!=0)throw new InvalidOperationException("ActualSearchCallbackWrongResult");checks.Add("ActualEntrySourceFoundSearchChoiceAndNumericReply1001");
            var root=await WaitWindow(main,"DocView.MainWindow",token);await Click(root,"Archive.Refresh",token);checks.Add("CallbackWindowDrainLeavesMainResponsive");
            await CloseOwnedAppAsync(main,token);if(main.ExitCode!=0)throw new InvalidOperationException("ActualCallbackMainNonzeroExit");checks.Add("ActualCallbackOwnerNormalExit");
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly)))!=binary)throw new InvalidOperationException("ManagedBinaryChanged");
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally
        {
            if(main is not null){if(!main.HasExited){using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(5));try{await CloseOwnedAppAsync(main,drain.Token);}catch(OperationCanceledException){}}main.Dispose();}
            if(!receiver.HasExited){receiver.CloseMainWindow();using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(3));try{await receiver.WaitForExitAsync(drain.Token);}catch(OperationCanceledException){}}
        }
        File.WriteAllText(Path.Combine(args[1],"actual-callback.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,AssemblySha256=binary,ActualDocViewEntry=true,ExplicitDemo=true,LiveDatabaseWrites=false,NetworkRequests=false}));return failure is null?0:1;
    }
    private static async Task CloseOwnedAppAsync(Process process,CancellationToken token)
    {
        foreach(var window in OwnWindows(process.Id).OrderBy(x=>Id(x)=="DocView.MainWindow"?1:0))
        {nint hwnd=(nint)window.Current.NativeWindowHandle;GetWindowThreadProcessId(hwnd,out uint pid);if(pid==(uint)process.Id)_=PostMessage(hwnd,0x10,0,0);}
        await process.WaitForExitAsync(token);
    }
}
