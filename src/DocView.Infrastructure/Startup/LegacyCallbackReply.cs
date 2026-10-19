using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using DocView.Application;
using DocView.Browser.Contracts;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Зафиксированное исходное назначение обратного вызова; одна ограниченная попытка без перенаправления, чужой активации и повтора.</summary>
[SupportedOSPlatform("windows")]
public sealed class LegacyCallbackReply
{
    private readonly LaunchCallback callback;
    private readonly int pid,session;
    private readonly long birth;
    private readonly string sid;
    private readonly Uri? address;
    private LegacyCallbackReply(LaunchCallback callback,IReadOnlySet<string> allowedOrigins)
    {
        callback.Validate();this.callback=callback;
        using var current=Process.GetCurrentProcess();session=current.SessionId;
        using var identity=WindowsIdentity.GetCurrent();sid=identity.User?.Value??throw new LegacyLaunchException("LaunchCallbackIdentityUnavailable");
        if(callback.WindowHandle is {} hwnd)
        {
            GetWindowThreadProcessId((nint)hwnd,out uint owner);
            if(owner==0 || owner>int.MaxValue)throw new LegacyLaunchException("LaunchCallbackWindowUnavailable");
            pid=(int)owner;using var peer=Process.GetProcessById(pid);birth=peer.StartTime.ToUniversalTime().Ticks;VerifyWindow();
        }
        else if(callback.Url.Length>2048 || !Uri.TryCreate(callback.Url,UriKind.Absolute,out address) || !BrowserOrigins.Allows(address.AbsoluteUri,allowedOrigins))
            throw new LegacyLaunchException("LaunchCallbackOriginUnavailable");
    }
    /// <summary>Проверяет точное назначение до показа диалога; пустая конфигурация источников отклоняет веб-ответы.</summary>
    public static LegacyCallbackReply Capture(LaunchCallback callback,IReadOnlySet<string> allowedOrigins)=>new(callback,allowedOrigins);
    /// <summary>Ограниченные явные источники обратных вызовов; конечная точка и источник браузера не выводятся автоматически.</summary>
    public static IReadOnlySet<string> ParseOrigins(string raw)
    {
        if(raw.Length>4096)throw new LegacyLaunchException("LaunchCallbackOriginsInvalid");
        var origins=new HashSet<string>(raw.Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal);
        if(origins.Count>16 || origins.Any(x=>!BrowserOrigins.IsOrigin(x)))throw new LegacyLaunchException("LaunchCallbackOriginsInvalid");
        return origins;
    }
    /// <summary>Отправляет исходный числовой результат: положительный ID, 0 — отмена, -1 — неверно или недоступно, -2 — новый.</summary>
    public async Task<LegacyLaunchOutcome> SendAsync(int value,string command,nint sender,CancellationToken token)
    {
        if(value < -2 || command is not("search" or "checksimilar"))throw new ArgumentException("Invalid legacy callback result.");
        token.ThrowIfCancellationRequested();
        if(callback.WindowHandle is not null)
            return await Task.Run(()=>SendWindow(value,sender,token),CancellationToken.None).ConfigureAwait(false);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var handler=new HttpClientHandler{UseDefaultCredentials=true,AllowAutoRedirect=false};
        using var client=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
        using var request=new HttpRequestMessage(HttpMethod.Post,address){Content=new FormUrlEncodedContent(new Dictionary<string,string>
        { ["value"]=value.ToString(System.Globalization.CultureInfo.InvariantCulture),["valueText"]="",["control"]=callback.Control,["callbackKey"]=callback.Key,["command"]=command,["escaped"]="0" })};
        try
        {using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);return response.IsSuccessStatusCode?LegacyLaunchOutcome.Completed:LegacyLaunchOutcome.Unknown;}
        catch(Exception error) when(error is HttpRequestException or OperationCanceledException){return LegacyLaunchOutcome.Unknown;}
    }
    private LegacyLaunchOutcome SendWindow(int value,nint sender,CancellationToken token)
    {
        try{VerifyWindow();}catch(Exception error) when(error is ArgumentException or InvalidOperationException or LegacyLaunchException or System.ComponentModel.Win32Exception){return LegacyLaunchOutcome.Refused;}
        token.ThrowIfCancellationRequested();
        byte[] text=Encoding.UTF8.GetBytes(value.ToString(System.Globalization.CultureInfo.InvariantCulture));nint buffer=Marshal.AllocHGlobal(text.Length),packet=0;
        try
        {
            Marshal.Copy(text,0,buffer,text.Length);var data=new CopyData{Kind=1024,Bytes=text.Length,Data=buffer};packet=Marshal.AllocHGlobal(Marshal.SizeOf<CopyData>());Marshal.StructureToPtr(data,packet,false);
            nint sent=SendMessageTimeout((nint)callback.WindowHandle!.Value,0x4A,sender,packet,2|32,2000,out nuint receipt);
            return sent!=0 && receipt==1 && !token.IsCancellationRequested?LegacyLaunchOutcome.Completed:LegacyLaunchOutcome.Unknown;
        }
        finally{if(packet!=0)Marshal.FreeHGlobal(packet);Marshal.FreeHGlobal(buffer);}
    }
    private void VerifyWindow()
    {
        nint hwnd=(nint)callback.WindowHandle!.Value;GetWindowThreadProcessId(hwnd,out uint owner);
        using var peer=Process.GetProcessById(pid);
        if(!IsWindow(hwnd)||owner!=(uint)pid||peer.SessionId!=session||peer.StartTime.ToUniversalTime().Ticks!=birth)throw new LegacyLaunchException("LaunchCallbackWindowChanged");
        using var process=OpenProcess(0x1000,false,(uint)pid);
        if(process.IsInvalid || !OpenProcessToken(process,8,out var access))throw new LegacyLaunchException("LaunchCallbackIdentityUnavailable");
        using(access)using(var identity=new WindowsIdentity(access.DangerousGetHandle()))
            if(identity.User?.Value!=sid)throw new LegacyLaunchException("LaunchCallbackIdentityRefused");
    }
    [StructLayout(LayoutKind.Sequential)]private struct CopyData{internal nint Kind;internal int Bytes;internal nint Data;}
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(nint hwnd,out uint processId);
    [DllImport("user32.dll")]private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll",SetLastError=true)]private static extern nint SendMessageTimeout(nint hwnd,uint message,nint wParam,nint lParam,uint flags,uint milliseconds,out nuint result);
    [DllImport("kernel32.dll",SetLastError=true)]private static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("advapi32.dll",SetLastError=true)]private static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);
}
