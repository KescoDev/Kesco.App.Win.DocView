using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace DocView.Infrastructure;

/// <summary>Исходное размещение реального архивного Temp через существующее хранилище закрытых артефактов и контролируемый рабочий процесс.</summary>
/// <remarks>Catalog roots and current actor are read from the native SQL repository, never UI input. No simulator
/// marker, second store, server file movement, SQL write, ACL or share provisioning occurs. Unknown retains the
/// original stage/private evidence. Every queued call and worker has a finite owner/deadline.</remarks>
public sealed class NativeDocumentSaveStaging : IDocumentSaveStaging, IDocumentSaveStageVerifier
{
    private readonly INativeDocumentSaveRepository repository;
    private readonly ProcessDocumentSaveArtifactStore artifacts;
    private readonly IDocumentSaveJournal journal;
    private readonly EditingWorkerTransport transport;
    private readonly int actorId;
    private readonly ILogger<NativeDocumentSaveStaging> logger;
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Фиксирует заимствованные реальные полномочия без открытия файлов, регистрации прав отметки и запуска рабочего процесса.</summary>
    public NativeDocumentSaveStaging(INativeDocumentSaveRepository repository, ProcessDocumentSaveArtifactStore artifacts,
        IDocumentSaveJournal journal, string workerExecutable, int actorId, ILogger<NativeDocumentSaveStaging> logger)
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        this.journal = journal ?? throw new ArgumentNullException(nameof(journal));
        if (actorId <= 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("A trusted worker is required.");
        this.actorId = actorId; this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); transport = new(workerExecutable, logger);
    }

    /// <inheritdoc />
    public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) =>
        RunAsync(async ct =>
        {
            var descriptor = Describe(artifact);
            var entry = await OriginalEntryAsync(operationId, ct).ConfigureAwait(false);
            if (entry.ArchiveId != archiveId || entry.Artifact != artifact || entry.Phase != DocumentSavePhase.Prepared)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            var archive = await ReadArchiveAsync(archiveId, ct).ConfigureAwait(false);
            if (!archive.LocalNetworkMatched) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            await artifacts.RetainAsync(operationId, artifact, ct).ConfigureAwait(false);
            var receipt = await transport.NativeArchiveStageAsync(new(artifacts.PrivateRoot, Root(archive), archiveId,
                "Copy", operationId, descriptor), ct).ConfigureAwait(false);
            return new DocumentSaveStage(receipt.StageToken, archiveId, artifact);
        }, token, operationId, NativeSaveDiagnosticStep.StageTemp);

    /// <inheritdoc />
    public Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) => RunAsync(async ct =>
    {
        ArgumentNullException.ThrowIfNull(stage);
        var entry = await OriginalEntryAsync(operationId, ct).ConfigureAwait(false);
        if (entry.ArchiveId != stage.ArchiveId || entry.Artifact != stage.Artifact || entry.StageToken != stage.Token)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var archive = await ReadArchiveAsync(stage.ArchiveId, ct).ConfigureAwait(false);
        var receipt = await transport.NativeArchiveStageAsync(new(artifacts.PrivateRoot, Root(archive), stage.ArchiveId,
            "Read", operationId, Describe(stage.Artifact)), ct).ConfigureAwait(false);
        if (receipt.StageToken != stage.Token) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return true;
    }, token, operationId, NativeSaveDiagnosticStep.VerifyTemp);

    /// <summary>Независимо читает фактический реальный файл по идентификатору и сравнивает точные байты с исходным защищённым подтверждением.</summary>
    /// <remarks>Archive is a fresh authorized SQL observation. Worker checks native ledger kind/root/token and original
    /// private evidence; it never copies a saved file, repairs metadata or treats disappearance of Temp as proof.</remarks>
    internal Task InspectAsync(DocumentSaveJournalEntry entry, NativeDocumentSaveArchive archive, CancellationToken token) => RunAsync(async ct =>
    {
        if (entry.ActorId != actorId || entry.Backend != DocumentSaveBackend.NativeArchive || entry.Identities is null ||
            entry.Artifact is null || entry.StageToken is null || archive.ActorId != actorId || archive.ArchiveId != entry.ArchiveId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (await OriginalEntryAsync(entry.OperationId, ct).ConfigureAwait(false) != entry)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var receipt = await transport.NativeArchiveStageAsync(new(artifacts.PrivateRoot, Root(archive), entry.ArchiveId,
            "Inspect", entry.OperationId, Describe(entry.Artifact), ImageId: entry.Identities.ImageId), ct).ConfigureAwait(false);
        if (receipt.StageToken != entry.StageToken) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return true;
    }, token, entry.OperationId, NativeSaveDiagnosticStep.InspectCanonical);

    /// <summary>Удаляет только исходную собственную запись Temp; окончательные серверные файлы не являются целями очистки.</summary>
    /// <remarks>Current root must match original sealed ledger. Changed/partial native file is retained. SQL loss or
    /// failed Temp cleanup prevents private evidence release. No disposal/expiry sweep or recursive delete exists.</remarks>
    public Task ReleaseAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        var entry = await OriginalEntryAsync(operationId, ct).ConfigureAwait(false);
        if (entry.Phase is not (DocumentSavePhase.Completed or DocumentSavePhase.Aborted))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (entry.Artifact is null) return true; // Журнал доказывает, что подготовка не достигла допуска этапа.
        int archiveId = entry.ArchiveId;
        var archive = await ReadArchiveAsync(archiveId, ct).ConfigureAwait(false);
        await transport.NativeArchiveStageAsync(new(artifacts.PrivateRoot, Root(archive), archiveId, "Delete", operationId), ct).ConfigureAwait(false);
        await artifacts.ReleaseAsync(operationId, ct).ConfigureAwait(false);
        return true;
    }, token, operationId, NativeSaveDiagnosticStep.ReleaseOwned);

    private async Task<DocumentSaveJournalEntry> OriginalEntryAsync(Guid operationId, CancellationToken token)
    {
        var entry = await journal.ReadAsync(operationId, token).ConfigureAwait(false);
        if (entry is null || entry.ActorId != actorId || entry.Backend != DocumentSaveBackend.NativeArchive)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        DocumentSaveJournalRules.Validate(entry);
        return entry;
    }

    private async Task<NativeDocumentSaveArchive> ReadArchiveAsync(int archiveId, CancellationToken token) =>
        await repository.ReadArchiveAsync(archiveId, actorId, token).ConfigureAwait(false) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);

    /// <summary>Использует исходный выбор настроенного локального или сетевого корня, отклоняя корни имитатора до допуска рабочего процесса.</summary>
    internal static string Root(NativeDocumentSaveArchive archive) => PrivateArchiveStageProtocol.ValidateNativeRoot(
        string.Equals(archive.Server, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? archive.LocalRoot : archive.NetworkRoot);

    internal static PrivateSaveArtifactDescriptor Describe(DocumentSaveArtifact artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate();
        return new(artifact.Token, artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
    }

    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token,
        Guid operationId, NativeSaveDiagnosticStep step)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, operationId);
        var watch = Stopwatch.StartNew(); string outcome = "Failed";
        try { NativeSaveDiagnosticEvents.Started(logger, operationId, step); } catch { }
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        bool entered = false;
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            var result = await operation(linked.Token).ConfigureAwait(false); outcome = "Completed"; return result;
        }
        catch (PrivateArchiveStageException error)
        {
            var issue = error.Code switch
            {
                "AccessDenied" => DocumentSaveIssue.Denied,
                "Conflict" => DocumentSaveIssue.Conflict,
                "Capacity" => DocumentSaveIssue.Busy,
                "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
                "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
                _ => DocumentSaveIssue.DependencyFailed
            };
            outcome = "Refused";
            if (((uint)error.HResult & 0xFFFF0000u) == 0x80070000u)
                try { NativeSaveDiagnosticEvents.Failed(logger, operationId, step, error.GetType().Name, error); } catch { }
            try { NativeSaveDiagnosticEvents.Refused(logger, operationId, step, issue); } catch { }
            throw new DocumentSaveOperationException(issue);
        }
        catch (ArgumentException) { outcome = "InvalidConfiguration"; throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable); }
        catch (OperationCanceledException) { outcome = deadline.IsCancellationRequested ? "TimedOut" : "Cancelled"; throw; }
        catch (DocumentSaveOperationException error)
        {
            outcome = "Refused"; try { NativeSaveDiagnosticEvents.Refused(logger, operationId, step, error.Issue); } catch { }
            throw;
        }
        catch (Exception error)
        { try { NativeSaveDiagnosticEvents.Failed(logger, operationId, step, error.GetType().Name, error); } catch { } throw; }
        finally
        {
            if (entered) gate.Release(); Interlocked.Decrement(ref waiting);
            try { NativeSaveDiagnosticEvents.Ended(logger, operationId, step, outcome, watch.ElapsedMilliseconds); } catch { }
        }
    }
}
