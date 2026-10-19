using System.Text;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Закрытый интерфейс непрозрачных метаданных отдельного сохранения, изолированный от рабочих журналов и SQL.</summary>
/// <remarks>The business owner must validate stand binding, identities, rights and transitions before/after this port.
/// One active/32waiting jobs, thirty-second overall queue/process deadline; worker has ten seconds plus observed
/// teardown. Full-record digest closes cross-process publication races. Unknown completion never retries writes.
/// No production save/checkpoint permission is created, and no metadata reaches logging.</remarks>
internal sealed class ProcessStandSaveCatalog
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string root;
    private readonly EditingWorkerTransport transport;
    // Bounds process demand for this owner; the worker's durable root lock protects all cooperating owners.
    private readonly SemaphoreSlim gate = new(1, 1);
    private int waiting;

    /// <summary>Фиксирует доверенную закрытую конфигурацию; весь ввод-вывод отметок, ACL и файлов выполняется изолированным рабочим процессом.</summary>
    internal ProcessStandSaveCatalog(string workerExecutable, ILogger logger, string? root = null)
    {
        if (!Path.IsPathFullyQualified(workerExecutable)) throw new ArgumentException("Use a trusted absolute worker executable.");
        this.root = PrivateStandCatalogProtocol.ValidateRoot(root ?? PrivateStandCatalogProtocol.DefaultRoot);
        transport = new(workerExecutable, logger ?? throw new ArgumentNullException(nameof(logger)));
    }

    /// <summary>Наблюдает один полный снимок UTF-8 и хеш либо отсутствие; вызывающая сторона владеет предметной проверкой и ожидаемой задачей.</summary>
    internal Task<StandSaveCatalogSnapshot?> ReadAsync(CancellationToken token) => RunAsync(async ct =>
    {
        var reply = await transport.StandCatalogAsync(new(root, "Read", Guid.NewGuid()), ct).ConfigureAwait(false);
        return reply.PayloadBase64 is null ? null : new StandSaveCatalogSnapshot(Utf8.GetString(PrivateStandCatalogProtocol.DecodePayload(reply.PayloadBase64)), reply.Sha256!);
    }, token);

    /// <summary>Публикует непрозрачный ограниченный снимок UTF-8 относительно точного прежнего хеша; NULL требует отсутствующий каталог.</summary>
    /// <remarks>Missing acknowledgement leaves publication unknown. The caller must reread exact catalog state,
    /// never blindly retry, merge or infer authority from a surviving file. Business transitions stay caller-owned.</remarks>
    internal Task WriteAsync(string record, string? expectedSha256, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (Utf8.GetByteCount(record) is < 1 or > PrivateStandCatalogProtocol.MaximumPayloadBytes ||
            !PrivateStandCatalogProtocol.IsDigest(expectedSha256, allowNull: true)) throw new ArgumentException("Invalid private catalog publication.");
        return RunAsync(async ct =>
        {
            // Выделяем закодированные байты только после ограниченного допуска; задания очереди сохраняют неизменяемую строку вызывающего.
            string payload = Convert.ToBase64String(Utf8.GetBytes(record));
            _ = await transport.StandCatalogAsync(new(root, "Write", Guid.NewGuid(), payload, expectedSha256), ct).ConfigureAwait(false);
            return true;
        }, token);
    }

    /// <summary>Управляет ограниченными допуском и сроком и наблюдает завершение процесса в рабочем контексте без зависимостей интерфейса.</summary>
    private async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken token)
    {
        if (Interlocked.Increment(ref waiting) > 33) { Interlocked.Decrement(ref waiting); throw new PrivateStandCatalogException("Capacity"); }
        bool entered = false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        try { await gate.WaitAsync(linked.Token).ConfigureAwait(false); entered = true; return await operation(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new TimeoutException("Private simulator catalog deadline elapsed."); }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}

/// <summary>Неизменное непрозрачное наблюдение во владении инфраструктуры; предметный владелец проверяет закрытое содержимое.</summary>
internal sealed record StandSaveCatalogSnapshot(string Record, string Sha256)
{
    /// <summary>Предотвращает случайное раскрытие метаданных и хеша стандартным журналированием и подстановкой исключения в строку.</summary>
    public override string ToString() => nameof(StandSaveCatalogSnapshot);
}
