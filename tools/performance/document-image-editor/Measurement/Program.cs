using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace DocView.EditorPerf.Measurement;

/// <summary>Private, pinned, CPU-only measurement entry. The independent job owner sends RUN before work begins.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3 || Console.ReadLine() != "RUN") return 2;
        TextWriter receipts = Console.Out;
        Console.SetOut(TextWriter.Null); Console.SetError(TextWriter.Null);
        try
        {
            File.WriteAllText(Path.Combine(args[0], args[2] + "-runtime.json"), JsonSerializer.Serialize(new
            {
                Framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                Is64BitProcess = Environment.Is64BitProcess, LogicalProcessors = Environment.ProcessorCount,
                ServerGc = System.Runtime.GCSettings.IsServerGC, GcLatencyMode = System.Runtime.GCSettings.LatencyMode.ToString()
            }));
            if (args[2] == "corpus") Corpus.CreateAsync(args[0]).GetAwaiter().GetResult();
            else if (args[2] == "self-check")
            {
                long start = Stopwatch.GetTimestamp(); Thread.Sleep(100);
                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (ms is < 90 or > 500) throw new InvalidOperationException();
                byte[] buffer = new byte[16 * 1024 * 1024]; Array.Fill(buffer, (byte)1);
                Thread.Sleep(500); GC.KeepAlive(buffer);
                File.WriteAllText(Path.Combine(args[0], "self-check-evidence.json"), JsonSerializer.Serialize(new { TimerMs = ms, ExpectedLowerMs = 90, ExpectedUpperMs = 500, OwnedAllocationBytes = buffer.Length, StopwatchFrequency = Stopwatch.Frequency }));
            }
            else if (args[2] == "measure") NativeMeasurements.RunAsync(args[0], args[1]).GetAwaiter().GetResult();
            else if (args[2] == "lifecycle") LifecycleMeasurements.RunAsync(args[0], args[1]).GetAwaiter().GetResult();
            else if (args[2] == "pdf-meta") PdfMetadataExperiment.RunAsync(args[0]).GetAwaiter().GetResult();
            else if (args[2] == "tiff-gray") GrayTiffExperiment.RunAsync(args[0]).GetAwaiter().GetResult();
            else if (args[2] == "tiff-lzw") GrayTiffExperiment.RunAsync(args[0], true).GetAwaiter().GetResult();
            else if (args[2] == "ui") return UiMeasurements.Run(args[0], args[1], receipts);
            else if (args[2] == "ui-cache") return UiMeasurements.Run(args[0], args[1], receipts, true);
            else if (args[2] == "ui-full-cache") return UiMeasurements.Run(args[0], args[1], receipts, fullPageCache: true);
            else if (args[2] == "ui-full-cache-lifecycle") return UiMeasurements.Run(args[0], args[1], receipts, lifecycle: true, fullPageCache: true);
            else if (args[2] == "cache-contract") CacheContractMeasurements.RunAsync(args[0]).GetAwaiter().GetResult();
            else if (args[2] == "cache-session") CacheSessionMeasurements.RunAsync(args[0], args[1]).GetAwaiter().GetResult();
            else if (args[2] == "ui-lifecycle") return UiMeasurements.Run(args[0], args[1], receipts, lifecycle: true);
            else if (args[2] == "ui-navigation-fix") return UiMeasurements.Run(args[0], args[1], receipts, lifecycle: true, navigationFix: true);
            else if (args[2] == "ui-presentation") return UiMeasurements.Run(args[0], args[1], receipts, presentation: true);
            else throw new NotSupportedException();
            receipts.WriteLine(JsonSerializer.Serialize(new { Success = true, Mode = args[2] })); return 0;
        }
        catch (Exception error)
        { receipts.WriteLine(JsonSerializer.Serialize(new { Success = false, FailureType = error.GetType().Name })); return 1; }
    }
}
