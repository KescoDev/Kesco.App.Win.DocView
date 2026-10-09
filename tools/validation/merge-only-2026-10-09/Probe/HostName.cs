using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static async Task<int> CheckAppHostAsync(string evidence,string executable,string expectedHash)
    {
        var checks=new List<string>();string? failure=null;Process? main=null;bool normal=false;uint dpi=0;
        try
        {
            if(!Path.IsPathFullyQualified(executable) || Path.GetFileName(executable)!="DocView.exe" ||
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable)))!=expectedHash)
                throw new InvalidOperationException("PinnedDocViewAppHostRequired");
            checks.Add("PinnedDocViewExe");
            var assembly=Path.Combine(Path.GetDirectoryName(executable)!,"DocView.Presentation.Wpf.dll");
            string assemblyHash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly)));
            string profile=Path.Combine(evidence,"profile.json"),logs=Path.Combine(evidence,"Logs");
            foreach(string path in new[]{profile,logs})if(path.Contains('"'))throw new InvalidOperationException("LiteralPathRequired");
            main=Process.Start(new ProcessStartInfo(executable,$"--demo --full-page-cache false --demo-display-profile \"{profile}\" --log-directory \"{logs}\"")
                {WorkingDirectory=evidence,UseShellExecute=false}) ?? throw new InvalidOperationException("MainStartFailed");
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(40));
            while(!main.HasExited && main.MainWindowHandle==0){await Task.Delay(20,deadline.Token);main.Refresh();}
            nint handle=main.MainWindowHandle;
            if(handle==0 || main.HasExited || GetWindowThreadProcessId(handle,out uint owner)==0 || owner!=main.Id)
                throw new InvalidOperationException("OwnMainHwndMissing");
            checks.Add("ActualRenamedMainProcessAndHwnd");
            dpi=GetDpiForWindow(handle);
            var root=AutomationElement.FromHandle(handle);
            if(root.Current.AutomationId!="DocView.MainWindow")throw new InvalidOperationException("WrongMainWindow");
            checks.Add("ActualWpfMainAutomationId");
            while(root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Archive.SendMessage")) is null)
                await Task.Delay(20,deadline.Token);
            checks.Add("ActualMainControlsAvailable");
            if(!main.CloseMainWindow())throw new InvalidOperationException("OwnMainCloseRejected");
            await main.WaitForExitAsync(deadline.Token);normal=main.ExitCode==0;
            if(!normal)throw new InvalidOperationException("MainNonzeroExit");
            checks.Add("NormalMainOwnedClose");
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly)))!=assemblyHash)
                throw new InvalidOperationException("ManagedAssemblyChanged");
            checks.Add("ManagedAssemblyIdentityPreserved");
        }
        catch(Exception error){failure=error is InvalidOperationException ? error.Message : error.GetType().Name;}
        finally{main?.Dispose();}
        File.WriteAllText(Path.Combine(evidence,"renamed-main.json"),JsonSerializer.Serialize(new {Success=failure is null,Failure=failure,Checks=checks,NativeDpi=dpi,
            NormalExit=normal,ExplicitDemo=true,DatabaseWrites=false,NewPublication=false,ForeignInput=false}));
        return failure is null?0:1;
    }
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(nint hwnd,out uint processId);
    [DllImport("user32.dll")]private static extern uint GetDpiForWindow(nint hwnd);
}
