using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Владеет ограниченными наблюдаемыми независимыми чтениями прав и причины и допуском, где причина предшествует единственному аудиту.</summary>
/// <remarks>Reusable by future A composition, not wired to UI or output. Ports/logger are borrowed; calls may overlap
/// with local state only. Caller owns each returned task. Linked deadlines propagate without abandoning started work,
/// requiring ports to respect cancellation and their native finite timeouts. No cache, retry, registry or DB lock.
/// A confirmed admitted audit survives late cancellation; any unclassified post-writer-entry uncertainty is Unknown.</remarks>
public sealed class DocumentReleaseAdmission
{
    private readonly IDocumentReleaseRightsReader rights;
    private readonly IDocumentReleaseReasonProjector reasons;
    private readonly IArchiveDownloadAuditWriter audits;
    private readonly ILogger<DocumentReleaseAdmission> logger;
    private readonly TimeSpan timeout;

    /// <summary>Настраивает заимствованные интерфейсы и единый конечный срок каждого чтения либо всей попытки причины и аудита.</summary>
    public DocumentReleaseAdmission(IDocumentReleaseRightsReader rights, IDocumentReleaseReasonProjector reasons,
        IArchiveDownloadAuditWriter audits, ILogger<DocumentReleaseAdmission> logger, TimeSpan? operationTimeout = null)
    {
        this.rights = rights ?? throw new ArgumentNullException(nameof(rights));
        this.reasons = reasons ?? throw new ArgumentNullException(nameof(reasons));
        this.audits = audits ?? throw new ArgumentNullException(nameof(audits));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        timeout = operationTimeout ?? TimeSpan.FromSeconds(10);
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(operationTimeout), "Invalid release deadline.");
    }

    /// <summary>Наблюдает положительный архивный идентификатор или явный null для несохранённого источника; права не кэширует.</summary>
    public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadRightsAsync(int? documentId,
        CancellationToken token = default) => ReadAsync("Rights", ct => documentId is <= 0
            ? Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(DocumentReleaseIssue.InvalidInput))
            : rights.ReadAsync(documentId, ct), token);

    /// <summary>Преобразует точную зафиксированную причину без журналирования текста и без резервного использования исходного текста.</summary>
    public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectReasonAsync(string rawReason,
        CancellationToken token = default) => ReadAsync("Reason", async ct =>
        {
            if (!ValidRawReason(rawReason)) return DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseIssue.InvalidInput);
            var result = await reasons.ProjectAsync(rawReason, ct).ConfigureAwait(false);
            return result?.Value is { } value && value.RawValue != rawReason
                ? DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(DocumentReleaseIssue.ProtocolFailure) : result!;
        }, token);

    /// <summary>Преобразует причину, затем однократно пытается выполнить исходный архивный аудит; не выводит файл и не подготавливает отметку.</summary>
    /// <remarks>Invalid headers and failed reason reads prevent dispatch. Cancellation before audit preserves caller
    /// cancellation; after possible dispatch it is a typed uncertainty, never rollback. Actual Admitted is retained.
    /// Audit directory is the trusted captured directory, not inferred/normalized from a logical filename here.</remarks>
    public async Task<DocumentReleaseAuditResult> AdmitArchiveAsync(int documentId, int imageId, string machineName,
        string destinationDirectory, string rawReason, CancellationToken token = default)
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); var operationId = Guid.NewGuid(); var issue = DocumentReleaseIssue.ExecutionFailure;
        var status = DocumentReleaseAuditStatus.Failed; var enteredWriter = false;
        Log("Audit", operationId, "Started", DocumentReleaseIssue.None, 0);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            if (documentId <= 0 || imageId <= 0 || string.IsNullOrWhiteSpace(machineName) ||
                machineName.Length > DocumentReleaseAuditRequest.MaximumMachineLength ||
                string.IsNullOrWhiteSpace(destinationDirectory) || destinationDirectory.Length > DocumentReleaseAuditRequest.MaximumDirectoryLength ||
                !ValidRawReason(rawReason)) return Finish(DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.InvalidInput));
            var projection = await reasons.ProjectAsync(rawReason, linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            if (projection is null) return Finish(DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.ProtocolFailure));
            if (!projection.Succeeded) return Finish(DocumentReleaseAuditResult.Failed(projection.Issue));
            if (projection.Value!.RawValue != rawReason) return Finish(DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.ProtocolFailure));
            var request = new DocumentReleaseAuditRequest(documentId, imageId, machineName, destinationDirectory, projection.Value);
            if (!request.IsValid) return Finish(DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.ProtocolFailure));
            linked.Token.ThrowIfCancellationRequested(); enteredWriter = true;
            var result = await audits.WriteAsync(request, linked.Token).ConfigureAwait(false)
                ?? DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.ProtocolFailure);
            // Подтверждённая запись сохраняется, даже если вызывающий или срок отменены после её подтверждения.
            if (result.Status != DocumentReleaseAuditStatus.Admitted && result.Issue == DocumentReleaseIssue.Cancelled &&
                !token.IsCancellationRequested && deadline.IsCancellationRequested)
                result = result.Status == DocumentReleaseAuditStatus.Unknown
                    ? DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.TimedOut) : DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.TimedOut);
            return Finish(result);
        }
        catch (OperationCanceledException) when (!enteredWriter && token.IsCancellationRequested)
        { issue = DocumentReleaseIssue.Cancelled; throw new OperationCanceledException(token); }
        catch (OperationCanceledException)
        {
            var cancelled = token.IsCancellationRequested ? DocumentReleaseIssue.Cancelled :
                deadline.IsCancellationRequested ? DocumentReleaseIssue.TimedOut : DocumentReleaseIssue.ExecutionFailure;
            return Finish(enteredWriter ? DocumentReleaseAuditResult.Unknown(cancelled) : DocumentReleaseAuditResult.Failed(cancelled));
        }
        catch (Exception)
        { return Finish(enteredWriter ? DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.ExecutionFailure) : DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.ExecutionFailure)); }
        finally { Log("Audit", operationId, status.ToString(), issue, watch.ElapsedMilliseconds); }

        DocumentReleaseAuditResult Finish(DocumentReleaseAuditResult result) { status = result.Status; issue = result.Issue; return result; }
    }

    /// <summary>Наблюдает фактическую задачу чтения при отмене и истечении срока, записывая только безопасное завершение.</summary>
    private async Task<DocumentReleaseReadResult<T>> ReadAsync<T>(string operation,
        Func<CancellationToken, Task<DocumentReleaseReadResult<T>>> read, CancellationToken token) where T : class
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var watch = Stopwatch.StartNew(); var operationId = Guid.NewGuid(); var issue = DocumentReleaseIssue.ExecutionFailure;
        Log(operation, operationId, "Started", DocumentReleaseIssue.None, 0);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var result = await read(linked.Token).ConfigureAwait(false);
            linked.Token.ThrowIfCancellationRequested();
            result ??= DocumentReleaseReadResult<T>.Failed(DocumentReleaseIssue.ProtocolFailure);
            issue = result.Issue; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { issue = DocumentReleaseIssue.Cancelled; throw new OperationCanceledException(token); }
        catch (OperationCanceledException)
        { issue = deadline.IsCancellationRequested ? DocumentReleaseIssue.TimedOut : DocumentReleaseIssue.ExecutionFailure; return DocumentReleaseReadResult<T>.Failed(issue); }
        catch (Exception) { issue = DocumentReleaseIssue.ExecutionFailure; return DocumentReleaseReadResult<T>.Failed(issue); }
        finally { Log(operation, operationId, issue == DocumentReleaseIssue.None ? "Completed" : "Failed", issue, watch.ElapsedMilliseconds); }
    }

    private static bool ValidRawReason(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= 2;

    /// <summary>Изолирует ошибки журнала; произвольные значения поставщика и ввода и цепочки исключений не передаются.</summary>
    private void Log(string operation, Guid operationId, string outcome, DocumentReleaseIssue issue, long elapsed)
    {
        try
        {
            logger.Log(issue == DocumentReleaseIssue.None ? LogLevel.Information : LogLevel.Warning,
                "Release primitive {Primitive}: {OperationId}; {Outcome}; {Issue}; elapsed {ElapsedMs} ms; thread {ThreadId}",
                operation, operationId, outcome, issue, elapsed, Environment.CurrentManagedThreadId);
        }
        catch (Exception) { /* Журналирование не может подменить исход собственной зависимости или отмену. */ }
    }
}
