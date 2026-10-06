using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization;
using DocView.Infrastructure;
using SkiaSharp;
using Xunit.Abstractions;

namespace DocView.Tests;

public sealed class SkiaPreviewRendererTests(ITestOutputHelper output)
{
    private static byte[] Pixels() => [1, 2, 3, 255, 31, 41, 51, 255, 71, 81, 91, 255, 121, 131, 141, 255];

    [Fact]
    public void MissingDeviceIsProbedOnceAndNeverMutatesBorrowedPixels()
    {
        int calls = 0; using var renderer = new SkiaPreviewRenderer(() => { calls++; return null; });
        byte[] pixels = Pixels(), before = pixels.ToArray();
        for (int i = 0; i < 3; i++)
        {
            renderer.BeginRequest();
            Assert.False(renderer.TryTransform(pixels, 2, 2, 1, 1, false, false, out var frame));
            Assert.Null(frame); Assert.Equal(PreviewAccelerationOutcome.CpuUnavailable, renderer.Outcome);
        }
        Assert.Equal(1, calls); Assert.Equal(before, pixels);
    }

    [Fact]
    public void DisabledModeDoesNotTouchTheGraphicsDriver()
    {
        using var renderer = new SkiaPreviewRenderer(() => throw new Xunit.Sdk.XunitException("Factory must not run"), enabled: false);
        Assert.False(renderer.TryTransform(Pixels(), 2, 2, 8, 3, true, true, out var frame));
        Assert.Null(frame); Assert.Equal(PreviewAccelerationOutcome.CpuDisabled, renderer.Outcome);
    }

    [Fact]
    public void FailedContextBindingReleasesPlatformResourcesAndLatchesCpu()
    {
        var context = new UnavailableContext(); int calls = 0;
        using var renderer = new SkiaPreviewRenderer(() => { calls++; return context; });
        Assert.False(renderer.TryTransform(Pixels(), 2, 2, 1, 1, false, false, out _));
        Assert.True(context.Disposed);
        Assert.False(renderer.TryTransform(Pixels(), 2, 2, 1, 2, false, false, out _));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void InvalidInputIsRejectedBeforeDriverInitialization()
    {
        int calls = 0; using var renderer = new SkiaPreviewRenderer(() => { calls++; return null; });
        Assert.Throws<ArgumentException>(() => renderer.TryTransform(Pixels(), 4097, 2, 1, 1, false, false, out _));
        Assert.Throws<ArgumentException>(() => renderer.TryTransform(Pixels(), 2, 2, 0, 1, false, false, out _));
        Assert.Throws<ArgumentException>(() => renderer.TryTransform(Pixels(), 2, 2, 1, 4, false, false, out _));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void RendererRejectsCrossThreadUseAndUseAfterDisposal()
    {
        var renderer = new SkiaPreviewRenderer(() => null); Exception? captured = null;
        var thread = new Thread(() => captured = Record.Exception(renderer.BeginRequest)); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5))); Assert.IsType<InvalidOperationException>(captured);
        renderer.Dispose(); renderer.Dispose(); Assert.Throws<ObjectDisposedException>(renderer.BeginRequest);
    }

    [Fact]
    public async Task RasterFallbackPreservesCpuPixelsAndSourceForEveryUserRotation()
    {
        string path = Path.Combine(Path.GetTempPath(), "docview-gpu-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using (var bitmap = new SKBitmap(17, 11))
            {
                for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++)
                    bitmap.SetPixel(x, y, new SKColor((byte)(x * 13), (byte)(y * 23), 73, (byte)(x % 2 == 0 ? 128 : 255)));
                using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100); using var file = File.Create(path); bytes.SaveTo(file);
            }
            byte[] hash = SHA256.HashData(File.ReadAllBytes(path)); int probes = 0;
            using var renderer = new SkiaPreviewRenderer(() => { probes++; throw new InvalidOperationException("Synthetic context failure"); });
            var cpu = new SkiaRasterPageDecoder(); var optionalGpu = new SkiaRasterPageDecoder(renderer);
            for (int turns = 0; turns < 4; turns++) foreach (bool flip in new[] { false, true })
            {
                var request = new PageRequest(path, 0, 23, 19, turns, Region: new(1, 2, 13, 7, flip, !flip));
                var expected = cpu.Render(request); var actual = optionalGpu.Render(request);
                Assert.Equal(expected.Width, actual.Width); Assert.Equal(expected.Height, actual.Height); Assert.Equal(expected.Pixels, actual.Pixels);
            }
            Assert.Equal(1, probes); Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
        }
        finally { await DeleteOwnedFixtureAsync(path); }
    }

    /// <summary>Bounds cleanup of a unique test image when Windows temporarily refuses deletion with sharing violation.</summary>
    /// <remarks>All codec/renderer scopes finish before cleanup. Only HRESULT 0x80070020 is retried;
    /// permission errors and persistent locks still fail the test. Attempts are reported, never silently ignored.</remarks>
    private async Task DeleteOwnedFixtureAsync(string path)
    {
        var deadline = Stopwatch.StartNew();
        int retries = 0;
        while (true)
        {
            try { File.Delete(path); break; }
            catch (IOException error) when (error.HResult == unchecked((int)0x80070020) && deadline.Elapsed < TimeSpan.FromSeconds(5))
            {
                retries++;
                await Task.Delay(100);
            }
        }
        if (retries > 0) output.WriteLine("Owned PNG cleanup sharing-violation retries: {0}; elapsed milliseconds: {1}", retries, deadline.ElapsedMilliseconds);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task RealHardwareProbeIsIsolatedAndEitherMatchesAllPermutationsOrReportsCpu()
    {
        using var process = new Process
        {
            StartInfo = new(Path.Combine(AppContext.BaseDirectory, "Stub", "DocView.ImagingFixtures.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }
        };
        process.StartInfo.ArgumentList.Add("probe-gpu"); Assert.True(process.Start()); using var job = new DecoderJob(process);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            string report = await process.StandardOutput.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token); Assert.Equal(0, process.ExitCode);
            using var json = JsonDocument.Parse(report); string outcome = json.RootElement.GetProperty("Outcome").GetString()!;
            int cases = json.RootElement.GetProperty("Cases").GetInt32();
            if (outcome == "Gpu") Assert.Equal(128, cases);
            else { Assert.Equal("CpuUnavailable", outcome); Assert.Equal(0, cases); }
            output.WriteLine(report);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private sealed class UnavailableContext : ISkiaGpuContext
    {
        public bool Disposed { get; private set; }
        public GRContext Context => throw new Xunit.Sdk.XunitException("Failed binding must not access Skia");
        public bool MakeCurrent() => false;
        public void Dispose() => Disposed = true;
    }
}
