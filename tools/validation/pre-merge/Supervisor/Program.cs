using System.Diagnostics;
using System.Text.Json;
using DocView.Infrastructure;

namespace DocView.PreMerge.Supervisor;

/// <summary>Assigns the original 1 GiB/16-process bound before the synthetic WPF proof starts any native work.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 4) return 2;
        var start = new ProcessStartInfo(args[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
        foreach (string value in args.Skip(1)) start.ArgumentList.Add(value);
        using var process = Process.Start(start)!;
        using var job = new BrowserProcessJob(process);
        using var scope = new DocViewValidation.OwnedProcessScope(); scope.Admit(process);
        var retained = new List<DocViewValidation.RetainedProcess>();
        await process.StandardInput.WriteLineAsync("RUN"); await process.StandardInput.FlushAsync();
        bool normal = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(360));
            var exit = process.WaitForExitAsync(timeout.Token);
            while (!exit.IsCompleted)
            {
                foreach (int id in scope.Members())
                {
                    if (retained.Any(p => p.Id == id && !p.HasExited)) continue;
                    if (retained.Count >= 512) throw new InvalidOperationException("Proof process history exceeded its finite bound.");
                    try { retained.Add(new(id)); }
                    catch (System.ComponentModel.Win32Exception) when (!scope.Members().Contains(id)) { }
                }
                await Task.Delay(20, timeout.Token);
            }
            await exit;
            if (scope.ActiveCount != 0) throw new InvalidOperationException("Native descendants remained after proof exit.");
            normal = true;
        }
        finally
        {
            File.WriteAllText(Path.Combine(args[1], "bounded-supervisor.json"), JsonSerializer.Serialize(new
            {
                NormalExit = normal,
                ActualExit = process.HasExited,
                ExitCode = process.HasExited ? process.ExitCode : (int?)null,
                MemoryBytes = 1073741824,
                ProcessLimit = 16,
                ActiveProcesses = scope.ActiveCount,
                Processes = retained.Select(p => new { p.Id, p.StartTimeUtcTicks, Executable = Path.GetFileName(p.Executable), ActualExit = p.HasExited, ExitCode = p.HasExited ? p.ExitCode : (int?)null }).ToArray()
            }));
            foreach (var item in retained) item.Dispose();
        }
        return process.ExitCode;
    }
}
