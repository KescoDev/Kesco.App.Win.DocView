using System.Diagnostics;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;

namespace DocView.Tests.Imaging.TiffBackends;

public sealed class TiffBackendIntervalTests
{
    [Fact]
    public void CaptureIsOptInAndNeverClaimsWholeActionCoverage()
    {
        _ = TiffDiagnostics.Identity();
        using (var disabled = TiffDiagnostics.BeginRequest(false)) Assert.Null(disabled.Snapshot().LibraryCalls);
        using var enabled = TiffDiagnostics.BeginRequest(true);
        var capture = Assert.IsType<TiffLibraryCapture>(enabled.Snapshot().LibraryCalls);
        Assert.Empty(capture.Intervals); Assert.Equal(0, capture.Calls); Assert.True(capture.Complete);
        Assert.Contains("NotWholeAction", capture.Scope);
    }

    [Fact]
    public void ActualCallsHaveMonotonicIntervalsAndBoundedLossIsExplicit()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-Tiff-Intervals-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "small.tif"); FixtureCorpus.WriteTiff(source, 384, 288, 2, tiled: true);
            _ = TiffDiagnostics.Identity();
            long before = Stopwatch.GetTimestamp();
            using var capture = TiffDiagnostics.BeginRequest(true);
            using var decoder = new PageDecoder();
            PageFrame? frame = null;
            for (int i = 0; i < 5; i++) frame = decoder.Render(new(source, 1, 128, 128));
            var snapshot = capture.Snapshot(); long after = Stopwatch.GetTimestamp();
            var calls = Assert.IsType<TiffLibraryCapture>(snapshot.LibraryCalls);
            // The event-count cap is 32; the independent 4096-byte diagnostic budget may trim more.
            Assert.InRange(calls.Intervals.Length, 1, 32); Assert.True(calls.DroppedEvents > 0); Assert.False(calls.Complete);
            Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(snapshot).Length, 1, 4096);
            Assert.Equal(calls.Calls, calls.Intervals.Length + calls.DroppedEvents);
            Assert.Equal(Stopwatch.Frequency, snapshot.Frequency);
            var union = Assert.Single(snapshot.Stages, stage => stage.Stage == "SelectedLibraryApiUnion");
            Assert.Equal(calls.Calls, union.Calls);
            Assert.Equal("UnionSelectedApiIncludingIoCallbacksUntilSnapshot", union.Aggregation);
            Assert.InRange(union.StartTick, before, after);
            Assert.InRange(union.DurationTicks, calls.Intervals.Max(span => span.DurationTicks), after - union.StartTick);
            Assert.DoesNotContain("SelectedLibraryApiUnionActiveCall", snapshot.Missing);
            foreach (var span in calls.Intervals)
            {
                Assert.InRange(span.StartTick, before, after); Assert.InRange(span.DurationTicks, 0, after - span.StartTick);
                Assert.Equal("Returned", span.Outcome);
            }
            var reply = new PageReply(frame!.PageCount, frame.Width, frame.Height, frame.Pixels.Length, null,
                frame.DecodeMilliseconds, TiffDiagnostics: snapshot) { SourceGeometry = frame.SourceGeometry, StampView = frame.StampView };
            Assert.True(JsonSerializer.SerializeToUtf8Bytes(reply).Length < PageProtocol.MaxHeaderBytes);
            using var exclusive = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.True(exclusive.Length > 0);
        }
        finally { Directory.Delete(root, true); }
    }
}
