using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 authorization for a DocumentNode's root and direct-link groups, reused by metadata, images and messages.</summary>
internal static class DocumentNodeSql
{
    /// <summary>Requires the current root/target views, then a captured direct relation rather than recursive or unrestricted visibility.</summary>
    internal const string Filter="""
        EXISTS(SELECT 1 FROM dbo.vwДокументы root WHERE root.КодДокумента=@RootDocumentId)
        AND (d.КодДокумента=@RootDocumentId OR EXISTS(SELECT 1 FROM dbo.vwСвязиДокументов link WHERE
          ((@Direction=0 OR @Direction=2) AND link.КодДокументаВытекающего=@RootDocumentId AND link.КодДокументаОснования=d.КодДокумента)
          OR ((@Direction=1 OR @Direction=2) AND link.КодДокументаОснования=@RootDocumentId AND link.КодДокументаВытекающего=d.КодДокумента)))
        """;
    /// <summary>Rejects unknown contexts before parameterized SQL composition.</summary>
    internal static void Parameters(DocumentNodeContext context,Dictionary<string,object?> values)
    {ArgumentOutOfRangeException.ThrowIfNegativeOrZero(context.RootDocumentId);if(!Enum.IsDefined(context.Direction))throw new ArgumentException("Unknown direction.");
     values["RootDocumentId"]=context.RootDocumentId;values["Direction"]=(int)context.Direction;}
}
