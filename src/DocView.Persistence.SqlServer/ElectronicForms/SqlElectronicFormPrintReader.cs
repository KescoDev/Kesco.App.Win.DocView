using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходная fn_ПечатныеФормы и фактическая версия электронных данных в области зафиксированного видимого документа.</summary>
/// <remarks>Reads only existing source/audit fields; no schema checks, artificial language/version or Email rights gate.</remarks>
public sealed class SqlElectronicFormPrintReader(INonTransactionalDatabaseExecutor database) : IElectronicFormPrintFactsReader
{
    private readonly SqlDocumentPropertyStore properties = new(database);
    /// <inheritdoc />
    public async Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int documentId, int actorId, CancellationToken token)
    {
        if (origin is SimulatorDocumentContext || documentId <= 0 || actorId <= 0) throw new ArgumentException("Native electronic-form identity required.");
        var before = await properties.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        if (before is null || before.ActorId != actorId || !before.HasElectronicData) return null;
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId }; var (prelude, filter) = DocumentReadSql.For(origin, values);
        var revisions = await database.QueryAsync<Revision>("ElectronicForm.Print.Revision", prelude + $$"""
            SELECT TOP (2) data.Изменено AS ModifiedAt,
            data.Изменил AS ModifiedBy
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.vwДокументыДанные data ON data.КодДокумента = d.КодДокумента
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}});
            """, values, token).ConfigureAwait(false);
        if (revisions.Count == 0) return null;
        if (revisions.Count != 1) throw new InvalidDataException("Ambiguous electronic-data revision.");
        // Действующая оболочка прежней системы не использовала docTypeID. Сохраняем точно пять полей функции и DocID.
        var templates = await database.QueryAsync<ElectronicFormPrintTemplate>("ElectronicForm.Print.Templates", """
            SELECT TOP (65) КодПечатнойФормы AS FormId,
            ПечатнаяФорма AS Name,
            URL AS Url,
            ТипПечати AS PrintType,
            РазмерБумаги AS PaperSize
            FROM fn_ПечатныеФормы (@DocID);
            """, new { DocID = documentId }, token).ConfigureAwait(false);
        var after = await properties.ReadAsync(origin, documentId, token).ConfigureAwait(false);
        var next = await database.QueryAsync<Revision>("ElectronicForm.Print.Revision", prelude + $$"""
            SELECT TOP (2) data.Изменено AS ModifiedAt,
            data.Изменил AS ModifiedBy
            FROM dbo.vwДокументы d
            INNER
            JOIN dbo.vwДокументыДанные data ON data.КодДокумента = d.КодДокумента
            WHERE d.КодДокумента = @DocumentId
            AND ({{filter}});
            """, values, token).ConfigureAwait(false);
        if (after is null || after.ActorId != actorId || !after.HasElectronicData || next.Count == 0) return null;
        if (!before.HasSameRevision(after) || next.Count != 1 || next[0] != revisions[0]) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var result = new ElectronicFormPrintFacts(origin, after, next[0].ModifiedAt, next[0].ModifiedBy, [.. templates]); result.Validate(); return result;
    }
    private sealed record Revision(DateTime ModifiedAt, int ModifiedBy);
}
