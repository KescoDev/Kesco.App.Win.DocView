using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Infrastructure;

namespace DocView.B15B18.Supervisor;

/// <summary>Independent finite owner for actual DocView feature-window proofs; no GUI is loaded here.</summary>
/// <remarks>Uses existing browser job bounds and a trusted synthetic executable. Normal exit and forced cleanup
/// remain distinct; output is bounded and stderr discarded. No addresses/scripts/capabilities enter argv.</remarks>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length is not (2 or 3) || args.Length == 3 && args[2] is not ("--review-fixes" or "--completion-native" or "--completion-network" or "--completion-devices") || Path.GetFileName(args[0]) != "DocView.B15B18.GuiProof.exe" || !Path.GetFullPath(args[1]).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) return 2;
        string executable = Path.GetFullPath(args[0]);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(Path.GetFullPath(args[1]));
        if (args.Length == 3) start.ArgumentList.Add(args[2]);
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in new[] { "PATH", "SystemRoot", "WINDIR", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA",
            "USERPROFILE", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "COMSPEC", "SystemDrive", "PROCESSOR_ARCHITECTURE" })
            if (start.Environment.TryGetValue(key, out string? value)) environment[key] = value;
        start.Environment.Clear();
        foreach (var item in environment) start.Environment[item.Key] = item.Value;
        Process? process = null; BrowserProcessJob? job = null;
        bool normal = false, forced = false, actualExit = false;
        int? nativeExit = null; string? failure = null;
        JsonElement? proof = null; Task<string>? outputTask = null; Task? errorTask = null;
        var binaries = new Dictionary<string, string>(StringComparer.Ordinal);
        using var pipeLifetime = new CancellationTokenSource();
        try
        {
            foreach (string name in new[] { "DocView.B15B18.GuiProof.dll", "DocView.Domain.dll", "DocView.Application.dll",
                "DocView.Infrastructure.dll", "DocView.Persistence.SqlServer.dll", "DocView.DataAccess.dll",
                "DocView.Presentation.Core.dll", "DocView.Presentation.Wpf.dll", "DocView.Simulation.dll", "DocView.Imaging.Contracts.dll" })
            {
                using var binary = File.OpenRead(Path.Combine(Path.GetDirectoryName(executable)!, name));
                binaries.Add(name, Convert.ToHexString(SHA256.HashData(binary)));
            }
            process = Process.Start(start) ?? throw new InvalidOperationException("Proof launch failed.");
            _ = process.Handle;
            job = new BrowserProcessJob(process);
            await process.StandardInput.WriteLineAsync("RUN"); await process.StandardInput.FlushAsync();
            outputTask = ReadBoundedAsync(process.StandardOutput.BaseStream, pipeLifetime.Token);
            errorTask = DrainAsync(process.StandardError.BaseStream, pipeLifetime.Token);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await process.WaitForExitAsync(deadline.Token);
            normal = true; nativeExit = process.ExitCode; actualExit = process.HasExited;
            string output = await outputTask.WaitAsync(TimeSpan.FromSeconds(5));
            using var document = JsonDocument.Parse(output);
            proof = document.RootElement.Clone();
            if (nativeExit != 0 || proof.Value.GetProperty("RuntimeProofSuccess").GetBoolean() != true)
                throw new InvalidOperationException("Runtime proof did not succeed.");
        }
        catch (Exception error) { failure = error.GetType().Name; }
        finally
        {
            if (process is not null && !process.HasExited)
            {
                forced = true;
                // Assignment failure still leaves a directly retained owned child to terminate.
                if (job is null) process.Kill();
                job?.Dispose(); job = null;
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (Exception error) { failure ??= error.GetType().Name; }
            }
            actualExit = process?.HasExited == true;
            job?.Dispose();
            pipeLifetime.Cancel();
            foreach (Task? task in new Task?[] { outputTask, errorTask }) if (task is not null)
                try { await task.WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception error) { failure ??= error.GetType().Name; }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Success = normal && nativeExit == 0 && actualExit && !forced && failure is null,
                NormalExit = normal,
                NativeExitCode = nativeExit,
                ActualExit = actualExit,
                ForcedCleanup = forced,
                DeadlineSeconds = 60,
                FailureType = failure,
                Proof = proof,
                ManagedBinarySha256 = binaries,
                BinarySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable)))
            }));
            process?.Dispose();
        }
        return failure is null && normal && actualExit && !forced ? 0 : 1;
    }

    private static async Task<string> ReadBoundedAsync(Stream stream, CancellationToken token)
    {
        byte[] result = new byte[16 * 1024]; int count = 0;
        while (count < result.Length)
        {
            int read = await stream.ReadAsync(result.AsMemory(count), token);
            if (read == 0) return new UTF8Encoding(false, true).GetString(result, 0, count);
            count += read;
        }
        throw new InvalidDataException("Proof output exceeded bound.");
    }

    private static async Task DrainAsync(Stream stream, CancellationToken token)
    {
        byte[] buffer = new byte[1024];
        while (await stream.ReadAsync(buffer, token) != 0) { }
    }
}
