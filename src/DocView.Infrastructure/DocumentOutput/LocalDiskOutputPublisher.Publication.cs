using System.Globalization;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class LocalDiskOutputPublisher
{
    private sealed class DestinationLease(LocalDiskOutputPublisher owner, Registration registration,
        DiskOutputPreparationRequest preparation) : IDiskOutputDestinationLease
    {
        private readonly SemaphoreSlim gate = new(1, 1);
        private FileStream? writer;
        private FileStream? identityPin;
        private WindowsDiskOutputIdentity.Identity stagingIdentity;
        private byte[]? digest;
        private long reservation;
        private bool attempted;
        private bool released;
        private DiskPublishedFile? confirmed;
        private Guid publicationId;
        internal Registration Registration { get; } = registration;
        public DiskOutputPreparationRequest Preparation { get; } = preparation;
        internal string? StagingPath { get; private set; }
        internal string? CandidatePath { get; private set; }
        internal bool HasStaging { get; private set; }
        internal bool Uncertain { get; private set; }

        public async ValueTask<DiskPublicationOutcome> PublishAsync(IDiskOutputArtifactLease artifact,
            IDiskOutputReleaseGuard releaseGuard, CancellationToken cancellationToken)
        {
            try
            {
                return await owner.executor.RunAsync(token => PublishCoreAsync(artifact, releaseGuard, token,
                    cancellationToken), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { return Failure(DiskOutputIssue.Cancelled); }
            catch (DiskOutputFilesystemException error) { return Failure(error.Issue); }
        }

        private async ValueTask<DiskPublicationOutcome> PublishCoreAsync(IDiskOutputArtifactLease artifact,
            IDiskOutputReleaseGuard guard, CancellationToken token, CancellationToken outerToken)
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            var commitEntered = false;
            string step = "Admission";
            try
            {
                if (attempted || released || artifact.Preparation != Preparation) return Failure(DiskOutputIssue.ProtocolViolation);
                attempted = true;
                if (artifact is not FinishedDiskOutputArtifact finished) return Failure(DiskOutputIssue.UnsupportedCapability);
                if (!SupportedDirectory(Registration.Path)) return Failure(DiskOutputIssue.DestinationUnavailable);
                if (!owner.ReserveBytes(artifact.Length)) return Failure(DiskOutputIssue.CapacityExceeded);
                reservation = artifact.Length;
                StagingPath = Path.Combine(Registration.Path, ".docview-output-" + Guid.NewGuid().ToString("N") + ".tmp");
                step = "OpenStaging";
                writer = new FileStream(StagingPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete,
                    owner.limits.BufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
                HasStaging = true;
                stagingIdentity = WindowsDiskOutputIdentity.Read(writer.SafeFileHandle);
                await owner.HookAsync(LocalDiskOutputStep.StagingCreated, this, token).ConfigureAwait(false);
                step = "ReadFinishedSource";
                var source = await finished.BeginReadAsync(token).ConfigureAwait(false);
                try
                {
                    var buffer = new byte[owner.limits.BufferBytes];
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    long copied = 0;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        var count = await source.ReadAsync(buffer, token).ConfigureAwait(false);
                        if (count == 0) break;
                        if (count > artifact.Length - copied) return Failure(DiskOutputIssue.ProtocolViolation);
                        await writer.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                        hash.AppendData(buffer, 0, count); copied += count;
                        await owner.HookAsync(LocalDiskOutputStep.CopyChunk, this, token, copied).ConfigureAwait(false);
                    }
                    if (copied != artifact.Length) return Failure(DiskOutputIssue.ProtocolViolation);
                    digest = hash.GetHashAndReset();
                    step = "FlushStaging";
                    await writer.FlushAsync(token).ConfigureAwait(false);
                }
                finally { finished.EndRead(); }
                step = "CloseStaging";
                await writer.DisposeAsync().ConfigureAwait(false); writer = null;
                // Закрепление идентификатора для чтения допускает переименование и предотвращает повторное использование идентификатора файла до сверки или очистки.
                step = "PinStaging";
                identityPin = new FileStream(StagingPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    owner.limits.BufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (WindowsDiskOutputIdentity.Read(identityPin.SafeFileHandle) != stagingIdentity) return Failure(DiskOutputIssue.ProtocolViolation);
                publicationId = Guid.NewGuid();
                for (var probe = 0; probe < owner.limits.CollisionProbes; probe++)
                {
                    token.ThrowIfCancellationRequested();
                    var item = Preparation.Item;
                    var name = probe == 0 || Preparation.Request.CollisionIntent != DiskOutputCollisionIntent.CopyName ? item.LogicalFileName : item.LogicalBaseName + "_copy_" +
                        probe.ToString(CultureInfo.InvariantCulture) + "." + item.Extension;
                    if (!ValidName(name, Registration.Path)) return Failure(DiskOutputIssue.UnsupportedName);
                    CandidatePath = Path.Combine(Registration.Path, name);
                    bool occupied = Occupied(CandidatePath);
                    var collision = Preparation.Request.CollisionIntent;
                    if (occupied)
                    {
                        if (collision == DiskOutputCollisionIntent.CopyName) continue;
                        if (collision == DiskOutputCollisionIntent.Skip)
                            return DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Skipped, DiskOutputIssue.ExistingFileSkipped);
                        if (collision == DiskOutputCollisionIntent.Cancel) return Failure(DiskOutputIssue.Cancelled);
                        if (Directory.Exists(CandidatePath) || (File.GetAttributes(CandidatePath) & FileAttributes.ReparsePoint) != 0)
                            return Failure(DiskOutputIssue.UnsupportedCapability);
                    }
                    var issue = await guard.ReviewAsync(token).ConfigureAwait(false);
                    if (issue != DiskOutputIssue.None) return Failure(issue);
                    await owner.HookAsync(LocalDiskOutputStep.BeforeCommit, this, token, artifact.Length, probe).ConfigureAwait(false);
                    step = "PublishTarget";
                    token.ThrowIfCancellationRequested();
                    commitEntered = true;
                    try
                    {
                        if (occupied && collision == DiskOutputCollisionIntent.Replace) File.Move(StagingPath, CandidatePath, overwrite: true);
                        else File.Move(StagingPath, CandidatePath, overwrite: false);
                    }
                    catch (IOException error) when ((error.HResult & 0xffff) is 80 or 183 || Occupied(CandidatePath))
                    {
                        if (occupied && collision == DiskOutputCollisionIntent.Replace) throw;
                        commitEntered = false;
                        continue;
                    }
                    catch (UnauthorizedAccessException) when (Occupied(CandidatePath) && collision == DiskOutputCollisionIntent.CopyName) { commitEntered = false; continue; }
                    HasStaging = false;
                    confirmed = new(Preparation.Request.OperationId, item.ReviewedFacts.ItemId,
                        Preparation.Request.Destination, publicationId, name, artifact.Length);
                    try { await owner.HookAsync(LocalDiskOutputStep.Committed, this, CancellationToken.None, artifact.Length, probe).ConfigureAwait(false); }
                    catch (Exception) { /* Поздний обработчик не может превратить подтверждённое переименование в отмену или ошибку. */ }
                    return DiskPublicationOutcome.Published(confirmed);
                }
                return Failure(DiskOutputIssue.CollisionExhausted);
            }
            catch (OperationCanceledException)
            {
                if (confirmed is not null) return DiskPublicationOutcome.Published(confirmed);
                // Связанный маркер задания также истекает независимо от ещё действующего маркера процесса или вызывающего.
                // Сохраняем это происхождение: штатное превышение срока адаптера не должно давать ложное подтверждение Cancelled.
                return Failure(token.IsCancellationRequested && !outerToken.IsCancellationRequested ?
                    DiskOutputIssue.TimedOut : DiskOutputIssue.Cancelled);
            }
            catch (Exception error)
            {
                owner.FileFailure(Preparation, step, error);
                if (confirmed is not null) return DiskPublicationOutcome.Published(confirmed);
                var issue = Classify(error);
                if (issue == DiskOutputIssue.PublicationUnconfirmed || (commitEntered && issue == DiskOutputIssue.DependencyFailure))
                { Uncertain = true; return Unknown(); }
                return Failure(issue);
            }
            finally { gate.Release(); }
        }

        public async ValueTask ReleaseAsync(CancellationToken cancellationToken)
        {
            await owner.executor.RunAsync(async token =>
            {
                await gate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (released) return true;
                    if (Uncertain) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
                    await owner.HookAsync(LocalDiskOutputStep.BeforeCleanup, this, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (writer is not null) { await writer.DisposeAsync().ConfigureAwait(false); writer = null; }
                    if (HasStaging && StagingPath is not null)
                    {
                        WindowsDiskOutputIdentity.DeleteOwned(StagingPath, stagingIdentity);
                        HasStaging = false;
                    }
                    if (identityPin is not null) { await identityPin.DisposeAsync().ConfigureAwait(false); identityPin = null; }
                    released = true;
                    owner.Released(this, reservation); reservation = 0;
                    return true;
                }
                catch (Exception error) { owner.FileFailure(Preparation, "ReleasePublication", error); throw; }
                finally { gate.Release(); }
            }, cancellationToken).ConfigureAwait(false);
        }

        internal async ValueTask<DiskPublicationOutcome> ReconcileAsync(CancellationToken token)
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (confirmed is not null) return DiskPublicationOutcome.Published(confirmed);
                if (!Uncertain || identityPin is null || digest is null || CandidatePath is null) return Unknown();
                if (await IsPinnedFileAsync(CandidatePath, token).ConfigureAwait(false))
                {
                    confirmed = new(Preparation.Request.OperationId, Preparation.Item.ReviewedFacts.ItemId,
                        Preparation.Request.Destination, publicationId, Path.GetFileName(CandidatePath), reservation);
                    HasStaging = false; Uncertain = false;
                    return DiskPublicationOutcome.Published(confirmed);
                }
                if (StagingPath is not null && await IsPinnedFileAsync(StagingPath, token).ConfigureAwait(false))
                { Uncertain = false; return Failure(DiskOutputIssue.DependencyFailure); }
                return Unknown();
            }
            finally { gate.Release(); }
        }

        private async Task<bool> IsPinnedFileAsync(string path, CancellationToken token)
        {
            try
            {
                await using var current = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                    owner.limits.BufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (WindowsDiskOutputIdentity.Read(current.SafeFileHandle) != stagingIdentity || current.Length != reservation) return false;
                var actual = await SHA256.HashDataAsync(current, token).ConfigureAwait(false);
                return CryptographicOperations.FixedTimeEquals(actual, digest!);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>Явно сверяет удержанную локальную попытку по закреплённой идентичности тома и файла и потоковому SHA256, а не только Exists и длине.</summary>
    /// <remarks>No publication replay or target deletion. A missing proof remains Unknown; successful reconciliation
    /// then permits workflow cleanup recovery. This is process-local evidence, not crash-durable or remote SQL parity.</remarks>
    public Task<DiskPublicationOutcome> ReconcileAsync(Guid operationId, Guid itemId, CancellationToken cancellationToken = default) =>
        executor.RunAsync(async token =>
        {
            DestinationLease? lease;
            lock (sync) lease = leases.SingleOrDefault(value => value.Preparation.Request.OperationId == operationId &&
                value.Preparation.Item.ReviewedFacts.ItemId == itemId);
            return lease is null ? Unknown() : await lease.ReconcileAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    private static bool Occupied(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
    private static DiskPublicationOutcome Failure(DiskOutputIssue issue) => DiskPublicationOutcome.WithoutPublication(
        issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
    private static DiskPublicationOutcome Unknown() =>
        DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, DiskOutputIssue.PublicationUnconfirmed);
}
