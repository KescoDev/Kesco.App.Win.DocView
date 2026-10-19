using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Imaging;
using DocView.ImagingFixtures;
using Xunit.Abstractions;

namespace DocView.Tests.Imaging.TiffBackends;

[Collection("Decoder processes")]
public sealed class TiffBackendLifetimeTests(ITestOutputHelper output)
{
    [Fact]
    public void RepeatedReadSessionsDrainHandlesAndMeasureDiagnosticCost()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-Tiff-Lifetime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "read-only.tif"); FixtureCorpus.WriteTiff(source, 384, 288, 2, tiled: true);
            using var decoder = new PageDecoder();
            using var process = Process.GetCurrentProcess();
            for (int i = 0; i < 2; i++) { using var warm = TiffDiagnostics.BeginRequest(); _ = decoder.Render(new(source, 1, 128, 128)); _ = warm.Snapshot(); }
            process.Refresh(); int before = process.HandleCount;
            var samples = new List<object>();
            for (int i = 0; i < 5; i++)
            {
                // Alternate order to expose warm-cache/order effects. This small regression
                // reports raw pairs, not an application benchmark or a speed acceptance.
                foreach (bool enabled in i % 2 == 0 ? new[] { false, true } : new[] { true, false })
                {
                    long allocation = GC.GetAllocatedBytesForCurrentThread(), started = Stopwatch.GetTimestamp();
                    using var scope = enabled ? TiffDiagnostics.BeginRequest() : null;
                    var frame = decoder.Render(new(source, 1, 128, 128));
                    if (enabled) Assert.NotEmpty(scope!.Snapshot().Stages);
                    samples.Add(new { Pair = i, Diagnostics = enabled, Ticks = Stopwatch.GetTimestamp() - started,
                        AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocation, frame.Width, frame.Height });
                }
            }
            process.Refresh(); int after = process.HandleCount;
            output.WriteLine(JsonSerializer.Serialize(new { SchemaVersion = 1, Backend = typeof(TiffBackendLifetimeTests).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "DocViewTiffBackend").Value,
                Frequency = Stopwatch.Frequency, HandlesBefore = before, HandlesAfter = after,
                Samples = samples, Scope = "Small warmed codec regression; no GUI/performance winner claim" }));
            Assert.True(after <= before + 4, $"Read session handle growth: {before} -> {after}");
            using var exclusive = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.True(exclusive.Length > 0);
        }
        finally { Directory.Delete(root, true); }
    }
}
