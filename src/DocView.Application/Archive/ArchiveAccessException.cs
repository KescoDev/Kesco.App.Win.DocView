namespace DocView.Application;

/// <summary>A database-neutral failure safe for presentation; the diagnostic reference correlates with infrastructure logs.</summary>
public sealed class ArchiveAccessException(string diagnosticReference, bool timedOut = false)
    : Exception(timedOut ? "Время ожидания архива истекло. Повторите обновление." : "Не удалось получить данные архива. Повторите обновление.")
{
    /// <summary>Opaque reference for locating the infrastructure error without exposing SQL details.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}
