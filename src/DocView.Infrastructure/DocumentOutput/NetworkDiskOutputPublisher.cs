using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Явная ограниченная публикация UNC в собственном вспомогательном процессе задания с сохранением отдельного локального публикатора NTFS.</summary>
public sealed class NetworkDiskOutputPublisher : IDiskOutputPublisher, IAsyncDisposable
{
    private readonly string executable;
    private readonly LocalDiskOutputLimits limits;
    private readonly BoundedDiskOutputExecutor executor;
    private readonly ILogger logger;
    private readonly bool loseCommitReply;
    private readonly object sync = new();
    private readonly Dictionary<Guid, Registration> registrations = [];
    private readonly HashSet<Lease> leases = [];
    private long bytes; private bool closing;
    /// <summary>Чистое создание; явные тестовые средства только сокращают конечный срок и моделируют потерю подтверждения фиксации.</summary>
    public NetworkDiskOutputPublisher(string executable, LocalDiskOutputLimits? limits = null, LocalDiskOutputTestOptions? testOptions = null,
        ILogger? logger = null, bool loseCommitReplyForTest = false)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.StartsWith("\\\\", StringComparison.Ordinal) || !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Local worker executable required.");
        this.executable = executable; this.limits = limits ?? new(); this.limits.Validate(); testOptions?.Validate();
        this.logger = logger ?? NullLogger.Instance; loseCommitReply = loseCommitReplyForTest; executor = new(testOptions);
    }
    /// <summary>Проверяет только явно одобренное назначение UNC в ограниченном помощнике; каталоги не создаёт.</summary>
    public Task<NetworkDiskOutputRegistration> RegisterDestinationAsync(string directory, bool confirmedNetwork, CancellationToken token = default) => executor.RunAsync<NetworkDiskOutputRegistration>(async ct =>
    {
        if (!confirmedNetwork || !NetworkDiskOutputWorker.ValidDirectory(directory)) throw new DiskOutputFilesystemException(DiskOutputIssue.DestinationUnavailable);
        lock (sync) if (closing || registrations.Count >= limits.Registrations) throw new DiskOutputFilesystemException(DiskOutputIssue.CapacityExceeded);
        await using var session = new Session(executable);
        await session.StartAsync(ct); await NativePrintProtocol.WriteAsync(session.Pipe!, new NetworkOutputCommand("validate", directory), ct);
        var result = await NativePrintProtocol.ReadAsync<NetworkOutputResponse>(session.Pipe!, ct);
        if (result.Stage != "ready" || result.Issue != DiskOutputIssue.None) throw new DiskOutputFilesystemException(result.Issue == DiskOutputIssue.None ? DiskOutputIssue.ProtocolViolation : result.Issue);
        lock (sync)
        {
            if (closing || registrations.Count >= limits.Registrations) throw new DiskOutputFilesystemException(DiskOutputIssue.CapacityExceeded);
            var id = Guid.NewGuid(); registrations.Add(id, new(directory)); return new NetworkDiskOutputRegistration(this, new(id));
        }
    }, token);
    /// <inheritdoc />
    public ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>> PrepareAsync(DiskOutputPreparationRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (sync)
        {
            if (request is null || request.Request is null || request.Item is null || request.Request.Plan is null ||
                !request.Request.Plan.Items.Contains(request.Item) || !NetworkDiskOutputWorker.ValidName(request.Item.LogicalFileName))
                return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.ProtocolViolation));
            if (closing || !registrations.TryGetValue(request.Request.Destination.RegistrationId, out var registration) || registration.Closed)
                return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.DestinationUnavailable));
            if (leases.Count >= limits.ActiveLeases) return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.CapacityExceeded));
            if (leases.Any(lease => lease.Preparation.Request.OperationId == request.Request.OperationId && lease.Preparation.Item.ReviewedFacts.ItemId == request.Item.ReviewedFacts.ItemId))
                return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.ProtocolViolation));
            var owned = new Lease(this, registration, request); leases.Add(owned); registration.Holds++; return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Completed(owned));
        }
    }
    /// <summary>Сверяет удерживаемый исходный удалённый идентификатор и потоковый хеш; цель не публикует повторно и не удаляет.</summary>
    public Task<DiskPublicationOutcome> ReconcileAsync(Guid operation, Guid item, CancellationToken token = default) => executor.RunAsync(async ct =>
    {
        Lease? lease; lock (sync) lease = leases.SingleOrDefault(value => value.Preparation.Request.OperationId == operation && value.Preparation.Item.ReviewedFacts.ItemId == item);
        return lease is null ? Unknown() : await lease.ReconcileAsync(ct);
    }, token);
    /// <summary>Безопасные измерения собственных ресурсов без серверных путей и имён файлов.</summary>
    public LocalDiskOutputCounters Counters
    { get { lock (sync) return new(registrations.Count, leases.Count, bytes, executor.Admitted, leases.Count(lease => lease.PotentialStaging), leases.Count(lease => lease.Unknown)); } }
    internal Task CloseAsync(DiskOutputDestination destination)
    {
        lock (sync)
        {
            if (!registrations.TryGetValue(destination.RegistrationId, out var registration)) return Task.CompletedTask;
            registration.Closed = true; if (registration.Holds == 0) { registrations.Remove(destination.RegistrationId); registration.Drained.TrySetResult(); }
            return registration.Drained.Task;
        }
    }
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        lock (sync) { closing = true; if (leases.Count != 0) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired); registrations.Clear(); }
        await executor.DisposeAsync();
    }
    private sealed class Registration(string path)
    { internal readonly string Path = path; internal bool Closed; internal int Holds; internal readonly TaskCompletionSource Drained = new(TaskCreationOptions.RunContinuationsAsynchronously); }
    private sealed class Lease(NetworkDiskOutputPublisher owner, Registration registration, DiskOutputPreparationRequest preparation) : IDiskOutputDestinationLease
    {
        public DiskOutputPreparationRequest Preparation { get; } = preparation;
        private readonly SemaphoreSlim gate = new(1, 1); private Session? session; private bool attempted, released, unknown, cleanupDebt, staged;
        private long reserved; private DiskPublishedFile? confirmed; private readonly Guid publicationId = Guid.NewGuid();
        internal bool Unknown => unknown;
        internal bool PotentialStaging => staged;
        public async ValueTask<DiskPublicationOutcome> PublishAsync(IDiskOutputArtifactLease artifact, IDiskOutputReleaseGuard guard, CancellationToken token)
        {
            try { return await owner.executor.RunAsync(ct => PublishCoreAsync(artifact, guard, ct, token), token); }
            catch (DiskOutputFilesystemException error) { return Failure(error.Issue); }
            catch (OperationCanceledException) { return Failure(DiskOutputIssue.Cancelled); }
        }
        private async ValueTask<DiskPublicationOutcome> PublishCoreAsync(IDiskOutputArtifactLease artifact, IDiskOutputReleaseGuard guard, CancellationToken ct, CancellationToken caller)
        {
            await gate.WaitAsync(ct); bool commitEntered = false;
            try
            {
                if (attempted || released || artifact.Preparation != Preparation || artifact is not FinishedDiskOutputArtifact finished) return Failure(DiskOutputIssue.ProtocolViolation);
                attempted = true;
                lock (owner.sync)
                {
                    if (artifact.Length <= 0 || artifact.Length > owner.limits.ArtifactBytes || owner.bytes > owner.limits.StagingBytes - artifact.Length) return Failure(DiskOutputIssue.CapacityExceeded);
                    owner.bytes += artifact.Length; reserved = artifact.Length;
                }
                session = new(owner.executable); await session.StartAsync(ct);
                await NativePrintProtocol.WriteAsync(session.Pipe!, new NetworkOutputCommand("publish", registration.Path, Preparation.Item.LogicalFileName,
                    artifact.Length, Preparation.Request.CollisionIntent, owner.limits.CollisionProbes, LoseCommitReply: owner.loseCommitReply), ct);
                var ready = await NativePrintProtocol.ReadAsync<NetworkOutputResponse>(session.Pipe!, ct);
                if (ready.Stage != "stream")
                { await session.DisposeAsync(); return Failure(ready.Issue == DiskOutputIssue.None ? DiskOutputIssue.ProtocolViolation : ready.Issue); }
                staged = true;
                string digest; var source = await finished.BeginReadAsync(ct);
                try
                {
                    var buffer = new byte[owner.limits.BufferBytes]; long remaining = artifact.Length;
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    while (remaining > 0)
                    {
                        int count = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);
                        if (count == 0) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
                        await session.Pipe!.WriteAsync(buffer.AsMemory(0, count), ct); hash.AppendData(buffer, 0, count); remaining -= count;
                    }
                    if (await source.ReadAsync(buffer.AsMemory(0, 1), ct) != 0) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
                    digest = Convert.ToHexString(hash.GetHashAndReset()); await session.Pipe!.FlushAsync(ct);
                }
                finally { finished.EndRead(); }
                while (true)
                {
                    var result = await NativePrintProtocol.ReadAsync<NetworkOutputResponse>(session.Pipe!, ct);
                    if (result.Stage == "review")
                    {
                        commitEntered = false;
                        if (result.Digest != digest || !NetworkDiskOutputWorker.ValidName(result.Name)) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
                        var approval = await guard.ReviewAsync(ct); ct.ThrowIfCancellationRequested();
                        commitEntered = approval == DiskOutputIssue.None;
                        await NativePrintProtocol.WriteAsync(session.Pipe!, new NetworkOutputCommand("commit", Approval: approval), ct); continue;
                    }
                    if (result.Stage == "terminal") { await session.DisposeAsync(); result = result with { Stage = "result" }; }
                    return Observe(result);
                }
            }
            catch (Exception error)
            {
                owner.logger.LogWarning("Network output failed: operation {OperationId}; item {ItemId}; stage {Stage}; exception {Type}; HResult {HResult}",
                    Preparation.Request.OperationId, Preparation.Item.ReviewedFacts.ItemId, commitEntered ? "CommitUnconfirmed" : "Prepare", error.GetType().Name, error.HResult);
                if (session is not null) { try { await session.DisposeAsync(); if (!commitEntered) staged = false; } catch { cleanupDebt = true; } }
                if (commitEntered) { unknown = true; return Unknown(); }
                return Failure(error is OperationCanceledException ? caller.IsCancellationRequested ? DiskOutputIssue.Cancelled : DiskOutputIssue.TimedOut : NetworkDiskOutputWorker.Classify(error));
            }
            finally { gate.Release(); }
        }
        private DiskPublicationOutcome Observe(NetworkOutputResponse result)
        {
            owner.logger.LogInformation("Network publication observed: operation {OperationId}; item {ItemId}; stage {Stage}; status {Status}; issue {Issue}; native code {NativeErrorCode}",
                Preparation.Request.OperationId, Preparation.Item.ReviewedFacts.ItemId, result.Stage, result.Status, result.Issue, result.NativeErrorCode);
            if (result.Stage != "result" || !Enum.IsDefined(result.Status) || !Enum.IsDefined(result.Issue)) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
            if (result.Status == DiskOutputStatus.Published && result.Issue == DiskOutputIssue.None && NetworkDiskOutputWorker.ValidName(result.Name))
            {
                unknown = false; staged = false; confirmed ??= new(Preparation.Request.OperationId, Preparation.Item.ReviewedFacts.ItemId, Preparation.Request.Destination, publicationId, result.Name, reserved);
                return DiskPublicationOutcome.Published(confirmed);
            }
            if (result.Status == DiskOutputStatus.Unknown) { unknown = true; return Unknown(); }
            return DiskPublicationOutcome.WithoutPublication(result.Status, result.Issue == DiskOutputIssue.None ? DiskOutputIssue.ProtocolViolation : result.Issue);
        }
        internal async ValueTask<DiskPublicationOutcome> ReconcileAsync(CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            try
            {
                if (confirmed is not null) return DiskPublicationOutcome.Published(confirmed);
                if (!unknown || session?.Pipe is not { IsConnected: true } pipe) return Unknown();
                await NativePrintProtocol.WriteAsync(pipe, new NetworkOutputCommand("reconcile"), ct);
                var observed = Observe(await NativePrintProtocol.ReadAsync<NetworkOutputResponse>(pipe, ct));
                if (observed.Status != DiskOutputStatus.Unknown) unknown = false; return observed;
            }
            catch { return Unknown(); }
            finally { gate.Release(); }
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        {
            await owner.executor.RunAsync(async ct =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    if (released) return true;
                    if (unknown || cleanupDebt) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
                    if (session?.Pipe is { IsConnected: true } pipe)
                    {
                        await NativePrintProtocol.WriteAsync(pipe, new NetworkOutputCommand("release"), ct);
                        var result = await NativePrintProtocol.ReadAsync<NetworkOutputResponse>(pipe, ct);
                        if (result.Stage != "released" || result.Issue != DiskOutputIssue.None) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
                    }
                    if (session is not null) await session.DisposeAsync();
                    lock (owner.sync)
                    {
                        released = true; staged = false; owner.bytes -= reserved; owner.leases.Remove(this); registration.Holds--;
                        if (registration.Closed && registration.Holds == 0) { owner.registrations.Remove(Preparation.Request.Destination.RegistrationId); registration.Drained.TrySetResult(); }
                    }
                    return true;
                }
                finally { gate.Release(); }
            }, token);
        }
    }
    private sealed class Session(string executable) : IAsyncDisposable
    {
        internal NamedPipeServerStream? Pipe; private Process? process; private DecoderJob? job; private bool disposed;
        internal async Task StartAsync(CancellationToken token)
        {
            string name = "docview-network-output-" + Guid.NewGuid().ToString("N");
            Pipe = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--native-network-output-worker"); start.ArgumentList.Add(name);
            process = Process.Start(start) ?? throw new DiskOutputFilesystemException(DiskOutputIssue.DependencyFailure); job = new(process);
            await Pipe.WaitForConnectionAsync(token);
        }
        public async ValueTask DisposeAsync()
        {
            if (disposed) return; disposed = true; if (Pipe is not null) { await Pipe.DisposeAsync(); Pipe = null; }
            try
            {
                if (process is not null)
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    try { await process.WaitForExitAsync(deadline.Token); }
                    catch { job?.Dispose(); job = null; if (!process.HasExited) process.Kill(true); using var killed = new CancellationTokenSource(TimeSpan.FromSeconds(10)); await process.WaitForExitAsync(killed.Token); throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired); }
                    if (process.ExitCode != 0) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
                }
            }
            finally { job?.Dispose(); process?.Dispose(); }
        }
    }
    private static DiskPublicationOutcome Failure(DiskOutputIssue issue) => DiskPublicationOutcome.WithoutPublication(issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
    private static DiskPublicationOutcome Unknown() => DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, DiskOutputIssue.PublicationUnconfirmed);
}

/// <summary>Владеет одобренным удалённым назначением; закрытие ожидает удерживаемые ограниченные публикации без удаления целей.</summary>
public sealed class NetworkDiskOutputRegistration : IAsyncDisposable
{
    private readonly NetworkDiskOutputPublisher owner;
    internal NetworkDiskOutputRegistration(NetworkDiskOutputPublisher owner, DiskOutputDestination destination) { this.owner = owner; Destination = destination; }
    /// <summary>Непрозрачный идентификатор слоя приложения, а не путь UNC.</summary>
    public DiskOutputDestination Destination { get; }
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(owner.CloseAsync(Destination));
}
