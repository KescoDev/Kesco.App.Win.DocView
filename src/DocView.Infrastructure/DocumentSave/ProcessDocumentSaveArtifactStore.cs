using DocView.Domain;
using DocView.Application;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Отдельный владелец устойчивых файлов промежуточного сохранения и восстановления; завершение временного поставщика редактора их не стирает.</summary>
/// <remarks>Composition supplies a trusted worker/root/provider. One active operation and sixteen waiting calls
/// bound processes; a two-minute queue/operation deadline includes source reader reservation. The caller owns
/// the returned task. No automatic replay, source deletion, SQL/archive completion or dirty reset is performed.
/// Files stay until explicit ReleaseAsync after the coordinator records proven abort/required completion.</remarks>
public sealed class ProcessDocumentSaveArtifactStore : IDurableDocumentSaveArtifactVerifier
{
    private readonly Func<ProcessEditingArtifactProvider> source;
    private readonly string root;
    private readonly EditingWorkerTransport transport;
    // Serializes this store's copy/read/delete admission; the worker separately locks the root across processes.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Доверенная область файловой системы, общая только с промежуточным хранением стенда; не путь Presentation и Application.</summary>
    internal string PrivateRoot => root;

    /// <summary>Проверяет доверенную конфигурацию без создания папок и обращения к источнику в контексте вызывающей стороны.</summary>
    public ProcessDocumentSaveArtifactStore(ProcessEditingArtifactProvider source, string workerExecutable,
        ILogger<ProcessDocumentSaveArtifactStore> logger, string? root = null)
        : this(() => source, workerExecutable, logger, root)
    { ArgumentNullException.ThrowIfNull(source); }

    /// <summary>Разрывает только цикл подключения закрытого стенда; среда связывает поставщика до предоставления задач.</summary>
    /// <remarks>Read/verify/delete depend solely on persisted private ownership and never call the accessor.
    /// The accessor is stable after synchronous composition, not a mutable dependency or native fallback.</remarks>
    internal static ProcessDocumentSaveArtifactStore CreateDeferred(Func<ProcessEditingArtifactProvider> source,
        string workerExecutable, ILogger<ProcessDocumentSaveArtifactStore> logger, string? root = null) =>
        new(source, workerExecutable, logger, root);

    private ProcessDocumentSaveArtifactStore(Func<ProcessEditingArtifactProvider> source, string workerExecutable,
        ILogger<ProcessDocumentSaveArtifactStore> logger, string? root)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        this.root = PrivateSaveArtifactProtocol.ValidateRoot(root ?? PrivateSaveArtifactProtocol.DefaultRoot);
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Копирует точный подготовленный артефакт поставщика в устойчивое закрытое хранилище; неопределённость сохраняет частичные подтверждения.</summary>
    public Task RetainAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token) => RunAsync(async ct =>
    {
        _ = Descriptor(operationId, artifact);
        await source().RetainSaveArtifactAsync(root, operationId, artifact, ct).ConfigureAwait(false);
    }, token);

    /// <summary>Независимо проверяет точный сохранённый артефакт, в том числе после закрытия временного поставщика источника.</summary>
    public Task VerifyAsync(Guid operationId, DocumentSaveArtifact artifact, CancellationToken token) => RunAsync(async ct =>
    {
        await transport.SaveArtifactAsync(new(root, "Read", operationId, Descriptor(operationId, artifact)), ct).ConfigureAwait(false);
    }, token);

    /// <summary>Независимо проверяет, затем копирует точный устойчивый сопутствующий файл в новый защищённый рабочий источник поставщика.</summary>
    /// <remarks>The store gate excludes local deletion during the bounded preparation. Cross-process loss or
    /// replacement fails the provider's bytes/pages/hash checks; the caller receives no partial or foreign lease.
    /// Caller owns the returned lease. Durable file ownership never transfers to the temporary provider.</remarks>
    internal async Task<DocView.Application.IEditingArtifactLease> OpenCompanionAsync(Guid operationId,
        DocumentSaveArtifact artifact, CancellationToken token)
    {
        DocView.Application.IEditingArtifactLease? result = null;
        await RunAsync(async ct =>
        {
            var descriptor = Descriptor(operationId, artifact);
            await transport.SaveArtifactAsync(new(root, "Read", operationId, descriptor), ct).ConfigureAwait(false);
            result = await source().OpenSaveCompanionAsync(PrivateSaveArtifactProtocol.Resolve(root, operationId, descriptor), artifact, ct).ConfigureAwait(false);
        }, token).ConfigureAwait(false);
        return result ?? throw new InvalidDataException("Companion copy did not transfer its lease.");
    }

    /// <summary>Удаляет только доказанно принадлежащие операции устойчивые файл и запись; неизвестная отправка не должна вызывать удаление.</summary>
    /// <remarks>Missing file is idempotent cleanup only with validated ownership; incomplete creation evidence
    /// or malformed ownership refuses deletion. There is no automatic dispose/expiry cleanup of unresolved saves.</remarks>
    public Task ReleaseAsync(Guid operationId, CancellationToken token) => RunAsync(async ct =>
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned save operation is required.");
        await transport.SaveArtifactAsync(new(root, "Delete", operationId), ct).ConfigureAwait(false);
    }, token);

    /// <summary>Предоставляет доверенному адаптеру промежуточного хранения вычисленную закрытую цель, а не путь интерфейса и слоя приложения.</summary>
    /// <remarks>The consumer must await VerifyAsync and retain its physical source through its own bounded copy job.
    /// A derived path alone is not an open handle, ownership transfer, physical receipt or permission to delete.</remarks>
    internal string ResolveForStaging(Guid operationId, DocumentSaveArtifact artifact) =>
        PrivateSaveArtifactProtocol.Resolve(root, operationId, Descriptor(operationId, artifact));

    /// <summary>Сопоставляет только проверенные неизменные скалярные подтверждения; SHA и токен остаются закрытыми и не журналируются.</summary>
    private static PrivateSaveArtifactDescriptor Descriptor(Guid operationId, DocumentSaveArtifact artifact)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An owned save operation is required.");
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate();
        return new(artifact.Token, artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF", artifact.Pages, artifact.Bytes, artifact.Sha256);
    }

    /// <summary>Ограничивает ожидающие вызовы и задаёт конечный срок до запуска первого процесса и зависимости.</summary>
    private async Task RunAsync(Func<CancellationToken, Task> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 17) { Interlocked.Decrement(ref waiting); throw new IOException("Private artifact queue is full."); }
        bool entered = false;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; await operation(linked.Token).ConfigureAwait(false); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
