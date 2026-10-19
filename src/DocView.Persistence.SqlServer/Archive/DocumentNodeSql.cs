using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Проверка доступа SQL 2008 R2 к корню DocumentNode и группам прямых связей, общая для метаданных, изображений и сообщений.</summary>
internal static class DocumentNodeSql
{
    /// <summary>Требует текущие представления корня и цели, затем зафиксированную прямую связь вместо рекурсивной и неограниченной видимости.</summary>
    internal const string Filter="""
        EXISTS(SELECT 1 FROM dbo.vwДокументы root WHERE root.КодДокумента=@RootDocumentId)
        AND (d.КодДокумента=@RootDocumentId OR EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов link WHERE
          ((@Direction=0 OR @Direction=2) AND link.КодДокументаВытекающего=@RootDocumentId AND link.КодДокументаОснования=d.КодДокумента)
          OR ((@Direction=1 OR @Direction=2) AND link.КодДокументаОснования=@RootDocumentId AND link.КодДокументаВытекающего=d.КодДокумента)))
        """;
    /// <summary>Отклоняет неизвестные контексты до построения параметризованного SQL.</summary>
    internal static void Parameters(DocumentNodeContext context,Dictionary<string,object?> values)
    {ArgumentOutOfRangeException.ThrowIfNegativeOrZero(context.RootDocumentId);if(!Enum.IsDefined(context.Direction))throw new ArgumentException("Unknown direction.");
     values["RootDocumentId"]=context.RootDocumentId;values["Direction"]=(int)context.Direction;}
}
