using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.ImagingFixtures;

/// <summary>Development-only corpus generator and bounded renderer measurement entry point; never referenced by the application.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is ["probe-gpu"]) return GpuProbe.Run();
        if (args is ["--source-snapshot-v1-stdio"])
            return SourceSnapshotFaultStub.Run();
        if (args is ["--stdio"] or ["--render-once-stdio"])
        {
            // Deliberately unresponsive test adapter: the marker proves the parent sent a request
            // before cancellation/timeout. Only ProcessRendererTests launch this as a worker.
            using var input = Console.OpenStandardInput(); byte[] prefix = new byte[4];
            while (true)
            {
                int first = input.ReadByte(); if (first < 0) return 0;
                prefix[0] = (byte)first; input.ReadExactly(prefix.AsSpan(1));
                int count = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(prefix);
                if (count is < 1 or > PageProtocol.MaxHeaderBytes) return 3;
                byte[] json = new byte[count]; input.ReadExactly(json);
                var request = JsonSerializer.Deserialize<PageRequest>(json)!;
                if (Path.GetFileNameWithoutExtension(request.FilePath) == "00009906")
                {
                    string fixtureRoot = Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT")!;
                    File.WriteAllText(Path.Combine(fixtureRoot, "snapshot-wire.txt"), request.FilePath);
                    using var output = Console.OpenStandardOutput();
                    byte[] header = JsonSerializer.SerializeToUtf8Bytes(new PageReply(3, 1, 1, 4, null, 0));
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(prefix, header.Length);
                    output.Write(prefix); output.Write(header); output.Write(new byte[] { 0, 0, 0, 255 }); output.Flush();
                    return input.ReadByte(); // Deliberately does not acknowledge source snapshots, like an older worker.
                }
                if (request.Snapshot is not null && Environment.GetEnvironmentVariable("DOCVIEW_FIXTURE_MARKER_ROOT") is { } markerRoot)
                    request = request with { FilePath = Path.Combine(markerRoot, "0000", Path.GetFileName(request.FilePath)) };
                if (Path.GetFileNameWithoutExtension(request.FilePath) == "00009920")
                {
                    BackgroundDrainStub.Run(request);
                    continue;
                }
                if (Path.GetFileNameWithoutExtension(request.FilePath) is "00009901" or "00009902")
                {
                    int code = PreviewRecoveryStub.Run(request);
                    if (code != 0 || args[0] != "--stdio") return code;
                    continue;
                }
                File.WriteAllText(request.FilePath + ".started", Environment.ProcessId.ToString());
                return input.ReadByte(); // Parent is waiting for a reply and must terminate this owned child.
            }
        }
        if (args is ["create", var directory]) { Console.WriteLine(JsonSerializer.Serialize(FixtureCorpus.Create(directory))); return 0; }
        if (args is ["create-stress", var stressDirectory]) { Console.WriteLine(JsonSerializer.Serialize(StressCorpus.Create(stressDirectory))); return 0; }
        if (args is ["measure-worker", var executable, var archive, var imageId, var report])
        { await WorkerMeasurement.RunAsync(executable, archive, int.Parse(imageId), report); return 0; }
        if (args is ["measure-viewer", var viewerExecutable, var viewerArchive, var viewerImageId, var viewerReport])
        { await ViewerMeasurement.RunAsync(viewerExecutable, viewerArchive, int.Parse(viewerImageId), viewerReport); return 0; }
        if (args is [var mode, var file] && mode is "measure" or "measure-full")
        {
            using var decoder = new PageDecoder(); var rows = new List<object>();
            for (int i = 0; i < 4; i++)
            {
                var watch = Stopwatch.StartNew(); long before = GC.GetTotalAllocatedBytes(true);
                var frame = mode == "measure-full" ? RasterBaseline.Render(file) : decoder.Render(new PageRequest(file, 0, 1600, 1600));
                long elapsed = watch.ElapsedMilliseconds, allocated = GC.GetTotalAllocatedBytes(true) - before;
                rows.Add(new
                {
                    Iteration = i,
                    ElapsedMs = elapsed,
                    AllocatedBytes = allocated,
                    frame.Width,
                    frame.Height,
                    frame.PageCount,
                    PixelSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame.Pixels))
                });
            }
            Console.WriteLine(JsonSerializer.Serialize(new { Rows = rows, PeakWorkingSet = Process.GetCurrentProcess().PeakWorkingSet64 })); return 0;
        }
        return 2;
    }
}
