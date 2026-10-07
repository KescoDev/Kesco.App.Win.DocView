using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using DocView.Browser.Contracts;
using DocView.Infrastructure;
using DocView.LegacyIe.RuntimeProof;

namespace DocView.LegacyIe.HostProof;

/// <summary>WPF owner proves the actual isolated host/stdio/child HWND, not a mocked lifecycle.</summary>
/// <remarks>No page content leaves the fixed loopback fixture. The external supervisor owns the parent job.
/// Each directly retained child has the existing browser job, a finite timeout and actual exit observation.</remarks>
internal static class Program
{
    private static readonly List<string> cases = [];
    private static readonly List<object> exits = [];
    private static string legacy = null!, chromium = null!;
    private static nint parent;
    private static int forced;
    private static string? lastPhase, lastCode;
    private static BrowserState? lastState;
    private static bool mshtmlInHost;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0) return 2;
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        if (root is null) return 2;
        string desktop = Path.Combine(root.FullName, "src/DocView.Presentation.Wpf/bin/Release/net10.0-windows");
        legacy = Path.Combine(desktop, "LegacyBrowserHost/DocView.Browser.LegacyHost.exe");
        chromium = Path.Combine(desktop, "BrowserHost/DocView.Browser.Host.exe");
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "DocView owned browser proof", Width = 850, Height = 500 };
        Task? run = null; int exit = 1;
        window.SourceInitialized += (_, _) => parent = new WindowInteropHelper(window).Handle;
        window.Loaded += (_, _) => run = RunAsync(window, result => { exit = result; app.Shutdown(); });
        try { app.Run(window); return run?.IsCompleted == true ? exit : 1; }
        catch { return 1; }
    }

    private static BrowserCommand Command(BrowserCommandKind kind, string? address = null) =>
        new(BrowserProtocol.Version, Guid.NewGuid(), kind, parent.ToInt64(), Environment.ProcessId,
            480, 260, ["http://127.0.0.1:12345"], address);

    private static async Task RunAsync(Window window, Action<int> finish)
    {
        bool success = false; string? failure = null, assertion = null; object? cef = null;
        try
        {
            await using (var host = new Host(legacy))
            {
                await host.ExpectAsync(Command(BrowserCommandKind.Open), BrowserState.Ready);
                mshtmlInHost = host.Process.Modules.Cast<ProcessModule>().Any(module =>
                    string.Equals(module.ModuleName, "mshtml.dll", StringComparison.OrdinalIgnoreCase));
                Require(mshtmlInHost, "MshtmlNotLoadedInHost");
                nint child = FindHostChild(host.Process.Id);
                Require(child != 0 && GetParent(child) == parent, "ChildNotEmbedded");
                int style = GetWindowLongW(child, -16);
                Require((style & 0x40000000) != 0 && (style & unchecked((int)0x80000000)) == 0, "ChildStyle");
                Require(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(parent), GetWindowDpiAwarenessContext(child)), "DpiMismatch");
                await host.ExpectAsync(Command(BrowserCommandKind.Resize), BrowserState.Ready);
                Require(GetWindowRect(child, out Rect rect) && rect.Right - rect.Left == 480 && rect.Bottom - rect.Top == 260, "PhysicalResize");
                await host.ExpectAsync(Command(BrowserCommandKind.Focus), BrowserState.Ready);
                window.WindowState = WindowState.Minimized;
                await Task.Delay(80);
                Require(IsIconic(parent), "OwnerMinimize");
                window.WindowState = WindowState.Normal;
                await Task.Delay(80);
                Require(!IsIconic(parent), "OwnerRestore");
                var notice = await host.ExpectAsync(Command(BrowserCommandKind.Navigate, "http://127.0.0.1:12345/form"), BrowserState.Blocked);
                Require(notice.Code == "LegacyResourcePolicyUnverified", "PolicyNotExplicit");
                notice = await host.ExpectAsync(Command(BrowserCommandKind.Navigate, "https://outside.invalid/form"), BrowserState.Blocked);
                Require(notice.Code == "OriginDenied", "OriginNotDenied");
                var reply = new EmbeddedSelectionReply(Guid.NewGuid(), Guid.NewGuid(), "cancelled");
                notice = await host.ExpectAsync(Command(BrowserCommandKind.SelectionReply) with { SelectionReply = reply }, BrowserState.Blocked);
                Require(notice.Code == "LegacySelectionUnsupported", "SelectionAccepted");
                await host.ExpectAsync(Command(BrowserCommandKind.Close), BrowserState.Closed);
                await host.ExitAsync(0);
                cases.Add("embedded-style-dpi-resize-focus-minimize-restore-policy-selector-close");
            }
            await using (var host = new Host(legacy))
            {
                await host.ExpectAsync(Command(BrowserCommandKind.Open), BrowserState.Ready);
                host.Process.StandardInput.Close();
                await host.ExitAsync(0);
                cases.Add("private-stdin-eof-normal-exit");
            }
            await using (var host = new Host(legacy))
            {
                await host.ExpectAsync(Command(BrowserCommandKind.Open) with { ParentProcessId = int.MaxValue }, BrowserState.Failed);
                await host.ExitAsync(1);
                cases.Add("foreign-parent-pid-denied");
            }
            await using (var host = new Host(legacy))
            {
                var session = Guid.NewGuid();
                var bootstrap = new BrowserBootstrap(session, $"http://127.0.0.1:12345/docview/v1/sessions/{session:D}", new string('a', 64), "http://127.0.0.1:12345");
                var notice = await host.ExpectAsync(Command(BrowserCommandKind.Open) with { Bootstrap = bootstrap }, BrowserState.Blocked);
                Require(notice.Code == "LegacySelectionUnsupported", "BootstrapAccepted");
                await host.ExitAsync(0);
                cases.Add("selector-bootstrap-explicitly-denied");
            }
            foreach (string malformed in new[] { "oversize", "unknown-field", "partial-header" })
            {
                await using var host = new Host(legacy);
                byte[] header = new byte[4];
                byte[] body = Encoding.UTF8.GetBytes("{\"Version\":1,\"unknown\":1}");
                BinaryPrimitives.WriteInt32LittleEndian(header, malformed == "oversize" ? BrowserProtocol.MaxBytes + 1 : body.Length);
                await host.Process.StandardInput.BaseStream.WriteAsync(header.AsMemory(0, malformed == "partial-header" ? 2 : 4));
                if (malformed == "unknown-field") await host.Process.StandardInput.BaseStream.WriteAsync(body);
                await host.Process.StandardInput.BaseStream.FlushAsync();
                if (malformed == "partial-header") host.Process.StandardInput.Close();
                Require((await host.ReadAsync()).State == BrowserState.Failed, "MalformedAccepted");
                await host.ExitAsync(1); cases.Add("malformed-" + malformed + "-rejected");
            }
            Require(GetModuleHandleW("mshtml.dll") == 0, "MshtmlLoadedInOwner");
            await using (var fixture = new RuntimeFixture())
            {
                fixture.Start();
                await using var host = new Host(chromium);
                await host.ExpectAsync(Command(BrowserCommandKind.Open) with { Origins = [BrowserOrigins.Origin(fixture.Origin)] }, BrowserState.Ready);
                await host.ExpectAsync(Command(BrowserCommandKind.Navigate, new Uri(fixture.Origin, "/plain").AbsoluteUri), BrowserState.Loaded);
                await host.ExpectAsync(Command(BrowserCommandKind.Navigate, new Uri(fixture.Origin, "/negative").AbsoluteUri), BrowserState.Loaded);
                await Task.Delay(1000);
                cef = new { MainLoads = 2, NegativeRequests = fixture.NegativeRequests, fixture.NegativeConnections, fixture.ClientDisconnects, NormalExit = false };
                Require(fixture.NegativeRequests.Count == 0, "ChromiumResourceEscape");
                await host.ExpectAsync(Command(BrowserCommandKind.Close), BrowserState.Closed);
                await host.ExitAsync(0);
                cef = new { MainLoads = 2, NegativeRequests = fixture.NegativeRequests, fixture.NegativeConnections, fixture.ClientDisconnects, NormalExit = true };
                cases.Add("unchanged-chromium-load-negative-resources-normal-exit");
            }
            success = true;
        }
        catch (Exception error) { failure = error.GetType().Name; assertion = (error as ProbeFailureException)?.Code; }
        finally
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                RuntimeProofSuccess = success,
                Cases = cases,
                ActualOwnedExits = exits,
                ForcedCleanupCount = forced,
                FailureType = failure,
                AssertionCode = assertion,
                LastPhase = lastPhase,
                LastHostState = lastState,
                LastHostCode = lastCode,
                ActualDpi = GetDpiForWindow(parent),
                MainMshtmlLoaded = GetModuleHandleW("mshtml.dll") != 0,
                MshtmlLoadedInOwnedHost = mshtmlInHost,
                LegacyBinarySha256 = Hash(legacy),
                ChromiumBinarySha256 = Hash(chromium),
                ChromiumRegression = cef,
                ResourceBoundaryValidated = false,
                RealFormValidated = false,
                IwaValidated = false
            }));
            finish(success ? 0 : 1);
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private sealed class ProbeFailureException(string code) : Exception { internal string Code { get; } = code; }
    private static void Require(bool value, string code) { if (!value) throw new ProbeFailureException(code); }
    private static nint FindHostChild(int process)
    {
        nint found = 0;
        EnumChildWindows(parent, (child, _) =>
        {
            GetWindowThreadProcessId(child, out uint owner);
            if (owner == process && GetParent(child) == parent) found = child;
            return true;
        }, 0);
        return found;
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly BrowserProcessJob job;
        private readonly Task stderr;
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromSeconds(40));
        internal Process Process { get; }
        internal Host(string executable)
        {
            var start = new ProcessStartInfo(executable, "--stdio")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in new[] { "PATH", "SystemRoot", "WINDIR", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA", "USERPROFILE", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "COMSPEC", "SystemDrive", "PROCESSOR_ARCHITECTURE" })
                if (start.Environment.TryGetValue(key, out string? value)) environment[key] = value;
            start.Environment.Clear();
            foreach (var pair in environment) start.Environment[pair.Key] = pair.Value;
            Process = Process.Start(start) ?? throw new InvalidOperationException("OwnedLaunch");
            _ = Process.Handle;
            try { job = new(Process); } catch { Process.Kill(); Process.Dispose(); throw; }
            stderr = DrainAsync(Process.StandardError.BaseStream);
        }
        internal async Task<BrowserNotice> ReadAsync()
        {
            var reply = await BrowserProtocol.ReadAsync<BrowserNotice>(Process.StandardOutput.BaseStream, deadline.Token)
                ?? throw new EndOfStreamException();
            reply.Validate(); lastState = reply.State; lastCode = reply.Code; return reply;
        }
        internal async Task<BrowserNotice> ExpectAsync(BrowserCommand command, BrowserState expected)
        {
            command.Validate();
            lastPhase = command.Kind.ToString();
            await BrowserProtocol.WriteAsync(Process.StandardInput.BaseStream, command, deadline.Token);
            while (true)
            {
                var reply = await ReadAsync();
                if (reply.CommandId == Guid.Empty && reply.State != BrowserState.Failed) continue;
                Require(reply.CommandId == command.Id || reply.CommandId == Guid.Empty && expected == BrowserState.Failed, "WrongCorrelation");
                Require(reply.State == expected, "WrongState"); return reply;
            }
        }
        internal async Task ExitAsync(int expected)
        {
            await Process.WaitForExitAsync(deadline.Token).WaitAsync(TimeSpan.FromSeconds(5));
            Require(Process.ExitCode == expected, "UnexpectedExit");
            exits.Add(new { NormalExit = true, NativeExitCode = Process.ExitCode, ForcedCleanup = false });
        }
        public async ValueTask DisposeAsync()
        {
            if (!Process.HasExited) { forced++; job.Dispose(); await Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
            job.Dispose();
            deadline.Cancel();
            await stderr.WaitAsync(TimeSpan.FromSeconds(3));
            Process.Dispose(); deadline.Dispose();
        }
        private static async Task DrainAsync(Stream stream)
        { byte[] buffer = new byte[1024]; while (await stream.ReadAsync(buffer) != 0) { } }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindow(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, EnumWindow callback, nint parameter);
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindowDpiAwarenessContext(nint window);
    [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(nint first, nint second);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string name);
}
