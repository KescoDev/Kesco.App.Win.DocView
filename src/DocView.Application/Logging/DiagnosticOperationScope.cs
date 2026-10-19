using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Общая межслойная связь операций через стандартную область ILogger проекта.</summary>
/// <remarks>Only a diagnostic GUID is added. ExecutionContext propagates it through awaited provider/worker calls.
/// Logger failures cannot replace a business result; this wrapper neither owns the logger nor creates a pipeline.</remarks>
public sealed class DiagnosticOperationScope : IDisposable
{
    private readonly IDisposable? scope;
    private DiagnosticOperationScope(IDisposable? scope) => this.scope = scope;
    /// <summary>Начинает область операции по возможности; вызывающая сторона освобождает её после фактического завершения асинхронной операции.</summary>
    public static DiagnosticOperationScope Begin(ILogger logger, Guid operationId)
    {
        try { return new(logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = operationId })); }
        catch { return new(null); }
    }
    /// <summary>Добавляет внутренний GUID запроса зависимости без замены родительского предметного OperationId.</summary>
    public static DiagnosticOperationScope BeginRequest(ILogger logger, Guid requestId)
    {
        try { return new(logger.BeginScope(new Dictionary<string, object> { ["RequestId"] = requestId })); }
        catch { return new(null); }
    }
    /// <inheritdoc />
    public void Dispose() { try { scope?.Dispose(); } catch { } }
}
