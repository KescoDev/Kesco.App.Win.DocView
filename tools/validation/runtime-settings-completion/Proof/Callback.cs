using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Diagnostics;
using DocView.Application;
using DocView.Infrastructure;

internal static partial class Program
{
    private static int CallbackReceiver(string artifact,int expected=42)
    {
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var window=new Window{Width=300,Height=100,Title="Owned numeric callback receiver",ShowInTaskbar=false};
        int? received=null;bool kind=false;int bytes=0;
        window.SourceInitialized+=(_,_)=>
        {
            nint handle=new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(handle).AddHook((nint hwnd,int message,nint sender,nint packet,ref bool handled)=>
            {
                if(message!=0x4A)return 0;
                var data=Marshal.PtrToStructure<ProofCopyData>(packet);kind=data.Kind==1024;bytes=data.Bytes;
                if(!kind||bytes is <1 or >12)return 0;
                byte[] text=new byte[bytes];Marshal.Copy(data.Data,text,0,bytes);received=int.Parse(Encoding.UTF8.GetString(text),System.Globalization.CultureInfo.InvariantCulture);
                handled=true;window.Dispatcher.BeginInvoke(new Action(()=>{window.Close();app.Shutdown();}));return 1;
            });
            File.WriteAllText(Path.Combine(artifact,"callback-hwnd.txt"),handle.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
        };
        window.Show();app.Run();File.WriteAllText(Path.Combine(artifact,"callback-receiver.json"),JsonSerializer.Serialize(new{Received=received,Kind1024=kind,Bytes=bytes}));return received==expected&&kind?0:1;
    }
    private static async Task<int> CallbackRunAsync(string[] args)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));var token=timeout.Token;
        while(!File.Exists(args[0]))await Task.Delay(20,token);
        var checks=new List<string>();string? failure=null;
        using var receiver=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"CallbackReceiver \""+args[1]+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=args[1]})!;
        try
        {
            await Wait(()=>File.Exists(Path.Combine(args[1],"callback-hwnd.txt")),token);
            long hwnd=long.Parse(File.ReadAllText(Path.Combine(args[1],"callback-hwnd.txt")),System.Globalization.CultureInfo.InvariantCulture);
            var reply=LegacyCallbackReply.Capture(new(hwnd,"","",""),LegacyCallbackReply.ParseOrigins(""));checks.Add("CapturedOwnedPeerSameSidSessionAndBirth");
            if(await reply.SendAsync(42,"checksimilar",0,token)!=LegacyLaunchOutcome.Completed)throw new InvalidOperationException("OwnedNumericCallbackNotAcknowledged");
            await receiver.WaitForExitAsync(token);if(receiver.ExitCode!=0)throw new InvalidOperationException("OwnedReceiverFailed");checks.Add("ActualTwoProcessUTF8CopyDataKind1024");
            if(await reply.SendAsync(42,"checksimilar",0,token)!=LegacyLaunchOutcome.Refused)throw new InvalidOperationException("ClosedPeerNotRefused");checks.Add("ClosedPeerBirthCaptureRefused");
            try{LegacyCallbackReply.Capture(new(null,"control","key","https://unconfigured.example.invalid/reply"),LegacyCallbackReply.ParseOrigins(""));throw new InvalidOperationException("UnconfiguredOriginAdmitted");}
            catch(LegacyLaunchException){checks.Add("UnconfiguredNetworkRefusedBeforeAnyRequest");}
        }
        catch(Exception error){failure=error is InvalidOperationException?error.Message:error.GetType().Name;}
        finally
        {
            if(!receiver.HasExited){receiver.CloseMainWindow();using var drain=new CancellationTokenSource(TimeSpan.FromSeconds(3));try{await receiver.WaitForExitAsync(drain.Token);}catch(OperationCanceledException){}}
        }
        File.WriteAllText(Path.Combine(args[1],"callback.json"),JsonSerializer.Serialize(new{Success=failure is null,Failure=failure,Checks=checks,NetworkRequests=false,DatabaseWrites=false}));return failure is null?0:1;
    }
    [StructLayout(LayoutKind.Sequential)]private struct ProofCopyData{internal nint Kind;internal int Bytes;internal nint Data;}
}
