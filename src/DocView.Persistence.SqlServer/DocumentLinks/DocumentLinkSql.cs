namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 relation projections and read-only exact-row comparisons; original procedures own graph semantics.</summary>
/// <remarks>Used by native B11 link reads and original autocommit order/delete commands. No custom graph walk or
/// client graph locks remain. The separate shared-authority lock helper belongs to existing property/signature
/// transaction providers and does not introduce a transaction into native link operations.</remarks>
internal static class DocumentLinkSql
{
    internal const string Columns = """
        link.КодСвязиДокументов AS Id,link.КодДокументаОснования AS ParentId,link.КодДокументаВытекающего AS ChildId,
        link.КодПоляДокумента AS FieldId,link.ПорядокОснования AS ParentOrder,link.ПорядокВытекающего AS ChildOrder,
        link.Изменил AS ModifiedBy,link.Изменено AS ModifiedAt
        """;

    /// <summary>Existing property/signature provider helper; native link commands never use these transaction locks.</summary>
    internal const string SharedAuthorityLocks = """
        SELECT @PropertyLock=КодПапкиДокументов FROM dbo.ПапкиДокументов WITH(HOLDLOCK);
        SELECT @PropertyLock=КодПапкиДокументовОбщегоДоступа FROM dbo.ПапкиДокументовОбщийДоступ WITH(HOLDLOCK);
        """;

    /// <summary>Compares the exact captured selected row before its original mutation; separate observations are not atomic CAS.</summary>
    internal static string Compare(string prefix) => $$"""
        IF NOT EXISTS(SELECT 1 FROM dbo.СвязиДокументов WHERE КодСвязиДокументов=@{{prefix}}Id
          AND КодДокументаОснования=@{{prefix}}Parent AND КодДокументаВытекающего=@{{prefix}}Child
          AND ((КодПоляДокумента=@{{prefix}}Field) OR (КодПоляДокумента IS NULL AND @{{prefix}}Field IS NULL))
          AND ПорядокОснования=@{{prefix}}ParentOrder AND ПорядокВытекающего=@{{prefix}}ChildOrder
          AND Изменил=@{{prefix}}ModifiedBy AND Изменено=@{{prefix}}ModifiedAt)
          BEGIN SELECT 1 AS Outcome; RETURN; END;
        """;
}
