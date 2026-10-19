using System.Diagnostics;

namespace DocView.Application;

/// <summary>Borrowed monotonic operation scope; diagnostic failures never replace business results.</summary>
public sealed class ManagementOperationSpan : IDisposable
{
    private static readonly AsyncLocal<Guid?> ambient = new();
    private readonly IManagementDiagnostics? diagnostics;
    private readonly Guid? previous;
    private readonly Guid id;
    private readonly string operation, stage;
    private readonly long started = Stopwatch.GetTimestamp();
    private bool ended;
    /// <summary>Correlation of the actual executing async flow.</summary>
    public static Guid? CurrentId => ambient.Value;
    /// <summary>Starts a measured span, optionally retaining an existing business operation identity.</summary>
    public ManagementOperationSpan(IManagementDiagnostics? diagnostics, string operation, string stage, Guid? operationId = null)
    {
        this.diagnostics = diagnostics; this.operation = operation; this.stage = stage;
        previous = ambient.Value; id = operationId ?? Guid.NewGuid(); ambient.Value = id;
        Publish(OperationOutcome.Active);
    }
    /// <summary>Publishes a terminal outcome once, without summing parallel children.</summary>
    public void End(OperationOutcome outcome)
    { if (ended) return; ended = true; Publish(outcome); }
    private void Publish(OperationOutcome outcome)
    { try { diagnostics?.PublishOperation(new(id, previous, operation, stage, outcome, Stopwatch.GetElapsedTime(started))); } catch { } }
    /// <inheritdoc />
    public void Dispose() { End(OperationOutcome.Error); ambient.Value = previous; }
    /// <summary>Measures an existing async boundary exactly once; never retries its action.</summary>
    public static async Task<T> RunAsync<T>(IManagementDiagnostics? diagnostics, string operation, string stage,
        Func<Task<T>> action)
    {
        using var span = new ManagementOperationSpan(diagnostics, operation, stage);
        try { var value = await action().ConfigureAwait(false); span.End(OperationOutcome.Success); return value; }
        catch (OperationCanceledException) { span.End(OperationOutcome.Cancelled); throw; }
        catch (TimeoutException) { span.End(OperationOutcome.Timeout); throw; }
    }
}
