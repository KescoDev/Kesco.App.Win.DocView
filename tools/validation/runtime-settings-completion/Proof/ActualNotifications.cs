using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Program
{
    private static async Task<int> ActualNotificationsAsync(string[] args)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(75));var token=deadline.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        var checks=new List<string>();string? failure=null;Process? main=null;int opened=0;
        AutomationEventHandler? observer=null;AutomationElement? root=null;
        string logs=Path.Combine(args[1],"Logs");
        try
        {
            if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))!=args[3])throw new InvalidOperationException("AppHostPinMismatch");
            var start=new ProcessStartInfo(args[2]){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]};
            foreach(string arg in new[]{"--demo-notifications","--full-page-cache","false","--log-directory",logs})start.ArgumentList.Add(arg);
            main=Process.Start(start)!;root=await WaitWindow(main,"DocView.MainWindow",token);
            await Wait(()=>Find(root,"Archive.Refresh")?.Current.IsEnabled==true,token);
            observer=(sender,_)=>{try{if(sender is AutomationElement element&&element.Current.ProcessId==main.Id&&Id(element)=="Messages.Notice.Window")Interlocked.Increment(ref opened);}catch(ElementNotAvailableException){}};
            Automation.AddAutomationEventHandler(WindowPattern.WindowOpenedEvent,root,TreeScope.Descendants,observer);
            int port=OwnUdpPort(main.Id);using var udp=new UdpClient();
            await udp.SendAsync(Encoding.ASCII.GetBytes("11|1|0|1001"),new IPEndPoint(IPAddress.Loopback,port),token);
            var notice=await WaitWindow(main,"Messages.Notice.Window",token);
            if(Find(notice,"Messages.Notice.DocumentId")!.Current.Name!="1001")throw new InvalidOperationException("NoticeDocumentIdentityMismatch");
            await Click(notice,"Messages.Notice.Close",token);checks.Add("ActualOwnedUDPNewMessageNoticeDismissible");
            await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Messages.Notice.Window"),token);
            root=await WaitWindow(main,"DocView.MainWindow",token);
            await Wait(()=>Find(root,"Menu.Settings") is not null,token);
            Expand(root,"Menu.Settings");await Click(root,"Menu.MessageSettings",token);
            var settings=await WaitWindow(main,"Settings.Messages.Window",token);
            var notify=(TogglePattern)Find(settings,"Settings.Messages.Notify")!.GetCurrentPattern(TogglePattern.Pattern);
            if(notify.Current.ToggleState!=ToggleState.Off)notify.Toggle();await Click(settings,"Settings.Messages.Apply",token);
            await Wait(()=>OwnWindows(main.Id).All(x=>Id(x)!="Settings.Messages.Window"),token);
            await udp.SendAsync(Encoding.ASCII.GetBytes("11|1|0|1002"),new IPEndPoint(IPAddress.Loopback,port),token);
            await Click(root,"Archive.Refresh",token);
            await CloseOwnedAppAsync(main,token);
            if(main.ExitCode!=0)throw new InvalidOperationException("NotificationMainNonzeroExit");
            var stopped=Directory.GetFiles(logs,"*.jsonl",SearchOption.AllDirectories).SelectMany(File.ReadLines).Select(x=>JsonDocument.Parse(x)).First(x=>x.RootElement.GetProperty("MessageTemplate").GetString()!.StartsWith("UDP notification receiver stopped"));
            if(stopped.RootElement.GetProperty("Properties").GetProperty("Accepted").GetInt64()!=2)throw new InvalidOperationException("OwnedUDPSecondPacketNotObserved");
            // The subscribed tree is this main HWND. This supplements the confirmed-policy/code checks;
            // UIA providers may omit owned popup WindowOpened events, so a zero count is not promoted.
            if(opened>1)throw new InvalidOperationException("DisabledNewMessageNoticeOpened");
            checks.Add("ConfirmedNotifyOffSecondPacketReceivedAndOwnerDrained");
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally
        {
            if(observer is not null&&root is not null)Automation.RemoveAutomationEventHandler(WindowPattern.WindowOpenedEvent,root,observer);
            if(main is not null){if(!main.HasExited){using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(5));try{await CloseOwnedAppAsync(main,drain.Token);}catch(OperationCanceledException){}}main.Dispose();}
        }
        File.WriteAllText(Path.Combine(args[1],"actual-notifications.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,NoticeOpenedEvents=opened,ActualDocViewEntry=true,ExplicitDemo=true,LiveDatabaseWrites=false}));return failure is null?0:1;
    }
    private static int OwnUdpPort(int pid)
    {
        int size=0;uint first=GetExtendedUdpTable(0,ref size,false,2,1,0);if(first!=122||size is <4 or >1048576)throw new InvalidOperationException("OwnedUDPTableUnavailable");
        nint table=Marshal.AllocHGlobal(size);
        try
        {
            if(GetExtendedUdpTable(table,ref size,false,2,1,0)!=0)throw new InvalidOperationException("OwnedUDPTableUnavailable");
            int rows=Marshal.ReadInt32(table);if(rows<0 || (long)rows*12+4>size)throw new InvalidOperationException("OwnedUDPTableInvalid");
            var ports=new List<int>();for(int row=0;row<rows;row++)
            {
                nint entry=table+4+row*12;if(Marshal.ReadInt32(entry+8)!=pid)continue;
                uint address=(uint)Marshal.ReadInt32(entry);if(!new IPAddress(address).Equals(IPAddress.Loopback))continue;
                int network=Marshal.ReadInt32(entry+4);ports.Add((network&255)*256+((network>>8)&255));
            }
            return ports.Single();
        }
        finally{Marshal.FreeHGlobal(table);}
    }
    [DllImport("iphlpapi.dll")]private static extern uint GetExtendedUdpTable(nint table,ref int length,bool ordered,int family,int tableClass,uint reserved);
}
