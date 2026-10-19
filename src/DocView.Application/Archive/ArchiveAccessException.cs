namespace DocView.Application;

/// <summary>Не зависящая от СУБД ошибка, безопасная для отображения; диагностическая ссылка связывает её с журналом инфраструктуры.</summary>
public sealed class ArchiveAccessException(string diagnosticReference, bool timedOut = false)
    : Exception(timedOut ? "Время ожидания архива истекло. Повторите обновление." : "Не удалось получить данные архива. Повторите обновление.")
{
    /// <summary>Непрозрачная ссылка для поиска ошибки инфраструктуры без раскрытия подробностей SQL.</summary>
    public string DiagnosticReference { get; } = diagnosticReference;
}
