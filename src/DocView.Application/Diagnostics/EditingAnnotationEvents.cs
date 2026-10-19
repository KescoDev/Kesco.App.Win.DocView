using Microsoft.Extensions.Logging;

namespace DocView.Application.Diagnostics;

/// <summary>Безопасные типизированные события отложенного просмотра аннотаций; содержимое, имена файлов и подписи авторов намеренно исключены.</summary>
/// <remarks>Infrastructure calls these through the common compliance-enabled logger. Operation scope supplies
/// correlation and numeric page identity. All values are bounded metadata/fixed outcome codes; no native object
/// or arbitrary exception message is destructured before file, console or mail publication.</remarks>
public static partial class EditingAnnotationEvents
{
    /// <summary>Записывает число сохранённых слоёв и ограничение непрозрачных возможностей, не раскрывая содержимого аннотаций.</summary>
    [LoggerMessage(2200, LogLevel.Debug, "Annotation inspection retained {Count} layers; opaque {Enabled}")]
    public static partial void Inspected(ILogger logger, int count, bool enabled);

    /// <summary>Записывает окончательный результат и время принадлежащей операции проверки; результат выбирается только из проверенных постоянных кодов.</summary>
    [LoggerMessage(2201, LogLevel.Information, "Annotation inspection ended {Outcome} in {ElapsedMs} ms")]
    public static partial void Ended(ILogger logger, string outcome, long elapsedMs);
}
