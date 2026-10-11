using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;

namespace DocView.Tests.Imaging.TiffBackends;

[Collection("Decoder processes")]
public sealed class TiffBackendWorkerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-Tiff-Worker-" + Guid.NewGuid().ToString("N"));
    private static string Worker => Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
    private static string Expected => typeof(TiffBackendWorkerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "DocViewTiffBackend").Value!;
    public TiffBackendWorkerTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public async Task ActualWorkerIdentityMatchesCompilationAndNativeAbi()
    {
        var (identity, code) = await Invoke<TiffBackendIdentity>(Worker, "--tiff-backend-v1-stdio", null);
        Assert.Equal(0, code); Assert.Equal(Expected, identity.Backend); Assert.False(identity.BigTiff);
        Assert.NotEmpty(identity.LibraryVersion); Assert.Contains("LZW", identity.AvailableCodecs);
        Assert.Contains("CCITT-G4", identity.AvailableCodecs); Assert.Contains("JPEG", identity.AvailableCodecs);
        if (Expected == "Native") { Assert.Equal(1, identity.NativeAbi); Assert.Contains("4.7.2", identity.LibraryVersion); }
        else Assert.Null(identity.NativeAbi);
    }

    [Fact]
    public async Task ActualRenderCarriesSymmetricBoundedCorrelatedMeasurements()
    {
        string path = Path.Combine(root, "synthetic.tif"); FixtureCorpus.WriteTiff(path, 384, 288, 2, tiled: true);
        var (reply, code) = await Invoke<PageReply>(Worker, "--render-once-stdio", new PageRequest(path, 1, 128, 128));
        Assert.Equal(0, code); Assert.Null(reply.Error); Assert.Equal(2, reply.PageCount);
        var trace = Assert.IsType<TiffRequestDiagnostics>(reply.TiffDiagnostics);
        Assert.Equal(1, trace.Version); Assert.Equal(Expected, trace.Identity.Backend);
        Assert.True(Guid.TryParseExact(trace.OperationId, "N", out _)); Assert.True(trace.Frequency > 0);
        Assert.Equal(new RenderSourceGeometry(384, 288, "Pixels", 1, 0), reply.SourceGeometry);
        Assert.False(trace.NestedDurationsAdditive);
        foreach (string stage in new[] { "MetadataDirectory", "ReadDecodeCombined", "TransformResampleWithDecode", "WorkerTotal" })
            Assert.Contains(trace.Stages, measured => measured.Stage == stage && measured.StartTick > 0 && measured.DurationTicks > 0);
        Assert.Contains("Encode", trace.Missing);
    }

    [Theory]
    [InlineData("truncated")][InlineData("cyclic")][InlineData("oversized")][InlineData("bigtiff")]
    [InlineData("strip-budget")]
    public async Task MalformedFilesHaveFiniteFailureAndPreserveBytes(string kind)
    {
        string path = Path.Combine(root, "malformed.tif");
        if (kind == "truncated") File.WriteAllBytes(path, [73,73,42,0,255]);
        else if (kind == "bigtiff") File.WriteAllBytes(path, [73,73,43,0,8,0,0,0,0,0,0,0,0,0,0,0]);
        else
        {
            FixtureCorpus.WriteTiff(path, 64, 96, 1);
            byte[] bytes = File.ReadAllBytes(path); int ifd = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
            int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ifd));
            if (kind == "cyclic") BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(ifd + 2 + count * 12), (uint)ifd);
            else for (int index = 0; index < count; index++)
            {
                int tag = ifd + 2 + index * 12;
                int tagId = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(tag));
                // The budget fixture must declare a genuinely oversized decoded strip;
                // a bogus compressed byte count alone can be repaired by LibTiff.NET.
                if (kind == "strip-budget" && tagId is 256 or 257 or 278 or 279)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(tag + 2), 4);
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(tag + 8), tagId switch { 256 => 128u, 257 or 278 => 200000u, _ => 64 * 1024 * 1024 + 1u });
                }
                else if (kind == "oversized" && tagId == 256)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(tag + 2), 4);
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(tag + 8), 200001);
                }
            }
            File.WriteAllBytes(path, bytes);
        }
        byte[] original = File.ReadAllBytes(path);
        var (reply, code) = await Invoke<PageReply>(Worker, "--render-once-stdio", new PageRequest(path, 0, 128, 128));
        Assert.NotEqual(0, code); Assert.NotNull(reply.Error); Assert.Equal(0, reply.ByteCount);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task MissingOrWrongArchitectureNativeDllNeverFallsBack(bool wrongArchitecture)
    {
        string copy = Path.Combine(root, "private-worker"); Directory.CreateDirectory(copy);
        string sourceDirectory = Path.GetDirectoryName(Worker)!;
        foreach (string path in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(sourceDirectory, path);
            if (relative == "DocView.Tiff.Native.dll") continue;
            string destination = Path.Combine(copy, relative); Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(path, destination);
        }
        if (Expected == "Native" && wrongArchitecture)
        {
            byte[] dll = File.ReadAllBytes(Path.Combine(sourceDirectory, "DocView.Tiff.Native.dll"));
            int pe = BinaryPrimitives.ReadInt32LittleEndian(dll.AsSpan(0x3c));
            BinaryPrimitives.WriteUInt16LittleEndian(dll.AsSpan(pe + 4), 0x14c);
            File.WriteAllBytes(Path.Combine(copy, "DocView.Tiff.Native.dll"), dll);
        }
        string input = Path.Combine(root, "source.tif"); FixtureCorpus.WriteTiff(input, 64, 96, 1);
        var (reply, code) = await Invoke<PageReply>(Path.Combine(copy, "DocView.Imaging.Worker.exe"), "--render-once-stdio", new PageRequest(input, 0, 64, 96));
        if (Expected == "Native") { Assert.Equal(4, code); Assert.Equal("DecodeFailed", reply.Error); Assert.Equal(0, reply.ByteCount); }
        else { Assert.Equal(0, code); Assert.Null(reply.Error); Assert.Equal("Managed", reply.TiffDiagnostics!.Identity.Backend); }
        string dependencies = File.ReadAllText(Path.Combine(sourceDirectory, "DocView.Imaging.Worker.deps.json"));
        if (Expected == "Native") Assert.DoesNotContain("BitMiracle", dependencies);
        else Assert.Contains("BitMiracle", dependencies);
    }

    [Fact]
    public async Task ActualPersistentWorkerDrainsReadHandlesAndCanBeTerminatedAtDeadline()
    {
        string path = Path.Combine(root, "persistent.tif"); FixtureCorpus.WriteTiff(path, 384, 288, 2, tiled: true);
        using var process = new Process { StartInfo = new(Worker, "--stdio") { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        Assert.True(process.Start()); long started = process.StartTime.ToUniversalTime().Ticks;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var errors = process.StandardError.ReadToEndAsync();
        int handles = 0;
        try
        {
            for (int i = 0; i < 5; i++)
            {
                byte[] request = JsonSerializer.SerializeToUtf8Bytes(new PageRequest(path, i % 2, 128, 128));
                byte[] prefix = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(prefix, request.Length);
                await process.StandardInput.BaseStream.WriteAsync(prefix, deadline.Token);
                await process.StandardInput.BaseStream.WriteAsync(request, deadline.Token);
                await process.StandardInput.BaseStream.FlushAsync(deadline.Token);
                await process.StandardOutput.BaseStream.ReadExactlyAsync(prefix, deadline.Token);
                int length = BinaryPrimitives.ReadInt32LittleEndian(prefix); Assert.InRange(length, 1, PageProtocol.MaxHeaderBytes);
                byte[] response = new byte[length]; await process.StandardOutput.BaseStream.ReadExactlyAsync(response, deadline.Token);
                var reply = JsonSerializer.Deserialize<PageReply>(response)!; Assert.Null(reply.Error);
                Assert.Equal(Expected, reply.TiffDiagnostics!.Identity.Backend);
                byte[] pixels = new byte[reply.ByteCount]; await process.StandardOutput.BaseStream.ReadExactlyAsync(pixels, deadline.Token);
                process.Refresh(); if (i == 1) handles = process.HandleCount;
            }
            process.Refresh(); Assert.True(process.HandleCount <= handles + 4);
            bool nativeLoaded = process.Modules.Cast<ProcessModule>().Any(module => module.ModuleName == "DocView.Tiff.Native.dll");
            Assert.Equal(Expected == "Native", nativeLoaded);
            using (var exclusive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.True(exclusive.Length > 0);
            // Deliberately incomplete binary request after real codec work exercises finite
            // owned-worker termination. It does not claim preempting an in-process C call.
            byte[] incomplete = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(incomplete, 128);
            await process.StandardInput.BaseStream.WriteAsync(incomplete, deadline.Token);
            await process.StandardInput.BaseStream.FlushAsync(deadline.Token);
            using var stalledDeadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await process.StandardOutput.BaseStream.ReadExactlyAsync(new byte[4], stalledDeadline.Token));
            Assert.False(process.HasExited);
            Assert.Equal(started, process.StartTime.ToUniversalTime().Ticks);
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(deadline.Token);
            _ = await errors;
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited && process.StartTime.ToUniversalTime().Ticks == started)
            { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }

    private static async Task<(T Reply, int ExitCode)> Invoke<T>(string worker, string argument, object? request)
    {
        using var process = new Process { StartInfo = new(worker, argument) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        Assert.True(process.Start());
        long started = process.StartTime.ToUniversalTime().Ticks;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var errors = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            var input = process.StandardInput.BaseStream;
            if (request is not null)
            {
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(request); byte[] prefix = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
                await input.WriteAsync(prefix, deadline.Token); await input.WriteAsync(json, deadline.Token); await input.FlushAsync(deadline.Token);
            }
            process.StandardInput.Close();
            var output = process.StandardOutput.BaseStream; byte[] header = new byte[4]; await output.ReadExactlyAsync(header, deadline.Token);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header); Assert.InRange(length, 1, PageProtocol.MaxHeaderBytes);
            byte[] response = new byte[length]; await output.ReadExactlyAsync(response, deadline.Token);
            var result = JsonSerializer.Deserialize<T>(response)!;
            if (result is PageReply page && page.ByteCount > 0)
            {
                Assert.InRange(page.ByteCount, 1, PageProtocol.MaxPixels * 4);
                byte[] pixels = new byte[page.ByteCount]; await output.ReadExactlyAsync(pixels, deadline.Token);
            }
            await process.WaitForExitAsync(deadline.Token); _ = await errors;
            return (result, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited && process.StartTime.ToUniversalTime().Ticks == started)
            { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }
}
