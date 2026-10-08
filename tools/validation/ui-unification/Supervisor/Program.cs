using System.Diagnostics;
using System.Text.Json;
using DocView.Infrastructure;

/// <summary>Per-invocation supervisor: never inventories/adopts foreign processes or takes an inter-agent lease.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 3 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1])) return 2;
        Guid invocation = Guid.NewGuid();
        // Unique lease is a release proof for this invocation only, not a shared machine/session admission gate.
        using var mutex = new Mutex(false, "Local\\DocView.UiUnification." + invocation.ToString("N"));
        bool held = mutex.WaitOne(0);
        try
        {
            if (!held) return 2;
            return RunAsync(args, invocation).GetAwaiter().GetResult();
        }
        finally
        {
            if (held) mutex.ReleaseMutex();
            File.WriteAllText(Path.Combine(args[1], "invocation-release.json"), JsonSerializer.Serialize(new
            { Invocation = invocation, MutexReturned = held, SharedAdmission = false }));
        }
    }

    private static async Task<int> RunAsync(string[] args, Guid invocation)
    {
        bool normal = false, forced = false, exited = false;
        int? exit = null; string? failure = null;
        Process? child = null; BrowserProcessJob? job = null;
        Task<string>? stdout = null, stderr = null;
        try
        {
            var start = new ProcessStartInfo(args[0])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            start.ArgumentList.Add(args[1]); start.ArgumentList.Add(args[2]);
            child = Process.Start(start) ?? throw new InvalidOperationException();
            _ = child.Handle;
            job = new BrowserProcessJob(child);
            File.WriteAllText(Path.Combine(args[1], "owned-process.json"), JsonSerializer.Serialize(new
            { Invocation = invocation, child.Id, StartUtcTicks = child.StartTime.ToUniversalTime().Ticks, child.SessionId }));
            stdout = ReadBoundedAsync(child.StandardOutput); stderr = ReadBoundedAsync(child.StandardError);
            await child.StandardInput.WriteLineAsync("RUN"); await child.StandardInput.FlushAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            await child.WaitForExitAsync(deadline.Token); exit = child.ExitCode; normal = true;
            string result = await stdout.WaitAsync(TimeSpan.FromSeconds(5));
            using var parsed = JsonDocument.Parse(result);
            if (exit != 0 || !parsed.RootElement.GetProperty("RuntimeProofSuccess").GetBoolean()) throw new InvalidOperationException("Proof failed.");
            File.WriteAllText(Path.Combine(args[1], "runtime-result.json"), result);
        }
        catch (Exception error) { failure = error.GetType().Name; }
        finally
        {
            if (child is not null && !child.HasExited)
            {
                forced = true;
                if (job is null) child.Kill(true);
                job?.Dispose(); job = null;
                try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch { failure = "OwnedExitUnproven"; }
            }
            exited = child?.HasExited == true; job?.Dispose(); child?.Dispose();
            foreach (var pipe in new[] { stdout, stderr }) if (pipe is not null)
                try { await pipe.WaitAsync(TimeSpan.FromSeconds(5)); } catch { failure = "PipeDrainUnproven"; }
        }
        var receipt = new
        {
            Invocation = invocation,
            NormalExit = normal,
            ActualExit = exited,
            ExitCode = exit,
            ForcedCleanup = forced,
            FailureType = failure,
            Success = normal && exited && !forced && failure is null
        };
        File.WriteAllText(Path.Combine(args[1], "supervisor-result.json"), JsonSerializer.Serialize(receipt));
        return receipt.Success ? 0 : 1;
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader)
    {
        char[] buffer = new char[4096]; var value = new System.Text.StringBuilder(); int count;
        while ((count = await reader.ReadAsync(buffer)) != 0)
        {
            if (value.Length + count > 262144) throw new InvalidDataException("Proof pipe bound exceeded.");
            value.Append(buffer, 0, count);
        }
        return value.ToString();
    }
}
