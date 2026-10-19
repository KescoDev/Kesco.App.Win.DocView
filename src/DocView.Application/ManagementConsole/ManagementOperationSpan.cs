using System.Diagnostics;

namespace DocView.Application;

/// <summary>Заимствованная монотонная область операции; ошибки диагностики не заменяют предметный результат.</summary>
public sealed class ManagementOperationSpan : IDisposable
{
    private static readonly AsyncLocal<Guid?> ambient = new();
    private readonly IManagementDiagnostics? diagnostics;
    private readonly Guid? previous;
    private readonly Guid id;
    private readonly string operation, stage;
    private readonly long started = Stopwatch.GetTimestamp();
    private bool ended;
    /// <summary>Связь фактически выполняющегося асинхронного потока.</summary>
    public static Guid? CurrentId => ambient.Value;
    /// <summary>Начинает измеряемый интервал, при необходимости сохраняя существующий идентификатор предметной операции.</summary>
    public ManagementOperationSpan(IManagementDiagnostics? diagnostics, string operation, string stage, Guid? operationId = null)
    {
        this.diagnostics = diagnostics; this.operation = operation; this.stage = stage;
        previous = ambient.Value; id = operationId ?? Guid.NewGuid(); ambient.Value = id;
        Publish(OperationOutcome.Active);
    }
    /// <summary>Однократно выдаёт окончательный результат без суммирования параллельных дочерних работ.</summary>
    public void End(OperationOutcome outcome)
    { if (ended) return; ended = true; Publish(outcome); }
    private void Publish(OperationOutcome outcome)
    { try { diagnostics?.PublishOperation(new(id, previous, operation, stage, outcome, Stopwatch.GetElapsedTime(started))); } catch { } }
    /// <inheritdoc />
    public void Dispose() { End(OperationOutcome.Error); ambient.Value = previous; }
    /// <summary>Ровно один раз измеряет существующую асинхронную границу; действие не повторяет.</summary>
    public static async Task<T> RunAsync<T>(IManagementDiagnostics? diagnostics, string operation, string stage,
        Func<Task<T>> action)
    {
        using var span = new ManagementOperationSpan(diagnostics, operation, stage);
        try { var value = await action().ConfigureAwait(false); span.End(OperationOutcome.Success); return value; }
        catch (OperationCanceledException) { span.End(OperationOutcome.Cancelled); throw; }
        catch (TimeoutException) { span.End(OperationOutcome.Timeout); throw; }
    }
}
