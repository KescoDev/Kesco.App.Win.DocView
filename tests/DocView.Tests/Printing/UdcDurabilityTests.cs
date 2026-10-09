using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Printing;

/// <summary>Real local DPAPI/filesystem boundaries; fake spooler only, never printer/profile changes.</summary>
public sealed class UdcDurabilityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(77)]
    public void NonceLookupRequiresExactCanonicalIntentAndOriginalTarget(int form)
    {
        Guid id = Guid.NewGuid(); string name = UdcPendingJob.CreateFileName(id, 42, form);
        Assert.True(UdcPendingJob.TryReadIntent(name, out var actual)); Assert.Equal(id, actual);
        Assert.False(UdcPendingJob.TryReadIntent("#42.tif", out _));
        Assert.False(UdcPendingJob.TryReadIntent(name.Replace("(", "(0", StringComparison.Ordinal), out _));
        Assert.False(UdcPendingJob.TryReadIntent(name.Replace(".tif", "(1).tif", StringComparison.Ordinal), out _));
        Assert.False(UdcPendingJob.TryReadIntent("#42(" + new string('9', 40) + ").tif", out _));
        var pending = new UdcPendingJob(id, 7, "queue", 42, 42, 99, form, name, DateTime.UtcNow);
        Assert.True(pending.IsValid());
        Assert.False((pending with { IntentId = Guid.NewGuid() }).IsValid());
        Assert.False((pending with { FileName = "#42" + (form == 0 ? "" : "#77") + ".tif" }).IsValid());
    }

    [Fact]
    public async Task CaptureAndObservedJobSurviveRestartWithProtectedMetadataAndIrreversibleReturn()
    {
        using var files = new Files(); var request = Request(); var target = Target(request);
        var store = new FileUdcJobStore(files.Root);
        var capture = await store.PrepareAsync(request, target, default);
        Assert.False(capture.DispatchStarted); Assert.Null(capture.JobId);
        await Assert.ThrowsAnyAsync<Exception>(() => store.AcquireReturnAsync(request.IntentId, 7, default));
        await store.MarkDispatchedAsync(capture, default);
        await store.ObserveJobAsync(request.IntentId, 7, 123, default);
        var restarted = new FileUdcJobStore(files.Root);
        var recovered = (await restarted.ReadAsync(request.IntentId, default))!;
        Assert.Equal(target, recovered.Target); Assert.Equal(123, recovered.Pending.JobId);
        string ciphertext = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(files.Root, request.IntentId.ToString("N") + ".udc")));
        Assert.DoesNotContain(request.Printer, ciphertext); Assert.DoesNotContain(target.CallbackExecutable, ciphertext);
        await Assert.ThrowsAnyAsync<Exception>(() => restarted.ObserveJobAsync(request.IntentId, 7, 124, default));
        await Assert.ThrowsAnyAsync<Exception>(() => restarted.ObserveJobAsync(request.IntentId, 8, 123, default));
        await using (var lease = await restarted.AcquireReturnAsync(request.IntentId, 7, default))
        {
            Assert.False(lease.Capture.ReturnStarted); await lease.MarkReturnStartedAsync(default);
            Assert.True(lease.Capture.ReturnStarted);
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => lease.MarkReturnStartedAsync(default));
        }
        await using var original = await new FileUdcJobStore(files.Root).AcquireReturnAsync(request.IntentId, 7, default);
        Assert.True(original.Capture.ReturnStarted); Assert.Equal(target, original.Capture.Target);
    }

    [Fact]
    public async Task MissingDispatchedAndConflictingCaptureCannotInventAJobOrAnotherDispatch()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root); var request = Request();
        var capture = await store.PrepareAsync(request, Target(request), default);
        await Assert.ThrowsAnyAsync<Exception>(() => store.ObserveJobAsync(request.IntentId, 7, 123, default));
        await Assert.ThrowsAnyAsync<Exception>(() => store.PrepareAsync(request with { Copies = 2 }, Target(request), default));
        await store.MarkDispatchedAsync(capture, default);
        await Assert.ThrowsAnyAsync<Exception>(() => store.MarkDispatchedAsync(capture, default));
        await Assert.ThrowsAnyAsync<Exception>(() => store.AcquireReturnAsync(request.IntentId, 7, default));
        Assert.Null((await store.ReadAsync(request.IntentId, default))!.JobId);
    }

    [Fact]
    public async Task DuplicateCallbackLockExcludesOnlySameIntentAndForeignActorCannotHoldIt()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root);
        var request = Request(); var other = Request();
        foreach (var item in new[] { request, other })
        {
            var capture = await store.PrepareAsync(item, Target(item), default);
            await store.MarkDispatchedAsync(capture, default); await store.ObserveJobAsync(item.IntentId, 7, 123, default);
        }
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => store.AcquireReturnAsync(request.IntentId, 8, default));
        await using var first = await store.AcquireReturnAsync(request.IntentId, 7, default);
        await Assert.ThrowsAsync<IOException>(() => new FileUdcJobStore(files.Root).AcquireReturnAsync(request.IntentId, 7, default));
        await using var independent = await store.AcquireReturnAsync(other.IntentId, 7, default);
        Assert.NotEqual(first.Capture.Target.IntentId, independent.Capture.Target.IntentId);
        await first.DisposeAsync(); await using var retry = await store.AcquireReturnAsync(request.IntentId, 7, default);
        Assert.False(retry.Capture.ReturnStarted);
    }

    [Fact]
    public async Task SubmissionUsesActualNewIntentAndRestartReconcileNeverSubmitsAgain()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root); var request = Request();
        var actual = request with { IntentId = Guid.NewGuid() }; var device = new Device(store);
        await using (var adapter = Wrapper(store, device))
        {
            var receipt = await adapter.SubmitAsync(new Prepared(actual), default);
            Assert.Equal(DeliveryState.Accepted, receipt.State); Assert.Equal("123", receipt.RemoteId);
            Assert.Null(await store.ReadAsync(request.IntentId, default));
            var capture = (await store.ReadAsync(actual.IntentId, default))!;
            Assert.Equal(actual.IntentId, capture.Target.IntentId); Assert.Equal(123, capture.Pending.JobId);
            Assert.Equal(DeliveryState.NotStarted, (await adapter.SubmitAsync(new Prepared(actual), default)).State);
            Assert.Equal(1, device.Submissions);
        }
        await using var restarted = Wrapper(new FileUdcJobStore(files.Root), device);
        Assert.Equal(DeliveryState.Accepted, (await restarted.ReconcileAsync(actual.IntentId, 7, default)).State);
        Assert.Equal(1, device.Submissions); Assert.Equal(1, device.Reconciliations);
        device.JobId = 124;
        Assert.Equal(DeliveryState.Unknown, (await restarted.ReconcileAsync(actual.IntentId, 7, default)).State);
        Assert.Equal(123, (await store.ReadAsync(actual.IntentId, default))!.Pending.JobId);
        Assert.False(await restarted.CancelAsync("124", default));
    }

    [Fact]
    public async Task LostSubmitRetainsOriginalCaptureAndOnlyReconcilesObservedJob()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root); var request = Request(); var device = new Device(store) { LoseSubmit = true };
        await using (var adapter = Wrapper(store, device))
            Assert.Equal(DeliveryState.Unknown, (await adapter.SubmitAsync(new Prepared(request), default)).State);
        Assert.True((await store.ReadAsync(request.IntentId, default))!.DispatchStarted);
        Assert.Null((await store.ReadAsync(request.IntentId, default))!.JobId);
        await using var restarted = Wrapper(new FileUdcJobStore(files.Root), device);
        Assert.Equal(DeliveryState.Accepted, (await restarted.ReconcileAsync(request.IntentId, 7, default)).State);
        Assert.Equal(1, device.Submissions); Assert.Equal(1, device.Reconciliations);
    }

    [Fact]
    public async Task WrongSelectionRefusesBeforeCreatingCaptureOrCallingDriver()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root); var request = Request(); var device = new Device(store);
        var item = request.Selection.Items.Single();
        var wrong = request with { Selection = request.Selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new ArchiveOutputSource(43, 99) } }] } };
        await using var adapter = Wrapper(store, device);
        Assert.Equal(DeliveryState.NotStarted, (await adapter.SubmitAsync(new Prepared(wrong), default)).State);
        Assert.Null(await store.ReadAsync(wrong.IntentId, default)); Assert.Equal(0, device.Submissions);
    }

    [Fact]
    public async Task RealCaptureSharingFailureRetainsOperationAndNumericCauseWithoutPrinterOrCallbackPath()
    {
        using var files = new Files(); var store = new FileUdcJobStore(files.Root); var request = Request(); var device = new Device(store);
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        using var blocker = new FileStream(Path.Combine(files.Root, request.IntentId.ToString("N") + ".lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        await using var adapter = new DurableUdcPrintAdapter(store, device, _ => device, 7, request.Printer, 42, 99,
            Path.Combine(Path.GetTempPath(), "DocView.exe"), logging.CreateLogger<DurableUdcPrintAdapter>());
        Assert.Equal(DeliveryState.NotStarted, (await adapter.SubmitAsync(new Prepared(request), default)).State);
        Assert.Equal(0, device.Submissions); await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("UdcJobFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(request.IntentId.ToString(), fields.GetProperty("OperationId").GetString());
        Assert.Equal("SharingViolation", fields.GetProperty("FileSharingIssue").GetString());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32()); Assert.Equal("Dispatch", fields.GetProperty("Step").GetString());
        Assert.DoesNotContain(files.Root, line, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(request.Printer, line);
        Assert.DoesNotContain("DocView.exe", line);
    }

    private static PrintRequest Request()
    {
        var request = PrintWorkflowTests.Request(); var item = request.Selection.Items.Single();
        return request with { Printer = "private-udc-queue", Selection = request.Selection with { Items = [item with { CapturedFacts = item.CapturedFacts with { Source = new ArchiveOutputSource(42, 99) } }] } };
    }
    private static UdcPrintCapture Target(PrintRequest request) => new(request.IntentId, 42, 99, request.Form?.FormId ?? 0, DateTime.UtcNow, Path.Combine(Path.GetTempPath(), "DocView.exe"));
    private static DurableUdcPrintAdapter Wrapper(FileUdcJobStore store, Device device) => new(store, device, _ => device, 7,
        "private-udc-queue", 42, 99, Path.Combine(Path.GetTempPath(), "DocView.exe"));
    private sealed class Prepared(PrintRequest request) : IPreparedPrint
    {
        public PrintRequest Request => request;
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
    private sealed class Device(FileUdcJobStore store) : IPrintAdapter, IPrinterCatalog
    {
        internal int Submissions, Reconciliations, JobId = 123;
        internal bool LoseSubmit;
        public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
        {
            Submissions++; var original = (await store.ReadAsync(preparation.Request.IntentId, token))!;
            Assert.True(original.DispatchStarted); Assert.Null(original.JobId);
            Assert.True(original.Target.Matches(preparation.Request));
            if (LoseSubmit) throw new IOException("Lost driver response.");
            return new(preparation.Request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, JobId.ToString());
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actor, CancellationToken token)
        { Reconciliations++; return ValueTask.FromResult(new DeliveryReceipt(id, DeliveryState.Accepted, DeliveryIssue.None, JobId.ToString())); }
        public ValueTask<bool> CancelAsync(string jobId, CancellationToken token) => ValueTask.FromResult(true);
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => ValueTask.FromResult(ImmutableArray.Create("private-udc-queue"));
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class Files : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "docview-udc-journal-test-" + Guid.NewGuid().ToString("N"));
        internal Files() => Directory.CreateDirectory(Root);
        public void Dispose()
        {
            if (!Path.GetDirectoryName(Path.GetFullPath(Root))!.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid fixture cleanup root.");
            foreach (string file in Directory.EnumerateFiles(Root)) File.Delete(file);
            Directory.Delete(Root, false);
        }
    }
}
