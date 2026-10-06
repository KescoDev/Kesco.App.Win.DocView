using System.Diagnostics;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Xunit.Abstractions;

namespace DocView.Tests.DocumentOutput;

/// <summary>Reproducible private synthetic streaming measurements; not codec/SQL/UNC or production UI parity.</summary>
[Collection("Performance measurements")]
public sealed class OutputPerformanceTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Performance")]
    public async Task Streaming32MiB512MiBAnd1GiBAreReopenedWithoutAFileSizedMemoryBuffer()
    {
        foreach (var size in new[] { 32L * 1024 * 1024, 512L * 1024 * 1024, 1024L * 1024 * 1024 })
        {
            await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item, size);
            var maxStage = 0L; var maxLeases = 0;
            await using var publisher = new LocalDiskOutputPublisher(faultHook: (step, _, _) => ValueTask.CompletedTask);
            await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
            await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts(), TimeSpan.FromMinutes(3));
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using var process = Process.GetCurrentProcess(); process.Refresh();
            var baselineManaged = GC.GetTotalMemory(false); var baselineWorking = process.WorkingSet64; var baselinePrivate = process.PrivateMemorySize64;
            var managedPeak = baselineManaged; var workingPeak = baselineWorking; var privatePeak = baselinePrivate;
            var allocatedBefore = GC.GetTotalAllocatedBytes(true);
            using var sampling = new CancellationTokenSource(); using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            void Sample()
            {
                process.Refresh(); managedPeak = Math.Max(managedPeak, GC.GetTotalMemory(false));
                workingPeak = Math.Max(workingPeak, process.WorkingSet64); privatePeak = Math.Max(privatePeak, process.PrivateMemorySize64);
                var counters = publisher.Counters; maxStage = Math.Max(maxStage, counters.ReservedStagingBytes); maxLeases = Math.Max(maxLeases, counters.ActiveLeases);
            }
            async Task MonitorAsync()
            {
                try { while (true) { Sample(); await Task.Delay(25, sampling.Token); } }
                catch (OperationCanceledException) when (sampling.IsCancellationRequested) { }
            }
            var monitor = MonitorAsync(); var clock = Stopwatch.StartNew(); DiskOutputBatchResult result;
            var execution = owner.ExecuteAsync(files.Request(registration.Destination, item), deadline.Token);
            try { result = await execution; clock.Stop(); }
            finally { sampling.Cancel(); await monitor; Sample(); await execution; }
            var allocated = GC.GetTotalAllocatedBytes(true) - allocatedBefore;
            var file = Assert.Single(result.PublishedFiles);
            var verifyClock = Stopwatch.StartNew();
            Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[item.CapturedFacts.ItemId].Path), await FilesystemFixture.HashAsync(files.PublishedPath(file)));
            verifyClock.Stop(); files.AssertClean(publisher);
            output.WriteLine(JsonSerializer.Serialize(new
            {
                Scenario = "stream-reopen",
                SizeMiB = size / (1024 * 1024),
                BufferBytes = 65536,
                OS = Environment.OSVersion.VersionString,
                Filesystem = new DriveInfo(Path.GetPathRoot(files.Target)!).DriveFormat,
                Runtime = Environment.Version.ToString(),
                Release = true,
                ElapsedMs = clock.Elapsed.TotalMilliseconds,
                MiBPerSecond = size / (1024d * 1024) / clock.Elapsed.TotalSeconds,
                VerifyMs = verifyClock.Elapsed.TotalMilliseconds,
                AllocatedBytes = allocated,
                BaselineManaged = baselineManaged,
                PeakManaged = managedPeak,
                ManagedDelta = managedPeak - baselineManaged,
                BaselineWorking = baselineWorking,
                PeakWorking = workingPeak,
                LifetimePeakWorking = process.PeakWorkingSet64,
                BaselinePrivate = baselinePrivate,
                PeakPrivate = privatePeak,
                MaxLeases = maxLeases,
                MaxReservedStageBytes = maxStage
            }));
            // Broad bounds demonstrate no 512MiB/1GiB buffer, without a flaky absolute throughput threshold.
            Assert.InRange(maxLeases, 0, 1); Assert.InRange(maxStage, 0, size);
            if (size >= 512L * 1024 * 1024) { Assert.True(managedPeak - baselineManaged < 64L * 1024 * 1024); Assert.True(allocated < size / 4); }
        }
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task MeasuredCancellationCleanupAndConcurrentCollisionRemainBounded()
    {
        await using var files = new FilesystemFixture(); var item = OutputFixtures.Local(); await files.AddAsync(item, 512L * 1024 * 1024);
        using var caller = new CancellationTokenSource(); var cancelledAt = 0L;
        await using (var publisher = new LocalDiskOutputPublisher(faultHook: (step, context, _) =>
        {
            if (step == LocalDiskOutputStep.CopyChunk && context.BytesCopied >= 1024 * 1024)
            { cancelledAt = Stopwatch.GetTimestamp(); caller.Cancel(); }
            return ValueTask.CompletedTask;
        }))
        {
            await using var registration = await publisher.RegisterDestinationAsync(files.Target, true);
            await using var owner = new DiskOutputWorkflow(files, publisher, new FakeFacts());
            var result = await owner.ExecuteAsync(files.Request(registration.Destination, item), caller.Token);
            Assert.Equal(DiskOutputStatus.Cancelled, result.Items[0].Publication.Status); files.AssertClean(publisher);
            output.WriteLine(JsonSerializer.Serialize(new
            {
                Scenario = "cancel-cleanup",
                FixtureMiB = 512,
                CopiedBytes = 1024 * 1024,
                CancelToCleanupMs = Stopwatch.GetElapsedTime(cancelledAt).TotalMilliseconds,
                FinalFiles = Directory.EnumerateFiles(files.Target).Count(),
                Counters = publisher.Counters
            }));
        }
        var items = new[] { OutputFixtures.Local(), OutputFixtures.Local() }; foreach (var current in items) await files.AddAsync(current, 32L * 1024 * 1024, (byte)(current == items[0] ? 17 : 23));
        var ready = OutputFixtures.Signal(); var arrived = 0;
        await using var concurrent = new LocalDiskOutputPublisher(faultHook: async (step, context, token) =>
        {
            if (step == LocalDiskOutputStep.BeforeCommit && context.Probe == 0)
            { if (Interlocked.Increment(ref arrived) == 2) ready.TrySetResult(); await ready.Task.WaitAsync(token); }
        });
        await using var destination = await concurrent.RegisterDestinationAsync(files.Target, true);
        var facts = new[] { new FakeFacts(), new FakeFacts() }; var owners = facts.Select(current => new DiskOutputWorkflow(files, concurrent, current)).ToArray();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var clock = Stopwatch.StartNew();
        var jobs = owners.Select((owner, index) => owner.ExecuteAsync(files.Request(destination.Destination, items[index]), deadline.Token)).ToArray();
        try
        {
            var results = await Task.WhenAll(jobs); clock.Stop();
            var receipts = results.Select(current => Assert.Single(current.PublishedFiles)).ToArray();
            Assert.Equal(2, receipts.Select(file => file.LogicalFileName).Distinct().Count()); Assert.True(facts.Sum(current => current.Calls) >= 3);
            foreach (var receipt in receipts) Assert.Equal(await FilesystemFixture.HashAsync(files.Sources[receipt.ItemId].Path), await FilesystemFixture.HashAsync(files.PublishedPath(receipt)));
            files.AssertClean(concurrent);
            output.WriteLine(JsonSerializer.Serialize(new
            {
                Scenario = "concurrent-collision",
                Writers = 2,
                TotalMiB = 64,
                ElapsedMs = clock.Elapsed.TotalMilliseconds,
                MiBPerSecond = 64 / clock.Elapsed.TotalSeconds,
                FinalGuardReads = facts.Sum(current => current.Calls),
                Counters = concurrent.Counters
            }));
        }
        finally { deadline.Cancel(); ready.TrySetResult(); await Task.WhenAll(jobs); foreach (var owner in owners) await owner.DisposeAsync(); }
    }
}
