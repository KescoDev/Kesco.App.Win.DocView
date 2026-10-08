using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Common cross-layer operation correlation using the project's standard ILogger scope.</summary>
/// <remarks>Only a diagnostic GUID is added. ExecutionContext propagates it through awaited provider/worker calls.
/// Logger failures cannot replace a business result; this wrapper neither owns the logger nor creates a pipeline.</remarks>
public sealed class DiagnosticOperationScope : IDisposable
{
    private readonly IDisposable? scope;
    private DiagnosticOperationScope(IDisposable? scope) => this.scope = scope;
    /// <summary>Begins a best-effort operation scope; caller disposes it after the actual asynchronous operation drains.</summary>
    public static DiagnosticOperationScope Begin(ILogger logger, Guid operationId)
    {
        try { return new(logger.BeginScope(new Dictionary<string, object> { ["OperationId"] = operationId })); }
        catch { return new(null); }
    }
    /// <summary>Adds an internal dependency-request GUID without replacing the parent business OperationId.</summary>
    public static DiagnosticOperationScope BeginRequest(ILogger logger, Guid requestId)
    {
        try { return new(logger.BeginScope(new Dictionary<string, object> { ["RequestId"] = requestId })); }
        catch { return new(null); }
    }
    /// <inheritdoc />
    public void Dispose() { try { scope?.Dispose(); } catch { } }
}
