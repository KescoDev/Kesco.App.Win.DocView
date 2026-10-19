using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Общая связь ILogger проекта вокруг заимствованного реального транспорта без данных сообщений и конечных точек.</summary>
/// <remarks>Does not own or repeat transport work. Actual typed receipt and exception flow unchanged; no inferred delivery.</remarks>
public sealed partial class DiagnosedMailTransport(IMailTransport transport, ILogger<DiagnosedMailTransport> logger) : IMailTransport
{
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token) =>
        ObserveAsync(preparation.Preparation.Draft.IntentId, "Send", () => transport.SendAsync(preparation, token));
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) =>
        ObserveAsync(intentId, "Reconcile", () => transport.ReconcileAsync(intentId, actorId, token));
    private async ValueTask<DeliveryReceipt> ObserveAsync(Guid id, string action, Func<ValueTask<DeliveryReceipt>> operation)
    {
        using var correlation = DiagnosticOperationScope.Begin(logger, id);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { Started(logger, id, action); } catch { }
        try
        {
            var result = await operation().ConfigureAwait(false);
            try { Ended(logger, id, action, result.State, result.Issue, watch.ElapsedMilliseconds); } catch { }
            return result;
        }
        catch (Exception error)
        {
            try { Failed(logger, id, action, error.GetType().Name, error); } catch { }
            throw;
        }
    }
    [LoggerMessage(2380, LogLevel.Information, "Native mail {OperationId} started {Action}")]
    private static partial void Started(ILogger logger, Guid operationId, string action);
    [LoggerMessage(2381, LogLevel.Information, "Native mail {OperationId} ended {Action}; status {Status}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    private static partial void Ended(ILogger logger, Guid operationId, string action, DeliveryState status, DeliveryIssue issueCode, long elapsedMs);
    [LoggerMessage(2382, LogLevel.Error, "Native mail {OperationId} failed {Action}; type {ExceptionType}")]
    private static partial void Failed(ILogger logger, Guid operationId, string action, string exceptionType, Exception exception);
}
