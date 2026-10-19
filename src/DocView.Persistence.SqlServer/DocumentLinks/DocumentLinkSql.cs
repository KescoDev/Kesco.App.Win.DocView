namespace DocView.Persistence.SqlServer;

/// <summary>Представления связей SQL 2008 R2 и сравнение точных строк чтением; правила графа принадлежат исходным процедурам.</summary>
/// <remarks>Used by native B11 link reads and original autocommit order/delete commands. No custom graph walk or
/// client graph locks remain. Property/signature/link preflights are read-only and preserve original command boundaries.</remarks>
internal static class DocumentLinkSql
{
    internal const string Columns = """
        link.КодСвязиДокументов AS Id,link.КодДокументаОснования AS ParentId,link.КодДокументаВытекающего AS ChildId,
        link.КодПоляДокумента AS FieldId,link.ПорядокОснования AS ParentOrder,link.ПорядокВытекающего AS ChildOrder,
        link.Изменил AS ModifiedBy,link.Изменено AS ModifiedAt
        """;

    /// <summary>Сравнивает точную зафиксированную выбранную строку до исходного изменения; отдельные наблюдения не являются атомарным сравнением с заменой.</summary>
    internal static string Compare(string prefix) => $$"""
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.СвязиДокументов
            WHERE КодСвязиДокументов = @{{prefix}}Id
            AND КодДокументаОснования = @{{prefix}}Parent
            AND КодДокументаВытекающего = @{{prefix}}Child
            AND ((КодПоляДокумента = @{{prefix}}Field)
                OR (КодПоляДокумента IS NULL
                    AND @{{prefix}}Field IS NULL))
            AND ПорядокОснования = @{{prefix}}ParentOrder
            AND ПорядокВытекающего = @{{prefix}}ChildOrder
            AND Изменил = @{{prefix}}ModifiedBy
            AND Изменено = @{{prefix}}ModifiedAt)
        BEGIN
            SELECT 1 AS Outcome;
            RETURN;
        END;
        """;
}
