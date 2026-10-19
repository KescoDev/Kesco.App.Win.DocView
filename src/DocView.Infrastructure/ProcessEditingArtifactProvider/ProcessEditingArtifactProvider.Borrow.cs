using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Скалярные контрольные точки проверки реального закрытого открытия; наблюдатели не получают путь и дескриптор.</summary>
internal enum FinishedArtifactBorrowStage { BeforeReaderWait, ReaderEntered, HandleOpened }

public sealed partial class ProcessEditingArtifactProvider
{
    // resourcesSync protects one acquire/consumer hold per exact registered token, not another artifact store.
    private readonly HashSet<Guid> finishedBorrows = [];

    /// <summary>Проверяет существующее условие допуска устойчивой копии под resourcesSync без ввода-вывода.</summary>
    /// <remarks>Shared by retain and finished borrow so neither route accepts weaker token/receipt evidence.
    /// Caller has already validated the descriptor and must acquire the returned lease's reader before using its target.</remarks>
    private (ArtifactLease Lease, PrivateArtifactCleanupRequest Source, string Format) ValidateSaveArtifactUnderLock(DocumentSaveArtifact artifact)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
        string format = artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF";
        if (!leases.TryGetValue(artifact.Token, out var lease) || !targets.TryGetValue(artifact.Token, out var source) ||
            lease.SourceFormat != format || lease.PreferredOutput != artifact.Format || lease.NativePages.Length != artifact.Pages ||
            lease.Bytes != artifact.Bytes || !string.Equals(lease.Sha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Save artifact is not this provider's sealed output.");
        return (lease, source, format);
    }

    /// <summary>Получает уже открытое неизменное заимствование готового файла из точного защищённого результата поставщика.</summary>
    /// <remarks>Trusted infrastructure composition only; not an Application path API or DB/output permission.
    /// One active borrow per token, immediate concurrent refusal, existing reader gate and two-minute linked acquisition
    /// deadline. Caller owns/awaits the returned task, then either disposes the borrow or transfers it exactly once.
    /// Open/metadata run on the observed pool task, never under resourcesSync/on caller UI context. A started local
    /// kernel open is observed to completion before cancellation cleanup, not abandoned at timeout.
    /// Observer is an optional short nonblocking test checkpoint; production supplies null.</remarks>
    internal Task<FinishedDocumentSaveArtifactBorrow> BorrowFinishedSaveArtifactAsync(DocumentSaveArtifact artifact,
        CancellationToken token, Action<FinishedArtifactBorrowStage>? observer = null)
    {
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate(); token.ThrowIfCancellationRequested();
        ArtifactLease lease; PrivateArtifactCleanupRequest source;
        lock (resourcesSync)
        {
            (lease, source, _) = ValidateSaveArtifactUnderLock(artifact);
            if (!finishedBorrows.Add(artifact.Token)) throw new InvalidOperationException("A finished artifact borrow is already active.");
        }
        try { return Task.Run(AcquireAsync); }
        catch { lock (resourcesSync) finishedBorrows.Remove(artifact.Token); throw; }

        async Task<FinishedDocumentSaveArtifactBorrow> AcquireAsync()
        {
            bool reading = false, returned = false, holdReleased = false, reservationReleased = false;
            SafeFileHandle? readHandle = null; FileStream? stream = null; FinishedDocumentSaveArtifactBorrow? borrow = null;
            var elapsed = Stopwatch.StartNew(); string outcome = "Failed";
            string step = "WaitArtifactReader";
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, lease.ReaderLifetime, limit.Token);
            try
            {
                linked.Token.ThrowIfCancellationRequested(); observer?.Invoke(FinishedArtifactBorrowStage.BeforeReaderWait);
                await lease.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
                linked.Token.ThrowIfCancellationRequested(); observer?.Invoke(FinishedArtifactBorrowStage.ReaderEntered);
                if (!lease.HasReadGuard) throw new InvalidDataException("Save artifact source seal is unavailable.");
                linked.Token.ThrowIfCancellationRequested();
                step = "OpenFinishedRead";
                var handle = File.OpenHandle(PrivateArtifactCleanupProtocol.Resolve(source), FileMode.Open, FileAccess.Read,
                    FileShare.Read, FileOptions.Asynchronous | FileOptions.SequentialScan);
                lock (resourcesSync) readHandle = handle;
                try { stream = new FinishedReadFileStream(handle, HandleClosed); }
                catch { handle.Dispose(); throw; }
                observer?.Invoke(FinishedArtifactBorrowStage.HandleOpened); linked.Token.ThrowIfCancellationRequested();
                step = "ValidateFinishedRead";
                if (stream.Length != artifact.Bytes || stream.Position != 0)
                    throw new InvalidDataException("Finished artifact length is inconsistent.");
                borrow = new(stream, artifact.Bytes, ReleaseHoldAsync, [token, lifetimeToken, lease.ReaderLifetime], logger, artifact.Token);
                stream = null;
                linked.Token.ThrowIfCancellationRequested(); returned = true; outcome = "Acquired";
                return borrow;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { outcome = "Cancelled"; throw; }
            catch (ObjectDisposedException) { throw new ObjectDisposedException(nameof(ProcessEditingArtifactProvider)); }
            catch (Exception error)
            {
                try
                {
                    logger.LogError(new EventId(2424, "FinishedArtifactAcquireFailure"), error,
                    "Finished artifact item {ItemId} acquire at {Step} failed with {ExceptionType}", artifact.Token, step, error.GetType().Name);
                }
                catch { }
                throw new IOException("Finished artifact acquisition did not complete.");
            }
            finally
            {
                try
                {
                    if (!returned)
                    {
                        if (borrow is not null) await borrow.DisposeAsync().ConfigureAwait(false);
                        else
                        {
                            try { if (stream is not null) await stream.DisposeAsync().ConfigureAwait(false); }
                            finally { await ReleaseHoldAsync(CancellationToken.None).ConfigureAwait(false); }
                        }
                    }
                }
                finally { try { logger.LogDebug("Finished artifact acquisition ended {Outcome} in {ElapsedMs} ms", outcome, elapsed.ElapsedMilliseconds); } catch { } }
            }

            ValueTask ReleaseHoldAsync(CancellationToken releaseToken)
            {
                releaseToken.ThrowIfCancellationRequested();
                lock (resourcesSync)
                {
                    if (!holdReleased)
                    {
                        if (reading) { lease.ExitReader(); reading = false; }
                        holdReleased = true;
                    }
                    ReleaseReservationUnderLock();
                }
                return ValueTask.CompletedTask;
            }

            // Ошибка или задержка закрытия потока не должна разрешать второе завершённое заимствование лишь из-за снятого удержания.
            void HandleClosed() { lock (resourcesSync) ReleaseReservationUnderLock(); }
            void ReleaseReservationUnderLock()
            {
                if (!reservationReleased && holdReleased && (readHandle is null || readHandle.IsClosed))
                {
                    finishedBorrows.Remove(artifact.Token); reservationReleased = true;
                }
            }
        }
    }

    /// <summary>Сохраняет FileStream.Name скалярным и закрытым даже в средах, удерживающих путь OpenHandle внутри.</summary>
    /// <remarks>The transferred stream owns the supplied safe handle. Normal read/seek/async and file sharing remain
    /// FileStream behavior; only the incidental diagnostic name is hidden, not an authorization/security sandbox.</remarks>
    private sealed class FinishedReadFileStream : FileStream
    {
        // Borrowed alias used only to observe closure; FileStream alone owns/disposes this safe handle.
        private readonly SafeFileHandle observedHandle;
        private readonly Action closed;

        /// <summary>Принимает открытый дескриптор во владение FileStream и обработчик завершения резервирования только метаданных.</summary>
        internal FinishedReadFileStream(SafeFileHandle handle, Action closed) : base(handle, FileAccess.Read, 64 * 1024, isAsync: true)
        { observedHandle = handle; this.closed = closed; }

        /// <summary>Постоянная несекретная диагностическая метка без файлового ввода-вывода, токена источника и пути.</summary>
        public override string Name => "[private finished artifact]";

        /// <summary>Сообщает фактическое закрытие безопасного дескриптора, включая обычное синхронное освобождение потребителем, без снятия отдельного удержания чтения.</summary>
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (observedHandle.IsClosed) closed();
        }

        /// <summary>Наблюдает системное закрытие до разрешения поставщику снять резерв активного заимствования данного токена.</summary>
        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync().ConfigureAwait(false);
            if (observedHandle.IsClosed) closed();
        }
    }
}
