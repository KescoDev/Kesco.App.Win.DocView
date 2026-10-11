using System.Diagnostics;
using System.IO;
using System.Text.Json;

/// <summary>Samples only the supervisor's retained invocation identities, verified again before reading memory.</summary>
internal sealed class OwnedMemorySampler : IAsyncDisposable
{
    private readonly string root;
    private readonly CancellationTokenSource stop = new();
    private readonly Task observer;
    private readonly Dictionary<(int, long), long> instancePeaks = [];
    private long peakWorking, peakPrivate;
    private int samples, unavailable;
    internal OwnedMemorySampler(string root) { this.root = root; observer = Task.Run(Observe); }
    private async Task Observe()
    {
        int session = Process.GetCurrentProcess().SessionId;
        while (!stop.IsCancellationRequested)
        {
            long working = 0, privateBytes = 0;
            try
            {
                // Observation must permit the owner to refresh its identity ledger concurrently.
                // File.ReadAllTextAsync's read-only sharing can refuse the supervisor's next write.
                await using var ledger = new FileStream(Path.Combine(root, "owned-runtime-identities.json"),
                    FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var identities = await JsonDocument.ParseAsync(ledger, cancellationToken: stop.Token);
                foreach (var identity in identities.RootElement.EnumerateArray())
                {
                    if (identity.GetProperty("Kind").GetString() != "Descendant") continue;
                    int id = identity.GetProperty("Id").GetInt32(); long start = identity.GetProperty("StartTimeUtcTicks").GetInt64();
                    try
                    {
                        using var process = Process.GetProcessById(id);
                        if (process.SessionId != session || process.StartTime.ToUniversalTime().Ticks != start ||
                            !string.Equals(process.MainModule?.FileName, identity.GetProperty("Executable").GetString(), StringComparison.OrdinalIgnoreCase)) continue;
                        working += process.WorkingSet64; privateBytes += process.PrivateMemorySize64;
                        instancePeaks[(id, start)] = Math.Max(instancePeaks.GetValueOrDefault((id, start)), process.PeakWorkingSet64);
                    }
                    catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { unavailable++; }
                }
                peakWorking = Math.Max(peakWorking, working); peakPrivate = Math.Max(peakPrivate, privateBytes); samples++;
                await Task.Delay(100, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) when (error is IOException or JsonException) { unavailable++; await Task.Delay(100); }
        }
    }
    public async ValueTask DisposeAsync()
    {
        stop.Cancel(); await observer;
        File.WriteAllText(Path.Combine(root, "owned-memory-observation.json"), JsonSerializer.Serialize(new
        {
            Scope = "Invocation descendants: GUI proof, observed workers and console helpers; excludes supervisor/launcher",
            IntervalMilliseconds = 100, Samples = samples, UnavailableReads = unavailable,
            SampledConcurrentPeakWorkingSetBytes = peakWorking, SampledConcurrentPeakPrivateBytes = peakPrivate,
            ProcessPeakWorkingSets = instancePeaks.Select(value => new { Pid = value.Key.Item1, StartTimeUtcTicks = value.Key.Item2, Bytes = value.Value }),
            Complete = false, Missing = "Polling can miss short-lived processes/inter-sample peaks; includes independent oracle/receipt overhead; not product-only performance acceptance"
        }));
        stop.Dispose();
    }
}
