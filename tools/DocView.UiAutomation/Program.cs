using System.IO;
using System.Text.Json;
using System.Windows;

namespace DocView.UiAutomation;

/// <summary>One scoped automation operation supplied by the PowerShell launcher, outside command-line text.</summary>
/// <remarks>The launcher owns the request file and deletes it after completion, including any text input.</remarks>
internal sealed record Request
{
    public string Action { get; init; } = "list";
    public int ProcessId { get; init; }
    public long WindowHandle { get; init; }
    public string? AutomationId { get; init; }
    public string? ControlType { get; init; }
    public string? Name { get; init; }
    public string? Text { get; init; }
    public string? Key { get; init; }
    public string? OutputPath { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int EndX { get; init; }
    public int EndY { get; init; }
}

/// <summary>Console automation client and a separate, synthetic WPF probe used by the smoke scenario.</summary>
/// <remarks>
/// UI Automation and PrintWindow can block inside another process. The PowerShell launcher
/// supplies a process deadline. This client runs separately from every application UI thread.
/// </remarks>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if (args.Length == 1 && args[0] == "--probe")
            return new Application().Run(new ProbeWindow());
        try
        {
            if (args.Length != 1) throw new ArgumentException("Supply the launcher-generated JSON request path.");
            var request = JsonSerializer.Deserialize<Request>(File.ReadAllText(args[0]))
                ?? throw new ArgumentException("Empty request.");
            object result = request.Action == "self-test" ? ProbeWindow.Verify(request.OutputPath) : WindowDriver.Execute(request);
            Console.WriteLine(JsonSerializer.Serialize(result));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { Error = error.GetType().Name, error.Message }));
            return 1;
        }
    }
}
