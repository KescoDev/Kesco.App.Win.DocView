using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Отдельный серверный владелец файла сохранения; публикует неизменное окончательное содержимое без SQL и архивных вызовов.</summary>
/// <remarks>The simulator catalog must record dispatch intent before PublishAsync and bind its own identities
/// before reporting a document receipt. One active/sixteen waiting calls; five-minute overall publication,
/// two-minute observation, three-minute native inspection and twenty-second explicit removal deadlines include queue wait. Workers own
/// streams, hashing, durable records and cross-process locks. Caller owns tasks; no replay or expiry cleanup.</remarks>
public sealed class StandDocumentSaveFiles
{
    private readonly EditingWorkerTransport transport;
    private readonly string privateRoot;
    private readonly string standRoot;
    private readonly int archiveId;
    // Preserves this owner's finite file-operation order; durable worker lock coordinates other owners/processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Закрепляет доверенные помеченные стенд, архив и область закрытых артефактов без файлового ввода-вывода и SQL.</summary>
    public StandDocumentSaveFiles(ProcessDocumentSaveArtifactStore artifacts, string workerExecutable,
        ILogger<StandDocumentSaveFiles> logger, int archiveId, string standRoot)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        if (archiveId <= 0) throw new ArgumentOutOfRangeException(nameof(archiveId));
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        this.archiveId = archiveId; this.standRoot = PrivateArchiveStageProtocol.ValidateStandRoot(standRoot);
        privateRoot = artifacts.PrivateRoot;
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Публикует ровно уже защищённый промежуточный файл; прежняя неполная файловая попытка не продолжается.</summary>
    /// <remarks>Success means only canonical bytes/hash match. It is not a document/image identity,
    /// permission, finalization receipt or permission to reset native dirty state.</remarks>
    public Task PublishAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Copy"), TimeSpan.FromMinutes(5), token);

    /// <summary>Наблюдает точное сохранённое окончательное содержимое после перезапуска без открытия и повторения отправки.</summary>
    public Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Read"), TimeSpan.FromMinutes(2), token);

    /// <summary>Проверяет точные защищённое владение, байты, хеш и каждую страницу PDF/TIFF средствами формата до подтверждения содержимого.</summary>
    /// <remarks>Uses a separate read-only worker under this owner's file queue. No prepared copy, raster,
    /// SQL access or catalog publication; caller must still verify current catalog references and authorization.</remarks>
    internal Task<StoredDocumentInspection> InspectAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token)
    {
        var request = Request(operationId, stage, "Read");
        return RunOwnedAsync(ct => transport.ArchiveProbeAsync(request, ct), TimeSpan.FromMinutes(3), token);
    }

    /// <summary>Удаляет только точное окончательное содержимое операции после доказательства имитатором отсутствия ссылок.</summary>
    /// <remarks>Never use for unknown dispatch, while a catalog pointer still refers to it, or for stage cleanup.
    /// Missing ownership cannot grant permission to delete a file. Preparation/stage release is independent.</remarks>
    public Task RemoveUnreferencedAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token) =>
        RunAsync(Request(operationId, stage, "Delete"), TimeSpan.FromSeconds(20), token);

    /// <summary>Определяет доверенный окончательный путь только имитатора для независимого повторного открытия средствами формата после проверки.</summary>
    /// <remarks>No borrowed stream is returned. A path alone grants no ownership or rights and must not escape
    /// Infrastructure into the Application, Presentation or operational logging.</remarks>
    internal string ResolveForReopen(Guid operationId, DocumentSaveStage stage)
    {
        var request = Request(operationId, stage, "Read");
        return PrivateArchiveCommitProtocol.Resolve(standRoot, operationId, request.Artifact);
    }

    /// <summary>Сопоставляет только зафиксированные проверенные неизменные подтверждения, а не клиентский путь и идентичность реальной БД.</summary>
    private PrivateArchiveCommitRequest Request(Guid operationId, DocumentSaveStage stage, string action)
    {
        ArgumentNullException.ThrowIfNull(stage); stage.Artifact.Validate();
        if (stage.ArchiveId != archiveId || stage.Token == Guid.Empty || operationId == Guid.Empty)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var artifact = stage.Artifact;
        var descriptor = new PrivateSaveArtifactDescriptor(artifact.Token,
            artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
        var request = new PrivateArchiveCommitRequest(privateRoot, standRoot, archiveId, action, operationId, stage.Token, descriptor);
        PrivateArchiveCommitProtocol.Validate(request); return request;
    }

    /// <summary>Владеет допуском очереди, сроком и наблюдаемым завершением; неопределённость сохраняет все устойчивые записи и файлы.</summary>
    private Task RunAsync(PrivateArchiveCommitRequest request, TimeSpan timeout, CancellationToken token) =>
        RunOwnedAsync(ct => transport.ArchiveCommitAsync(request, ct), timeout, token);

    /// <summary>Упорядочивает владельцев файлов ограниченным допуском; управляет сроком и наблюдает всю задачу рабочего процесса.</summary>
    private async Task<T> RunOwnedAsync<T>(Func<CancellationToken, Task<T>> operation, TimeSpan timeout, CancellationToken token)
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
        catch (PrivateArchiveProbeException error)
        {
            throw new DocumentSaveOperationException(error.Code switch
            {
                "Conflict" => DocumentSaveIssue.Conflict,
                "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
                "AccessDenied" => DocumentSaveIssue.Denied,
                "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
                "Unsupported" => DocumentSaveIssue.CapabilityUnavailable,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }
        catch (PrivateArchiveCommitException error)
        {
            throw new DocumentSaveOperationException(error.Code switch
            {
                "Conflict" => DocumentSaveIssue.Conflict,
                "Incomplete" => DocumentSaveIssue.ReconciliationRequired,
                "Capacity" => DocumentSaveIssue.Busy,
                "AccessDenied" => DocumentSaveIssue.Denied,
                "IntegrityViolation" => DocumentSaveIssue.InvalidReceipt,
                _ => DocumentSaveIssue.DependencyFailed
            });
        }
        catch (TimeoutException) { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && limit.IsCancellationRequested)
        { throw new DocumentSaveOperationException(DocumentSaveIssue.TimedOut); }
        catch (InvalidDataException) { throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt); }
        catch (IOException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
