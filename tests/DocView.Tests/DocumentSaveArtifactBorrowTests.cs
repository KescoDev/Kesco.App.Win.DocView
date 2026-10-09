using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using BitMiracle.LibTiff.Classic;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DocView.Tests;

/// <summary>Real sealed native-file/reader lifetimes and isolated one-shot ownership regressions; no B14 or SQL wiring.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveArtifactBorrowTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-finished-borrow-" + Guid.NewGuid().ToString("N"));
    private static readonly CancellationToken TestToken = CancellationToken.None;
    public DocumentSaveArtifactBorrowTests() => Directory.CreateDirectory(directory);
    private static string Worker => Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualPreparedOutputTransfersExactAsyncReadOnlyHandleAndStreamedHash(bool pdf)
    {
        await using var scope = await PrepareAsync(pdf);
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor with { Sha256 = scope.Descriptor.Sha256.ToLowerInvariant() }, TestToken);
        Assert.Equal(scope.Output.Bytes, borrow.Length);
        await using var consumer = borrow.Transfer((stream, length, release) => new Consumer(stream, length, release));
        Assert.True(consumer.Stream.IsAsync); Assert.True(consumer.Stream.CanSeek); Assert.True(consumer.Stream.CanRead); Assert.False(consumer.Stream.CanWrite);
        Assert.Equal(0, consumer.Stream.Position); Assert.Equal(consumer.Length, consumer.Stream.Length);
        Assert.DoesNotContain(directory, consumer.Stream.Name, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(scope.Output.Id.ToString("N"), consumer.Stream.Name, StringComparison.OrdinalIgnoreCase);
        var actual = await HashAsync(consumer.Stream);
        Assert.Equal(scope.Output.Sha256, actual.Hash, ignoreCase: true); Assert.Equal(scope.Output.Bytes, actual.Bytes);
        await borrow.DisposeAsync(); // A transferred wrapper must not close or release the consumer.
        consumer.Stream.Position = 0; Assert.True(await consumer.Stream.ReadAsync(new byte[1]) > 0);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await consumer.DisposeAsync(); await consumer.DisposeAsync();
        await AssertOriginalUnchangedAsync(scope);
    }

    [Theory]
    [InlineData("token")]
    [InlineData("format")]
    [InlineData("pages")]
    [InlineData("bytes")]
    [InlineData("hash")]
    public async Task ExactDescriptorMismatchRefusesBeforeOpenAndDoesNotPoisonLaterAcquire(string field)
    {
        await using var scope = await PrepareAsync(); var expected = scope.Descriptor;
        var wrong = field switch
        {
            "token" => expected with { Token = Guid.NewGuid() },
            "format" => expected with { Format = EditingOutputFormat.Tiff },
            "pages" => expected with { Pages = expected.Pages + 1 },
            "bytes" => expected with { Bytes = expected.Bytes + 1 },
            _ => expected with { Sha256 = new string(expected.Sha256[0] == 'A' ? 'B' : 'A', 64) }
        };
        int checkpoints = 0;
        await Assert.ThrowsAsync<ArgumentException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(wrong, TestToken, _ => checkpoints++));
        Assert.Equal(0, checkpoints);
        await using var valid = await scope.Provider.BorrowFinishedSaveArtifactAsync(expected, TestToken);
        await valid.DisposeAsync(); await AssertOriginalUnchangedAsync(scope);
    }

    [Fact]
    public async Task ForeignProviderReleasedLeaseAndClosedProviderCannotAcquire()
    {
        await using var scope = await PrepareAsync();
        await using var foreign = Provider("foreign");
        await Assert.ThrowsAsync<ArgumentException>(async () => await foreign.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await scope.Output.DisposeAsync(); Assert.False(File.Exists(scope.OutputPath));
        await Assert.ThrowsAsync<ArgumentException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await scope.Provider.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await AssertOriginalUnchangedAsync(scope);
    }

    [Theory]
    [InlineData((int)FinishedArtifactBorrowStage.BeforeReaderWait)]
    [InlineData((int)FinishedArtifactBorrowStage.ReaderEntered)]
    [InlineData((int)FinishedArtifactBorrowStage.HandleOpened)]
    public async Task CancelledPrivateAcquisitionDrainsAnyOpenedHandleAndReader(int checkpointValue)
    {
        var checkpoint = (FinishedArtifactBorrowStage)checkpointValue;
        await using var scope = await PrepareAsync(); using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        bool reached = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, cancel.Token, stage =>
        {
            if (stage == checkpoint) { reached = true; cancel.Cancel(); }
        }));
        Assert.True(reached);
        await using var next = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await next.DisposeAsync(); await AssertOriginalUnchangedAsync(scope);
    }

    [Fact]
    public async Task AlreadyCancelledCallerRefusesWithoutReaderAdmission()
    {
        await using var scope = await PrepareAsync(); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        int checkpoints = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, cancel.Token, _ => checkpoints++));
        Assert.Equal(0, checkpoints);
        await using var valid = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
    }

    [Fact]
    public async Task CancellationWhileWaitingForActualExistingReaderReleasesOnlyItsReservation()
    {
        await using var scope = await PrepareAsync();
        // White-box fixture controls the real pre-existing reader gate, not a substitute implementation or production API.
        using var existing = await ExistingReader.EnterAsync(scope.Output);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); bool entered = false;
        var acquire = scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, cancel.Token, stage =>
        {
            if (stage == FinishedArtifactBorrowStage.BeforeReaderWait) requested.TrySetResult();
            if (stage == FinishedArtifactBorrowStage.ReaderEntered) entered = true;
        });
        await requested.Task.WaitAsync(TimeSpan.FromSeconds(10)); Assert.False(acquire.IsCompleted);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        cancel.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => acquire); Assert.False(entered);
        existing.Dispose();
        await using var valid = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
    }

    [Fact]
    public async Task ConcurrentAcquiresHaveOneWinnerAndLaterAcquireDoesNotReuseAnOldHold()
    {
        await using var scope = await PrepareAsync();
        var contenders = Enumerable.Range(0, 8).Select(async _ =>
        {
            try { return await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken); }
            catch (InvalidOperationException) { return null; }
        }).ToArray();
        var winner = Assert.Single((await Task.WhenAll(contenders)).OfType<FinishedDocumentSaveArtifactBorrow>());
        await using var consumer = winner.Transfer((file, length, release) => new Consumer(file, length, release));
        Assert.Throws<InvalidOperationException>(() => winner.Transfer((file, length, release) => new Consumer(file, length, release)));
        await consumer.DisposeAsync();
        await using var later = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await consumer.ReleaseHold(TestToken); await consumer.ReleaseHold(TestToken); // Old callback must not exit/remove a new borrow's hold.
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await later.DisposeAsync(); await winner.DisposeAsync();
    }

    [Fact]
    public async Task ConstructorFailureAndNullTransferLeaveOwnershipForExplicitObservedCleanup()
    {
        await using var scope = await PrepareAsync(); var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        FileStream? handle = null;
        var failure = Assert.Throws<InvalidOperationException>(() => borrow.Transfer<Consumer>((file, _, _) =>
        {
            handle = file; throw new IOException("private-path-canary");
        }));
        Assert.DoesNotContain("private-path-canary", failure.ToString()); Assert.Null(failure.InnerException);
        var nativeHandle = handle!.SafeFileHandle;
        Assert.Throws<InvalidOperationException>(() => borrow.Transfer<Consumer>((_, _, _) => null!));
        await borrow.DisposeAsync(); await borrow.DisposeAsync(); Assert.True(nativeHandle.IsClosed);
        Assert.Throws<InvalidOperationException>(() => borrow.Transfer((file, length, release) => new Consumer(file, length, release)));
        await using var next = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
    }

    [Fact]
    public async Task ReadyBorrowCancellationOwnsCleanupButTransferredBorrowKeepsConsumerHandle()
    {
        await using var scope = await PrepareAsync(); using var readyCancel = new CancellationTokenSource();
        var ready = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, readyCancel.Token);
        readyCancel.Cancel(); await ready.DisposeAsync();
        Assert.Throws<InvalidOperationException>(() => ready.Transfer((file, length, release) => new Consumer(file, length, release)));
        using var transferredCancel = new CancellationTokenSource();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, transferredCancel.Token);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        transferredCancel.Cancel(); await borrow.DisposeAsync();
        Assert.Equal(scope.Output.Sha256, (await HashAsync(consumer.Stream)).Hash, ignoreCase: true);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
    }

    [Fact]
    public async Task SynchronousConstructorCancellationCannotTriggerPreTransferCleanupBehindSuccessfulConsumer()
    {
        await using var scope = await PrepareAsync(); using var cancel = new CancellationTokenSource();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, cancel.Token);
        await using var consumer = borrow.Transfer((file, length, release) => { cancel.Cancel(); return new Consumer(file, length, release); });
        await borrow.DisposeAsync(); Assert.True(consumer.Stream.CanRead);
        Assert.Equal(scope.Output.Sha256, (await HashAsync(consumer.Stream)).Hash, ignoreCase: true);
    }

    [Fact]
    public async Task FailedOrInProgressConstructorCannotUseCapturedConsumerReleaseCallback()
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        Func<CancellationToken, ValueTask>? captured = null;
        Assert.Throws<InvalidOperationException>(() => borrow.Transfer<Consumer>((_, _, release) =>
        {
            captured = release;
            Assert.Throws<InvalidOperationException>(() => release(TestToken));
            throw new InvalidOperationException("Constructor refused");
        }));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await captured!(TestToken));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        await borrow.DisposeAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await captured!(TestToken));
        await using var next = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StreamCloseAndHoldReleaseAreIndependentAndBlockNewBorrowUntilBothAreReleased(bool closeStreamFirst)
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        if (closeStreamFirst) await consumer.Stream.DisposeAsync(); else await consumer.ReleaseHold(TestToken);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
        if (closeStreamFirst) await consumer.ReleaseHold(TestToken); else await consumer.Stream.DisposeAsync();
        await using var next = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await consumer.DisposeAsync(); await consumer.ReleaseHold(TestToken); // Repeated old close/hold must not retire the new reservation.
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeaseOrProviderCloseAfterTransferWaitsForHoldAndPreservesBytes(bool closeProvider)
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        // Start the actual existing close gate deterministically; transfer has already committed.
        Task close = closeProvider ? scope.Provider.DisposeAsync().AsTask() : scope.Output.DisposeAsync().AsTask();
        Assert.Same(close, closeProvider ? scope.Provider.DisposeAsync().AsTask() : scope.Output.DisposeAsync().AsTask());
        using var rejected = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await Assert.ThrowsAnyAsync<Exception>(async () => await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, rejected.Token));
        Assert.False(close.IsCompleted); Assert.True(File.Exists(scope.OutputPath));
        Assert.Equal(scope.Output.Sha256, (await HashAsync(consumer.Stream)).Hash, ignoreCase: true);
        await borrow.DisposeAsync(); Assert.False(close.IsCompleted);
        await consumer.DisposeAsync(); await close.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(File.Exists(scope.OutputPath));
        if (closeProvider) Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
        await AssertOriginalUnchangedAsync(scope);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeaseOrProviderCloseBeforeTransferCancelsAndDrainsReadyBorrow(bool closeProvider)
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        Task close = closeProvider ? scope.Provider.DisposeAsync().AsTask() : scope.Output.DisposeAsync().AsTask();
        await close.WaitAsync(TimeSpan.FromSeconds(30)); await borrow.DisposeAsync();
        Assert.False(File.Exists(scope.OutputPath));
        Assert.Throws<InvalidOperationException>(() => borrow.Transfer((file, length, release) => new Consumer(file, length, release)));
    }

    [Fact]
    public async Task WindowsWriteRenameReplaceAndDeleteAreRefusedAndBorrowedBytesRemainExact()
    {
        Assert.True(OperatingSystem.IsWindows(), "This test requires the actual Windows file-sharing contract.");
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        string other = Path.Combine(directory, "other.pdf"); FixtureCorpus.WritePdf(other);
        Assert.Throws<IOException>(() => { using var write = File.Open(scope.OutputPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); });
        Assert.Throws<IOException>(() => File.Move(scope.OutputPath, Path.Combine(directory, "moved.pdf")));
        var replacementFailure = Record.Exception(() => File.Move(other, scope.OutputPath, overwrite: true));
        Assert.True(replacementFailure is IOException or UnauthorizedAccessException, "Actual Windows replacement must be refused.");
        Assert.Throws<IOException>(() => File.Delete(scope.OutputPath));
        Assert.True(File.Exists(other)); Assert.True(File.Exists(scope.OutputPath));
        Assert.Equal(scope.Output.Sha256, (await HashAsync(consumer.Stream)).Hash, ignoreCase: true);
    }

    [Fact]
    public async Task ConsumerCopyFailureStillClosesHandleAndReleasesHoldWithoutDeletingSource()
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        var nativeHandle = consumer.Stream.SafeFileHandle;
        try
        {
            await using var failedDestination = new FailingDestination();
            await Assert.ThrowsAsync<IOException>(() => consumer.Stream.CopyToAsync(failedDestination, 32 * 1024, TestToken));
        }
        finally { await consumer.DisposeAsync(); }
        Assert.True(nativeHandle.IsClosed); Assert.True(File.Exists(scope.OutputPath));
        await using var next = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await AssertOriginalUnchangedAsync(scope);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreTransferReleaseFailuresAttemptBothStepsAndRetryOnlyFailedStep(bool failStream)
    {
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        var logger = logging.CreateLogger("FinishedBorrowRegression"); var operation = Guid.NewGuid();
        string file = Path.Combine(directory, "cleanup.bin"); await File.WriteAllTextAsync(file, "synthetic bytes");
        var handle = new FailOnceFileStream(file, failStream); var nativeHandle = handle.SafeFileHandle; int holdCalls = 0;
        FinishedDocumentSaveArtifactBorrow borrow;
        using (DiagnosticOperationScope.Begin(logger, operation)) borrow = new FinishedDocumentSaveArtifactBorrow(handle, handle.Length, _ =>
        {
            holdCalls++; if (!failStream && holdCalls == 1) throw new IOException("private-cleanup-canary");
            return ValueTask.CompletedTask;
        }, [], logger);
        var error = await Assert.ThrowsAsync<IOException>(async () => await borrow.DisposeAsync());
        Assert.DoesNotContain("private-cleanup-canary", error.ToString()); Assert.Null(error.InnerException);
        Assert.Equal(1, handle.CloseCalls); Assert.Equal(1, holdCalls);
        if (!failStream) Assert.True(nativeHandle.IsClosed);
        await borrow.DisposeAsync(); await borrow.DisposeAsync();
        Assert.Equal(failStream ? 2 : 1, handle.CloseCalls); Assert.Equal(failStream ? 1 : 2, holdCalls);
        Assert.True(nativeHandle.IsClosed); Assert.True(File.Exists(file));
        await sink.DisposeAsync();
        using var acquired = JsonDocument.Parse(Assert.Single(logs.Lines, line => line.Contains("AcquireHold", StringComparison.Ordinal)));
        using var failure = JsonDocument.Parse(Assert.Single(logs.Lines, line => line.Contains("FinishedArtifactHoldFailure", StringComparison.Ordinal)));
        var acquireFields = acquired.RootElement.GetProperty("Properties"); var failureFields = failure.RootElement.GetProperty("Properties");
        Assert.Equal(operation.ToString(), acquireFields.GetProperty("OperationId").GetString());
        Assert.Equal(acquireFields.GetProperty("RequestId").GetString(), failureFields.GetProperty("RequestId").GetString());
        Assert.Equal(failStream ? "CloseHeldStream" : "ReleaseHeldArtifact", failureFields.GetProperty("Step").GetString());
        Assert.Contains("IOException", failure.RootElement.ToString());
        Assert.DoesNotContain(logs.Lines, line => line.Contains("private-cleanup-canary", StringComparison.Ordinal) || line.Contains(file, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TransferredHoldCancellationAndFailureRemainRetryableWithoutClosingHandle()
    {
        string file = Path.Combine(directory, "hold.bin"); await File.WriteAllTextAsync(file, "synthetic bytes");
        var handle = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true); int calls = 0;
        await using var borrow = new FinishedDocumentSaveArtifactBorrow(handle, handle.Length, _ =>
        {
            if (++calls == 1) throw new IOException("private-hold-canary"); return ValueTask.CompletedTask;
        }, []);
        await using var consumer = borrow.Transfer((stream, length, release) => new Consumer(stream, length, release));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await consumer.ReleaseHold(cancelled.Token)); Assert.Equal(0, calls);
        var error = await Assert.ThrowsAsync<IOException>(async () => await consumer.ReleaseHold(TestToken));
        Assert.DoesNotContain("private-hold-canary", error.ToString()); Assert.True(handle.CanRead); Assert.Equal(1, calls);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ => await consumer.ReleaseHold(TestToken)));
        Assert.Equal(2, calls); Assert.True(handle.CanRead); await borrow.DisposeAsync(); Assert.True(handle.CanRead);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutomaticCancellationCleanupFailureIsObservedBeforeExplicitRetry(bool failStream)
    {
        string file = Path.Combine(directory, "automatic.bin"); await File.WriteAllTextAsync(file, "synthetic bytes");
        var handle = new FailOnceFileStream(file, failStream); var nativeHandle = handle.SafeFileHandle; int holds = 0;
        using var cancellation = new CancellationTokenSource();
        var borrow = new FinishedDocumentSaveArtifactBorrow(handle, handle.Length, _ =>
        {
            if (++holds == 1 && !failStream) throw new IOException("private-automatic-canary");
            return ValueTask.CompletedTask;
        }, [cancellation.Token]);
        cancellation.Cancel();
        // White-box observation makes the already-faulted cancellation task deterministic without a new production status API.
        var automatic = (Task)typeof(FinishedDocumentSaveArtifactBorrow).GetField("cleanup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(borrow)!;
        await Assert.ThrowsAsync<IOException>(() => automatic.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, handle.CloseCalls); Assert.Equal(1, holds);
        var error = await Assert.ThrowsAsync<IOException>(async () => await borrow.DisposeAsync());
        Assert.DoesNotContain("private-automatic-canary", error.ToString());
        Assert.Equal(1, handle.CloseCalls); Assert.Equal(1, holds); // Observation must not silently retry the prior failure.
        await borrow.DisposeAsync(); await borrow.DisposeAsync();
        Assert.True(nativeHandle.IsClosed); Assert.True(File.Exists(file));
        Assert.Equal(failStream ? 2 : 1, handle.CloseCalls); Assert.Equal(failStream ? 1 : 2, holds);
    }

    [Fact]
    public async Task RetainWaitsForBorrowThenKeepsOriginalDurableCopyAfterProviderCleanup()
    {
        await using var scope = await PrepareAsync();
        string durable = Path.Combine(Path.GetTempPath(), "docview-save-artifacts-" + Guid.NewGuid().ToString("N")); Guid operation = Guid.NewGuid();
        var transport = new EditingWorkerTransport(Worker, NullLogger.Instance);
        try
        {
            await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
            await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
            var retain = scope.Provider.RetainSaveArtifactAsync(durable, operation, scope.Descriptor, TestToken);
            Assert.False(retain.IsCompleted); await consumer.DisposeAsync(); await retain.WaitAsync(TimeSpan.FromSeconds(30));
            var descriptor = new PrivateSaveArtifactDescriptor(scope.Descriptor.Token, "PDF", scope.Descriptor.Pages, scope.Descriptor.Bytes, scope.Descriptor.Sha256);
            string retained = PrivateSaveArtifactProtocol.Resolve(durable, operation, descriptor);
            await using (var file = File.OpenRead(retained)) Assert.Equal(scope.Output.Sha256, (await HashAsync(file)).Hash, ignoreCase: true);
            await scope.Provider.DisposeAsync(); Assert.False(File.Exists(scope.OutputPath)); Assert.True(File.Exists(retained));
            var receipt = await transport.SaveArtifactAsync(new(durable, "Read", operation, descriptor), TestToken); Assert.True(receipt.Sealed);
            await transport.SaveArtifactAsync(new(durable, "Delete", operation), TestToken);
            Assert.False(File.Exists(retained)); await AssertOriginalUnchangedAsync(scope);
        }
        finally { DeleteOwnedTemp(durable, "docview-save-artifacts-"); }
    }

    [Fact]
    public async Task CloseCancelsQueuedRetainButDoesNotDeleteActiveConsumerSource()
    {
        await using var scope = await PrepareAsync();
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        string durable = Path.Combine(Path.GetTempPath(), "docview-save-artifacts-" + Guid.NewGuid().ToString("N"));
        var retain = scope.Provider.RetainSaveArtifactAsync(durable, Guid.NewGuid(), scope.Descriptor, TestToken);
        var close = scope.Output.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => retain); Assert.False(close.IsCompleted);
        Assert.Equal(scope.Output.Sha256, (await HashAsync(consumer.Stream)).Hash, ignoreCase: true);
        await consumer.DisposeAsync(); await close.WaitAsync(TimeSpan.FromSeconds(30)); Assert.False(Directory.Exists(durable));
    }

    [Fact]
    public async Task LargeActualNativeOutputIsHashedInBoundedReadRequestsWithoutWholeFileBuffering()
    {
        await using var scope = await PrepareAsync(pdf: false, large: true);
        await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        await using var consumer = borrow.Transfer((file, length, release) => new Consumer(file, length, release));
        Assert.InRange(consumer.Length, 8L * 1024 * 1024, 64L * 1024 * 1024);
        var actual = await HashAsync(consumer.Stream); Assert.Equal(consumer.Length, actual.Bytes);
        Assert.Equal(scope.Output.Sha256, actual.Hash, ignoreCase: true); Assert.Equal(32 * 1024, actual.BufferBytes);
        Assert.InRange(actual.MaxRequestBytes, 1, 32 * 1024); Assert.True(actual.Reads > 256);
        await AssertOriginalUnchangedAsync(scope);
    }

    [Fact]
    public async Task BorrowSurfaceIsInternalAndMetadataExposesNoPathOrHandleProperty()
    {
        Assert.False(typeof(FinishedDocumentSaveArtifactBorrow).IsPublic);
        var properties = typeof(FinishedDocumentSaveArtifactBorrow).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.Collection(properties, property => { Assert.Equal("Length", property.Name); Assert.Equal(typeof(long), property.PropertyType); });
        Assert.DoesNotContain(typeof(ProcessEditingArtifactProvider).GetMethods(BindingFlags.Public | BindingFlags.Instance), method => method.Name == "BorrowFinishedSaveArtifactAsync");
        await using var scope = await PrepareAsync(); await using var borrow = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Descriptor, TestToken);
        long length = borrow.Length; await borrow.DisposeAsync(); Assert.Equal(length, borrow.Length);
    }

    private ProcessEditingArtifactProvider Provider(string workspace = "work") => new(Path.Combine(directory, workspace), Worker,
        new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);

    private async Task<PreparedScope> PrepareAsync(bool pdf = true, bool large = false)
    {
        string input = Path.Combine(directory, "original." + (pdf ? "pdf" : "tif"));
        if (pdf) FixtureCorpus.WritePdf(input); else if (large) WriteNoiseTiff(input); else FixtureCorpus.WriteTiff(input, 64, 96, 2);
        string original; await using (var file = File.OpenRead(input)) original = (await HashAsync(file)).Hash;
        var provider = Provider(); IEditingArtifactLease? source = null, output = null;
        try
        {
            using var selection = provider.RegisterImport(input); source = await provider.OpenImportAsync(selection.Selection, TestToken);
            var pages = source.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), source.Id, index, geometry, new(0), geometry.Bounds)).ToImmutableArray();
            var state = new DocumentEditingState(pages, pdf ? EditingOutputFormat.Pdf : EditingOutputFormat.Tiff);
            output = await provider.PrepareNativeOutputAsync(state.Snapshot(), [source], TestToken);
            // Only this private test fixture resolves its already known exact output for Windows attack/cleanup assertions.
            string path = Assert.Single(Directory.GetFiles(Path.Combine(directory, "work"), output.Id.ToString("N") + ".*", SearchOption.AllDirectories));
            return new(provider, source, output, input, original, path);
        }
        catch { if (output is not null) await output.DisposeAsync(); if (source is not null) await source.DisposeAsync(); await provider.DisposeAsync(); throw; }
    }

    private static async Task AssertOriginalUnchangedAsync(PreparedScope scope)
    {
        await using var file = File.OpenRead(scope.InputPath); Assert.Equal(scope.OriginalHash, (await HashAsync(file)).Hash);
    }

    /// <summary>One reusable small buffer plus incremental digest; counters prove actual read request sizes, not total application RSS.</summary>
    private static async Task<HashReceipt> HashAsync(Stream input)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); byte[] buffer = new byte[32 * 1024];
        long bytes = 0; int reads = 0, maxRequest = 0;
        while (true)
        {
            maxRequest = Math.Max(maxRequest, buffer.Length); int read = await input.ReadAsync(buffer, timeout.Token);
            if (read == 0) break; digest.AppendData(buffer, 0, read); bytes += read; reads++;
        }
        return new(Convert.ToHexString(digest.GetHashAndReset()), bytes, reads, maxRequest, buffer.Length);
    }
    private sealed record HashReceipt(string Hash, long Bytes, int Reads, int MaxRequestBytes, int BufferBytes);

    /// <summary>Generates two incompressible pages with a row-sized buffer; large borrow does not depend on a full-buffer fixture.</summary>
    private static void WriteNoiseTiff(string path)
    {
        using var file = Tiff.Open(path, "w")!; var random = new Random(31245); byte[] row = new byte[2048 * 3];
        for (int page = 0; page < 2; page++)
        {
            file.SetField(TiffTag.IMAGEWIDTH, 2048); file.SetField(TiffTag.IMAGELENGTH, 2048);
            file.SetField(TiffTag.SAMPLESPERPIXEL, 3); file.SetField(TiffTag.BITSPERSAMPLE, 8);
            file.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); file.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB);
            file.SetField(TiffTag.COMPRESSION, Compression.NONE); file.SetField(TiffTag.ROWSPERSTRIP, 64);
            file.SetField(TiffTag.XRESOLUTION, 300d); file.SetField(TiffTag.YRESOLUTION, 300d); file.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            for (int y = 0; y < 2048; y++) { random.NextBytes(row); Assert.True(file.WriteScanline(row, y)); }
            Assert.True(file.WriteDirectory());
        }
    }

    private sealed record PreparedScope(ProcessEditingArtifactProvider Provider, IEditingArtifactLease Source, IEditingArtifactLease Output,
        string InputPath, string OriginalHash, string OutputPath) : IAsyncDisposable
    {
        internal DocumentSaveArtifact Descriptor => new(Output.Id, Output.PreferredOutput, Output.NativePages.Length, Output.Bytes, Output.Sha256);
        public async ValueTask DisposeAsync() { await Output.DisposeAsync(); await Source.DisposeAsync(); await Provider.DisposeAsync(); }
    }

    /// <summary>Test consumer models B's independent close/hold steps without importing or changing any B code.</summary>
    private sealed record Consumer(FileStream Stream, long Length, Func<CancellationToken, ValueTask> ReleaseHold) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Exception? failure = null;
            try { await Stream.DisposeAsync(); } catch (Exception error) { failure = error; }
            try { await ReleaseHold(TestToken); } catch (Exception error) { failure ??= error; }
            if (failure is not null) throw failure;
        }
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new Xunit.Sdk.XunitException("Explicit fixture must not perform archive/SQL discovery.");
    }

    /// <summary>White-box control of the existing production gate solely to make queued cancellation deterministic.</summary>
    private sealed class ExistingReader(IEditingArtifactLease lease) : IDisposable
    {
        private bool released;
        internal static async Task<ExistingReader> EnterAsync(IEditingArtifactLease lease)
        {
            var enter = lease.GetType().GetMethod("EnterReaderAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            await (Task)enter.Invoke(lease, [TestToken])!; return new(lease);
        }
        public void Dispose()
        {
            if (released) return;
            lease.GetType().GetMethod("ExitReader", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(lease, null); released = true;
        }
    }
    private sealed class FailOnceFileStream(string path, bool fail) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true)
    {
        internal int CloseCalls;
        public override ValueTask DisposeAsync()
        {
            if (++CloseCalls == 1 && fail) throw new IOException("private-cleanup-canary"); return base.DisposeAsync();
        }
    }
    private sealed class FailingDestination : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Injected destination failure");
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromException(new IOException("Injected destination failure"));
    }
    private static void DeleteOwnedTemp(string path, string prefix)
    {
        string target = Path.GetFullPath(path), root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(target).StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(Path.GetFileName(target)[prefix.Length..], "N", out _))
            throw new InvalidOperationException("Invalid test cleanup scope.");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
    }
    public void Dispose() => DeleteOwnedTemp(directory, "docview-finished-borrow-");
}
