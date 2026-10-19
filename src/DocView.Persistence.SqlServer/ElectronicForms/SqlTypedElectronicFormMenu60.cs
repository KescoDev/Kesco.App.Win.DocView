using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Прежние связи типов и тип ответа, допускаемые при выборе документа, а не переходе страницы и возврате фокуса.</summary>
public sealed class SqlTypedElectronicFormMenu60(IDatabaseExecutor database) : ITypedElectronicFormMenuReader60
{
    private const string Language = """
        DECLARE @TypedMenuLanguage char(2);
        SELECT @TypedMenuLanguage=Язык FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @TypedMenuLanguage IS NULL RETURN;
        """;
    public async Task<TypedElectronicFormMenu60?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        if (context is SimulatorDocumentContext) return null;
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId };
        var (prelude, filter) = DocumentReadSql.For(context, values);
        var rows = await database.QueryAsync<SourceRow>("EForm.Menu.Source60", Language + prelude + $$"""
            SELECT d.КодТипаДокумента AS SourceTypeId,
              CONVERT(bit,CASE WHEN t.НаличиеФормы>0 AND NOT EXISTS(
                SELECT 1 FROM dbo.vwДокументыДанные e WHERE e.КодДокумента=d.КодДокумента) THEN 1 ELSE 0 END) AS CanAdd,
              a.КодТипаДокумента AS AnswerTypeId, COALESCE(CASE WHEN @TypedMenuLanguage='ru' THEN a.ТипДокумента ELSE a.TypeDoc END,N'') AS AnswerCaption, COALESCE(a.URL,N'') AS AnswerUrl
            FROM dbo.vwДокументы d JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=d.КодТипаДокумента
            LEFT JOIN dbo.ТипыДокументов a ON a.КодТипаДокумента=t.ТипОтвета
            WHERE d.КодДокумента=@DocumentId AND ({{filter}});
            """, values, token).ConfigureAwait(false);
        var source = rows.SingleOrDefault(); if (source is null) return null;
        var children = await database.QueryAsync<TargetRow>("EForm.Menu.Children60", Language + prelude + $$"""
            SELECT TOP (129) t.КодТипаДокумента AS TypeId, l.КодПоляДокумента AS FieldId,
              COALESCE(CASE WHEN @TypedMenuLanguage='ru' THEN t.ТипДокумента + N' ' + t.ТОписание ELSE t.TypeDoc + N' ' + t.TDescription END,N'') AS Caption,
              COALESCE(CASE WHEN @TypedMenuLanguage='ru' THEN N' (по полю ' + f.ПолеДокумента ELSE N' (field ' + f.ПолеДокументаEN END + N')',N'') AS FieldCaption, COALESCE(t.URL,N'') AS UrlTemplate
            FROM dbo.vwДокументы d
            JOIN dbo.СвязиТиповДокументов l ON l.КодТипаДокументаОснования=d.КодТипаДокумента
            JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=l.КодТипаДокументаВытекающего
            JOIN dbo.ПоляДокументов f ON f.КодПоляДокумента=l.КодПоляДокумента
            WHERE d.КодДокумента=@DocumentId AND ({{filter}})
            ORDER BY t.ТипДокумента,l.КодПоляДокумента;
            """, values, token).ConfigureAwait(false);
        if (children.Count > 128) throw new DocumentContentException("Слишком много типов вытекающих документов.");
        return new(documentId, source.SourceTypeId, source.CanAdd, children.Select(x => new TypedElectronicFormTarget60(
            x.TypeId, x.FieldId, x.Caption + x.FieldCaption, x.UrlTemplate)).ToArray(),
            source.AnswerTypeId is > 0 ? new(source.AnswerTypeId.Value, null, source.AnswerCaption, source.AnswerUrl) : null);
    }

    public async Task<bool> HasExistingChildAsync(DocumentReadContext context, int documentId, TypedElectronicFormTarget60 target, CancellationToken token)
    {
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId, ["TypeId"] = target.TypeId, ["FieldId"] = target.FieldId };
        var (prelude, filter) = DocumentReadSql.For(context, values);
        var rows = await database.QueryAsync<ExistingRow>("EForm.Menu.Existing60", prelude + $$"""
            SELECT CONVERT(bit,CASE WHEN EXISTS(
              SELECT 1 FROM dbo.vwДокументы d
              JOIN dbo.vwСвязиДокументов l ON l.КодДокументаОснования=d.КодДокумента
              JOIN dbo.vwДокументы child ON child.КодДокумента=l.КодДокументаВытекающего
              WHERE d.КодДокумента=@DocumentId AND ({{filter}})
                AND l.КодПоляДокумента=@FieldId AND child.КодТипаДокумента=@TypeId) THEN 1 ELSE 0 END) AS Present;
            """, values, token).ConfigureAwait(false);
        return rows.Single().Present;
    }

    private sealed record SourceRow(int SourceTypeId, bool CanAdd, int? AnswerTypeId, string AnswerCaption, string AnswerUrl);
    private sealed record TargetRow(int TypeId, int FieldId, string Caption, string FieldCaption, string UrlTemplate);
    private sealed record ExistingRow(bool Present);
}
