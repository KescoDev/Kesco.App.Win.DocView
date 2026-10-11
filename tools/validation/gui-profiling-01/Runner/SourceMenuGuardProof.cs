using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static class SourceMenuGuardProof
{
    internal static async Task<int> Run(string executable,string directory)
    {
        using var contract=JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(executable)!,"source-contract.json")));
        string productSource=contract.RootElement.GetProperty("SourceCommit").GetString()!;
        string productTree=contract.RootElement.GetProperty("SourceTree").GetString()!;
        foreach(var file in contract.RootElement.GetProperty("Files").EnumerateArray()){
            string path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(executable)!,file.GetProperty("Path").GetString()!));
            if(!path.StartsWith(Path.GetDirectoryName(executable)!+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))!=file.GetProperty("Sha256").GetString())throw new InvalidOperationException("NativeMenuHostInventoryMismatch");
        }
        Directory.CreateDirectory(directory);var receipts=new List<object>();string? primary=null,cleanup=null;
        using var owner=Process.Start(new ProcessStartInfo(executable){UseShellExecute=false,ArgumentList={directory}})??throw new InvalidOperationException("SourceHostNotStarted");
        long start=owner.StartTime.ToUniversalTime().Ticks;using var job=new OwnedJob(owner);
        AutomationElement? subject=null,peer=null;OwnedEditorMenu? menus=null;
        try{
            await Wait(()=>{subject=Window("Guard.Subject");peer=Window("Guard.Peer");return subject is not null&&peer is not null&&State(subject).Contains("|True|")&&State(peer).Contains("|True|");},30000);
            using var elevation=new OwnedWindowElevation(owner,start,new IntPtr(subject!.Current.NativeWindowHandle));
            ((WindowPattern)subject.GetCurrentPattern(WindowPattern.Pattern)).SetWindowVisualState(WindowVisualState.Normal);
            subject.SetFocus();
            menus=new OwnedEditorMenu(owner,start,subject,receipts.Add);
            foreach(string surface in new[]{"Page","Thumbnail"}){
                long before=Revision(subject);string[] selected=menus.SelectedIds();
                Invoke(subject,"Guard.ArmPeerMutation");
                await menus.Open(surface);await menus.Leaf("Download","Selected");
                await Wait(()=>Revision(subject)>before&&Revision(peer!)==Revision(subject)&&State(subject).Contains("|True|")&&State(peer!).Contains("|True|"),15000);
                if(!selected.SequenceEqual(menus.SelectedIds()))throw new InvalidOperationException("PeerMutationChangedSubjectSelection");
                foreach(string group in new[]{"Download","Print"})foreach(string scope in new[]{"Selected","All"})await menus.AssertDisabled(group,scope);
                if(!State(subject).EndsWith("|0",StringComparison.Ordinal))throw new InvalidOperationException("DisabledScopeExecutedOutput");
                receipts.Add(new{Phase="ActualSharedOwnerStaleRevision",Surface=surface,Before=before,After=Revision(subject),OutputCalls=0});
                await menus.Close();await menus.Open(surface);
                foreach(string group in new[]{"Download","Print"})foreach(string scope in new[]{"Selected","All"})if(!(await menus.Leaf(group,scope)).Current.IsEnabled)throw new InvalidOperationException("FreshScopeNotEnabled");
                await menus.Close();Invoke(peer!,"Editor.Undo");
                await Wait(()=>Revision(subject)>before+1&&State(subject).Contains("|True|")&&State(peer!).Contains("|True|"),15000);
            }
        }catch(Exception error){primary=error.ToString();}
        finally{
            try{
                if(menus is not null&&!owner.HasExited)await menus.Close();
                if(!owner.HasExited&&subject is not null){NativeWindows.CheckOwned(owner,start,new IntPtr(subject.Current.NativeWindowHandle),false);((WindowPattern)subject.GetCurrentPattern(WindowPattern.Pattern)).Close();}
                await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));if(owner.ExitCode!=0)throw new InvalidOperationException("SourceHostCleanupFailed:"+owner.ExitCode);
            }catch(Exception error){cleanup=error.ToString();if(!owner.HasExited&&owner.StartTime.ToUniversalTime().Ticks==start&&owner.SessionId==Process.GetCurrentProcess().SessionId){owner.Kill(entireProcessTree:true);await owner.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));}}
            File.WriteAllText(Path.Combine(directory,"source-menu-guard.json"),JsonSerializer.Serialize(new{Passed=primary is null&&cleanup is null,Primary=primary,Cleanup=cleanup,OwnedPrimaryExited=owner.HasExited,OwnerPid=owner.Id,OwnerStart=start,ProductSource=productSource,ProductTree=productTree,HostContractSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(executable)!,"source-contract.json")))),ActualProductMenus=true,DirectViewModelCommands=false,SimulatedMetadataAuthorizationAndPixels=true,Receipts=receipts},new JsonSerializerOptions{WriteIndented=true}));
        }
        Console.WriteLine(primary??"PASS exact-source WPF stale revision and fresh scope");if(cleanup is not null)Console.WriteLine(cleanup);return primary is null&&cleanup is null?0:1;
        AutomationElement? Window(string id)=>AutomationElement.RootElement.FindFirst(TreeScope.Children,new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty,owner.Id),new PropertyCondition(AutomationElement.AutomationIdProperty,id)));
        AutomationElement Find(AutomationElement root,string id)=>root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id))??throw new InvalidOperationException("SourceHostControlMissing:"+id);
        string State(AutomationElement root)=>Find(root,"Guard.State").Current.Name;
        long Revision(AutomationElement root)=>long.Parse(State(root).Split('|')[0]);
        void Invoke(AutomationElement root,string id){NativeWindows.CheckOwned(owner,start,new IntPtr(root.Current.NativeWindowHandle),false);var button=Find(root,id);if(button.Current.ProcessId!=owner.Id||!button.Current.IsEnabled)throw new InvalidOperationException("SourceHostInvokeNotAdmitted");((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();}
        async Task Wait(Func<bool> ready,int milliseconds){var timer=Stopwatch.StartNew();while(timer.ElapsedMilliseconds<milliseconds){if(owner.HasExited)throw new InvalidOperationException("SourceHostExited");try{if(ready())return;}catch(InvalidOperationException error)when(error.Message.StartsWith("SourceHostControlMissing")){}await Task.Delay(50);}throw new TimeoutException("SourceHostStateDeadline");}
    }
    internal static object Admit(string? receiptPath,string package)
    {
        if(string.IsNullOrWhiteSpace(receiptPath))throw new InvalidDataException("ExactSourceDisabledMenuProofRequired");
        using var proof=JsonDocument.Parse(File.ReadAllText(receiptPath));using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(package,"package-manifest.json")));
        var root=proof.RootElement;
        if(!root.GetProperty("Passed").GetBoolean()||!root.GetProperty("OwnedPrimaryExited").GetBoolean()||!root.GetProperty("ActualProductMenus").GetBoolean()||root.GetProperty("DirectViewModelCommands").GetBoolean()||root.GetProperty("ProductSource").GetString()!=manifest.RootElement.GetProperty("SourceCommit").GetString()||root.GetProperty("ProductTree").GetString()!=manifest.RootElement.GetProperty("SourceTree").GetString())throw new InvalidDataException("ExactSourceDisabledMenuProofMismatch");
        if(root.GetProperty("Receipts").EnumerateArray().Count(x=>x.GetProperty("Phase").GetString()=="GuardDisabled")!=8||root.GetProperty("Receipts").EnumerateArray().Count(x=>x.GetProperty("Phase").GetString()=="ActualSharedOwnerStaleRevision")!=2)throw new InvalidDataException("IncompleteNativeDisabledMenuProof");
        return new{Path=receiptPath,Sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(receiptPath))),ProductSource=root.GetProperty("ProductSource").GetString(),ProductTree=root.GetProperty("ProductTree").GetString(),ActualSourceDisabledChecks=8,PublishedMainClosureIsNotDisabledPropertyEvidence=true};
    }
}
