using System.Diagnostics;
using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class SnapshotPageRange63Tests
{
    [Theory]
    [InlineData("PDF")]
    [InlineData("TIF")]
    public async Task SnapshotReportsActualPageCountBeforeRejectingSavedPageOutsideActualRange(string format)
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-PageRange-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "document." + format.ToLowerInvariant());
            if (format == "PDF") FixtureCorpus.WritePdf(path);
            else FixtureCorpus.WriteTiff(path, 80, 120, 3);
            var request = new PageRequest(path, 5, 100, 100, ExpectedFormat: format, ExpectedPages: 7);
            using var decoder = new PageDecoder();
            // Private/output callers do not receive archive metadata recovery semantics.
            Assert.Throws<ArgumentOutOfRangeException>(() => decoder.Render(request));
            var budget = new SourceSnapshotBudget(new());
            using var snapshot = await SourceSnapshot.LoadFromWorkerAsync(Guid.NewGuid(), [path], budget,
                Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), default);
            using var process = Process.GetCurrentProcess();
            var mismatch = Assert.Throws<FileMetadataMismatchException>(() => decoder.Render(request with
            { Snapshot = snapshot.DuplicateInto(process) }));
            Assert.Equal("SourceMetadata", mismatch.Diagnostic!.Stage);
            Assert.Equal("PageCountMismatch", mismatch.Diagnostic.Reason);
            Assert.Equal(7, mismatch.Diagnostic.Expected);
            Assert.Equal(3, mismatch.Diagnostic.Actual);
            // Once count is corrected, the same invalid index is still refused. The
            // presentation owner must issue a new request for an actual physical page.
            Assert.Throws<ArgumentOutOfRangeException>(() => decoder.Render(request with
            { ExpectedPages = 3, Snapshot = snapshot.DuplicateInto(process) }));
            var last = decoder.Render(request with
            { ExpectedPages = 3, PageIndex = 2, Snapshot = snapshot.DuplicateInto(process) });
            Assert.Equal(3, last.PageCount);
            Assert.Equal(2, last.SourceGeometry!.PageIndex);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            start.ArgumentList.Add("--stdio");
            using var worker = Process.Start(start)!;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                async Task<PageReply> Send(int expectedPages)
                {
                    byte[] json = JsonSerializer.SerializeToUtf8Bytes(request with
                    { ExpectedPages = expectedPages, Snapshot = snapshot.DuplicateInto(worker) });
                    byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
                    await worker.StandardInput.BaseStream.WriteAsync(prefix, deadline.Token);
                    await worker.StandardInput.BaseStream.WriteAsync(json, deadline.Token);
                    await worker.StandardInput.BaseStream.FlushAsync(deadline.Token);
                    await worker.StandardOutput.BaseStream.ReadExactlyAsync(prefix, deadline.Token);
                    int size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
                    Assert.InRange(size, 1, PageProtocol.MaxHeaderBytes);
                    json = new byte[size];
                    await worker.StandardOutput.BaseStream.ReadExactlyAsync(json, deadline.Token);
                    return JsonSerializer.Deserialize<PageReply>(json)!;
                }
                var mismatchReply = await Send(7);
                Assert.Equal("IntegrityViolation", mismatchReply.Error);
                Assert.Equal("PageCountMismatch", mismatchReply.Failure!.Reason);
                Assert.Equal(3, mismatchReply.Failure.Actual);
                Assert.Equal(snapshot.Generation, mismatchReply.SourceGeneration);
                var rangeReply = await Send(3);
                Assert.Equal("PageRange", rangeReply.Error);
                Assert.Equal(0, rangeReply.ByteCount);
            }
            finally
            {
                worker.StandardInput.Close();
                try { await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
                catch (TimeoutException) { worker.Kill(entireProcessTree: true); await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
            }
            Assert.Equal(1, budget.SourceOpenCount);
        }
        finally { Directory.Delete(directory, true); }
    }
}
