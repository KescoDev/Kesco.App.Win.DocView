using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Явная реализация устойчивого промежуточного сохранения в тестовом архиве, а не рабочий адаптер SQL и архива.</summary>
/// <remarks>Composition pins one archive identity and marked local/UNC or unique TEMP root. One active call
/// and sixteen waiting callers are bounded by an overall five-minute deadline including private retention;
/// cleanup has twenty seconds. Isolated workers reserve exact sources, copy/hash/flush and close handles.
/// Caller owns tasks. No dispatch, retry, source mutation, native checkpoint or automatic shutdown cleanup.</remarks>
public sealed class StandDocumentSaveStaging : IDocumentSaveStaging, IDocumentSaveStageVerifier
{
    private readonly ProcessDocumentSaveArtifactStore artifacts;
    private readonly EditingWorkerTransport transport;
    private readonly string privateRoot;
    private readonly string standRoot;
    private readonly int archiveId;
    // Protects this adapter's stage/verify/release order; worker lock protects durable ownership across processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Проверяет неизменную доверенную конфигурацию без ввода-вывода, настройки общих ресурсов, изменения ACL и доступа SQL.</summary>
    public StandDocumentSaveStaging(ProcessDocumentSaveArtifactStore artifacts, string workerExecutable,
        ILogger<StandDocumentSaveStaging> logger, int archiveId, string standRoot)
    {
        this.artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        if (archiveId <= 0) throw new ArgumentOutOfRangeException(nameof(archiveId));
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        this.archiveId = archiveId; this.standRoot = PrivateArchiveStageProtocol.ValidateStandRoot(standRoot);
        privateRoot = artifacts.PrivateRoot;
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Удерживает подготовку независимо от времени жизни временного поставщика до создания точного файла Temp стенда.</summary>
    /// <remarks>Existing sealed ownership is observed without re-copy; partial/lost response remains retained.
    /// A different requested archive is rejected before either private retention or stand IO.</remarks>
    public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token)
    {
        if (archiveId != this.archiveId) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var descriptor = Describe(operationId, artifact);
        return RunAsync(async ct =>
        {
            await artifacts.RetainAsync(operationId, artifact, ct).ConfigureAwait(false);
            var receipt = await transport.ArchiveStageAsync(new(privateRoot, standRoot, archiveId, "Copy", operationId, descriptor), ct).ConfigureAwait(false);
            return new DocumentSaveStage(receipt.StageToken, archiveId, artifact);
        }, TimeSpan.FromMinutes(5), token);
    }

    /// <summary>После перезапуска проверяет зафиксированный промежуточный файл по операции, точному артефакту, архиву и сохранённому токену.</summary>
    /// <remarks>Does not borrow a temporary editing provider, create new content or report server finalization.
    /// The standalone simulator uses this before dispatch/probe; a derived filename alone cannot pass.</remarks>
    public Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if (stage.ArchiveId != archiveId || stage.Token == Guid.Empty) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var descriptor = Describe(operationId, stage.Artifact);
        return RunAsync(async ct =>
        {
            var receipt = await transport.ArchiveStageAsync(new(privateRoot, standRoot, archiveId, "Read", operationId, descriptor), ct).ConfigureAwait(false);
            if (receipt.StageToken != stage.Token) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            return true;
        }, TimeSpan.FromMinutes(2), token);
    }

    /// <summary>Освобождает сначала точное владение стенда, затем закрытые подтверждения только по явной очистке координатора.</summary>
    /// <remarks>Changed configured root, malformed ownership, incomplete creation or IO failure prevents later
    /// private cleanup. Unknown dispatch must never call this method. There is no expiry/dispose sweep.</remarks>
    public Task ReleaseAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned operation is required.");
        return RunAsync(async ct =>
        {
            await transport.ArchiveStageAsync(new(privateRoot, standRoot, archiveId, "Delete", operationId), ct).ConfigureAwait(false);
            await artifacts.ReleaseAsync(operationId, ct).ConfigureAwait(false); return true;
        }, TimeSpan.FromSeconds(20), token);
    }

    /// <summary>Определяет только зафиксированный файл доверенного имитатора; потребитель обязан независимо проверить и прочитать его.</summary>
    internal string ResolveForServer(DocumentSaveStage stage)
    {
        if (stage.ArchiveId != archiveId || stage.Token == Guid.Empty) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return PrivateArchiveStageProtocol.Resolve(standRoot, stage.Token, Describe(stage.Token, stage.Artifact));
    }

    /// <summary>Сопоставляет проверенные скалярные сведения формата без выдачи путей и отпечатков как диагностики.</summary>
    private static PrivateSaveArtifactDescriptor Describe(Guid operationId, DocumentSaveArtifact artifact)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned operation is required.");
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate();
        return new(artifact.Token, artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
    }

    /// <summary>Управляет ограниченным допуском очереди до завершения зависимости; замкнутые ошибки сохраняют неопределённые подтверждения.</summary>
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, TimeSpan timeout, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17)
        { Interlocked.Decrement(ref waiting); throw new DocumentSaveOperationException(DocumentSaveIssue.Busy); }
        bool entered = false;
        using var limit = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try
        {
            await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true;
            return await operation(linked.Token).ConfigureAwait(false);
        }
        catch (PrivateArchiveStageException error) { throw Failure(error.Code); }
        catch (PrivateSaveArtifactException error) { throw Failure(error.Code); }
        catch (TimeoutException) { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && limit.IsCancellationRequested)
        { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (InvalidDataException) { throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt); }
        catch (IOException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }

    /// <summary>Отделяет классификацию файловой системы от исходных ошибок SQL; этот адаптер SQL не выполняет.</summary>
    private static DocumentSaveOperationException Failure(string code) => new(code switch
    {
        "Conflict" => DocumentSaveIssue.Conflict,
        "Capacity" => DocumentSaveIssue.Busy,
        "AccessDenied" => DocumentSaveIssue.Denied,
        "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
        "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
        _ => DocumentSaveIssue.DependencyFailed
    });
}
