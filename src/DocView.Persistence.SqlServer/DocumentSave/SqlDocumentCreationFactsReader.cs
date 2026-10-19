using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Текущие сведения нового документа из исходных представлений типов и лиц без создания документа и настроек.</summary>
/// <remarks>Used by B13 DocumentCreationReviewService on any context. CheckPersons retains its any-match
/// holding-current view, while country checks use the distinct original person view and unordered TOP1.
/// Independent read-committed observations are not a snapshot or dispatch authorization. DataAccess owns
/// connections, readers, finite deadlines and safe diagnostics; no retries, raw CSV or document text in SQL.</remarks>
public sealed class SqlDocumentCreationFactsReader(IDatabaseExecutor database) : IDocumentCreationFactsReader
{
    /// <inheritdoc />
    public async Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        ImmutableArray<int> people = input.EditablePersonIds;
        if (actorId <= 0 || input.Values.TypeId <= 0 || people.IsDefault || people.Length > 1024 ||
            people.Any(value => value <= 0) || people.Distinct().Count() != people.Length)
            throw new ArgumentException("Invalid creation fact identities.");
        token.ThrowIfCancellationRequested();
        try
        {
            var types = await database.QueryAsync<TypeRow>("Save.Creation.Type", """
                IF (
                    SELECT COUNT (*)
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()) <> 1
                RETURN;
                SELECT t.КодТипаДокумента AS TypeId,
                CONVERT (bit, CASE WHEN t.NameExist > 0 THEN 1
                    ELSE 0
                    END) AS HasCustomName
                FROM dbo.ТипыДокументов t
                WHERE t.КодТипаДокумента = @TypeId
                AND EXISTS (
                    SELECT 1
                    FROM Инвентаризация.dbo.Сотрудники
                    WHERE SID = SUSER_SID ()
                    AND КодСотрудника = @ActorId);
                """, new { TypeId = input.Values.TypeId, ActorId = actorId }, token).ConfigureAwait(false);
            if (types.Count == 0) return null;
            if (types.Count != 1 || types[0].TypeId != input.Values.TypeId) throw new InvalidDataException("Invalid creation type observation.");
            var type = types[0];
            if (people.IsEmpty) return new(type.TypeId, type.HasCustomName, false, false);
            var selected = new { PersonIds = people.ToArray() };
            var visible = await database.QueryAsync<int>("Save.Creation.Persons", """
                SELECT TOP (1) КодЛица
                FROM Справочники.dbo.vwЛицаХолдингаАктуальные
                WHERE КодЛица IN @PersonIds;
                """, selected, token).ConfigureAwait(false);
            if (visible.Count > 1 || visible.Any(value => value <= 0 || !people.Contains(value)))
                throw new InvalidDataException("Invalid creation person observation.");
            bool countryConfirmation = false;
            if (type.TypeId is 2283 or 2070 or 2071 or 2284)
            {
                var territories = await database.QueryAsync<int?>("Save.Creation.Country", """
                    SELECT TOP (1) КодТерритории
                    FROM Справочники.dbo.vwЛица
                    WHERE КодЛица IN @PersonIds
                    AND КодТерритории <> 188;
                    """, selected, token).ConfigureAwait(false);
                if (territories.Count > 1) throw new InvalidDataException("Invalid creation country observation.");
                int territory = territories.SingleOrDefault() ?? 0;
                countryConfirmation = type.TypeId is 2283 or 2070 ? territory is not (0 or 188) : territory == 0;
            }
            return new(type.TypeId, type.HasCustomName, visible.Count == 1, countryConfirmation);
        }
        catch (DatabaseFailureException) { throw new DocumentSaveOperationException(DocumentSaveIssue.DependencyFailed); }
    }

    /// <summary>Небольшое исходное сведение типа; названия, значения по умолчанию и сохранённые идентификаторы документов этот интерфейс не читает.</summary>
    private sealed record TypeRow(int TypeId, bool HasCustomName);
}
