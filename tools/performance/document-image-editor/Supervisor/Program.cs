using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using DocView.Infrastructure;
using Microsoft.Win32.SafeHandles;

namespace DocView.EditorPerf.Supervisor;

/// <summary>Finite independent owner and 25 ms sampler for the pinned-baseline measurement child and all its workers.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length != 4 || Path.GetFileName(args[0]) != "DocView.EditorPerf.Measurement.exe" ||
            !Path.GetFullPath(args[1]).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
            args[3] is not ("corpus" or "self-check" or "cache-contract" or "cache-session" or "measure" or "ui" or "ui-cache" or "ui-full-cache" or "ui-full-cache-lifecycle" or "ui-lifecycle" or "ui-navigation-fix" or "ui-presentation" or "lifecycle" or "pdf-meta" or "tiff-gray" or "tiff-lzw")) return 2;
        var start = new ProcessStartInfo(Path.GetFullPath(args[0]))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in args.Skip(1)) start.ArgumentList.Add(argument);
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in new[] { "PATH", "SystemRoot", "WINDIR", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA", "USERPROFILE", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "COMSPEC", "SystemDrive", "PROCESSOR_ARCHITECTURE" })
            if (start.Environment.TryGetValue(key, out var value)) environment[key] = value;
        start.Environment.Clear(); foreach (var pair in environment) start.Environment[pair.Key] = pair.Value;
        start.Environment["DOCVIEW_RENDER_BACKEND"] = "cpu";
        Process? process = null; BrowserProcessJob? job = null; DecoderJob? decoderJob = null; Task<string>? stdout = null; Task? stderr = null, sampling = null;
        using var sampleLifetime = new CancellationTokenSource(); using var pipes = new CancellationTokenSource();
        var samples = new List<ResourceSample>(); string? failure = null; JsonElement? child = null;
        bool normal = false, actualExit = false, forced = false; int? nativeExit = null; int remaining = -1; JobTotals? totals = null;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException(); _ = process.Handle;
            job = new BrowserProcessJob(process);
            // The independent owner retains the nested decoder job until the actual child exits.
            // A child must never dispose a kill-on-close job containing itself before writing its receipt.
            if (args[3] is "pdf-meta" or "tiff-gray" or "tiff-lzw") decoderJob = new DecoderJob(process);
            var handle = (SafeFileHandle)typeof(BrowserProcessJob).GetField("handle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(job)!;
            stdout = ReadBoundedAsync(process.StandardOutput.BaseStream, pipes.Token); stderr = DrainAsync(process.StandardError.BaseStream, pipes.Token);
            sampling = SampleAsync(handle, process.Id, samples, sampleLifetime.Token);
            await process.StandardInput.WriteLineAsync("RUN"); await process.StandardInput.FlushAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            await process.WaitForExitAsync(deadline.Token); normal = true; nativeExit = process.ExitCode; actualExit = true;
            remaining = JobProcesses(handle).Length;
            totals = ReadJobTotals(handle);
            using var document = JsonDocument.Parse(await stdout.WaitAsync(TimeSpan.FromSeconds(5))); child = document.RootElement.Clone();
            if (nativeExit != 0 || !child.Value.GetProperty("Success").GetBoolean() || remaining != 0) throw new InvalidOperationException();
        }
        catch (Exception error) { failure = error.GetType().Name; }
        finally
        {
            sampleLifetime.Cancel(); if (sampling is not null) try { await sampling.WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception error) { failure ??= error.GetType().Name; }
            if (process is not null && !process.HasExited)
            {
                forced = true; if (job is null) process.Kill(); job?.Dispose(); job = null;
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception error) { failure ??= error.GetType().Name; }
            }
            if (remaining > 0) forced = true;
            decoderJob?.Dispose(); job?.Dispose(); actualExit = process?.HasExited == true;
            pipes.Cancel(); foreach (var task in new Task?[] { stdout, stderr }) if (task is not null)
                try { await task.WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception error) { failure ??= error.GetType().Name; }
            bool success = failure is null && normal && nativeExit == 0 && actualExit && !forced && remaining == 0;
            var receipt = new { Success = success, Mode = args[3], NormalExit = normal, NativeExitCode = nativeExit, ActualExit = actualExit,
                ForcedCleanup = forced, RemainingOwnedProcesses = remaining, DeadlineSeconds = 900, FailureType = failure,
                SampleIntervalMilliseconds = 25, Samples = samples, JobTotals = totals, Child = child };
            string output = Path.Combine(Path.GetFullPath(args[1]), args[3] + "-supervisor.json");
            await File.WriteAllTextAsync(output, JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine(JsonSerializer.Serialize(new { success, normal, nativeExit, actualExit, forced, remaining, failure, SampleCount = samples.Count }));
            process?.Dispose();
        }
        return failure is null && normal && actualExit && !forced && remaining == 0 ? 0 : 1;
    }

    private static async Task SampleAsync(SafeFileHandle job, int parent, List<ResourceSample> samples, CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
        try
        {
            do
            {
                var rows = new List<ProcessSample>();
                foreach (int pid in JobProcesses(job))
                {
                    try { using var process = Process.GetProcessById(pid); process.Refresh(); rows.Add(new(pid == parent,
                        process.PrivateMemorySize64, process.WorkingSet64, process.HandleCount, process.Threads.Count, process.TotalProcessorTime.TotalMilliseconds)); }
                    catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
                samples.Add(new(Stopwatch.GetTimestamp(), rows.ToArray()));
                if (samples.Count > 40000) throw new InvalidDataException();
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
    private static int[] JobProcesses(SafeFileHandle handle)
    {
        IntPtr buffer = Marshal.AllocHGlobal(8 + 16 * IntPtr.Size);
        try
        {
            if (!QueryInformationJobObject(handle, 3, buffer, (uint)(8 + 16 * IntPtr.Size), IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
            int count = Marshal.ReadInt32(buffer, 4); if (count is < 0 or > 16) throw new InvalidDataException();
            return Enumerable.Range(0, count).Select(index => checked((int)Marshal.ReadIntPtr(buffer, 8 + index * IntPtr.Size))).ToArray();
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int informationClass, IntPtr information, uint length, IntPtr returnedLength);
    private sealed record ProcessSample(bool Parent, long PrivateBytes, long WorkingSetBytes, int Handles, int Threads, double CpuMilliseconds);
    private sealed record ResourceSample(long Tick, ProcessSample[] Processes);
    private sealed record JobTotals(double CpuMs, int TotalProcesses, int ActiveProcesses, long ReadOperations, long WriteOperations, long ReadBytes, long WriteBytes, long OtherBytes);
    private static JobTotals ReadJobTotals(SafeFileHandle handle)
    {
        IntPtr buffer = Marshal.AllocHGlobal(96);
        try
        {
            if (!QueryInformationJobObject(handle, 8, buffer, 96, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
            return new((Marshal.ReadInt64(buffer, 0) + Marshal.ReadInt64(buffer, 8)) / 10000d, Marshal.ReadInt32(buffer, 36), Marshal.ReadInt32(buffer, 40),
                Marshal.ReadInt64(buffer, 48), Marshal.ReadInt64(buffer, 56), Marshal.ReadInt64(buffer, 72), Marshal.ReadInt64(buffer, 80), Marshal.ReadInt64(buffer, 88));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    private static async Task<string> ReadBoundedAsync(Stream stream, CancellationToken token)
    {
        byte[] result = new byte[65536]; int count = 0;
        while (count < result.Length) { int read = await stream.ReadAsync(result.AsMemory(count), token); if (read == 0) return new UTF8Encoding(false, true).GetString(result, 0, count); count += read; }
        throw new InvalidDataException();
    }
    private static async Task DrainAsync(Stream stream, CancellationToken token)
    { byte[] buffer = new byte[4096]; while (await stream.ReadAsync(buffer, token) != 0) { } }
}
