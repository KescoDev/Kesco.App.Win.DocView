using DocView.Domain;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Read-only B08 chooser/saved scopes against original authorization views; fixture DML always rolls back.</summary>
[Collection("SQL stand")]
public sealed class SourceSearchSqlStandTests
{
    private static FoundCriteriaSearch Query(params int[] ids) => new([new DocumentIdsCriterion(ids)], FoundSearchMode.Replace);

    [SqlStandFact]
    public async Task AccountingUsesOnlyTheExplicitSeparateSimulatorDirectoryWithPagingAndLiteralFilter()
    {
        var accounting = new SqlDatabaseExecutor("Server=localhost;Database=DocView_Accounting_Sim;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.AccountingTests",
            NullLogger<SqlDatabaseExecutor>.Instance);
        Assert.Equal("AccountingDirectory-v1", Assert.Single(await accounting.QueryAsync<string>("Test.AccountingMarker",
            """
                SELECT CONVERT(nvarchar(100), value)

                FROM sys.extended_properties

                WHERE class = 0
                  AND name = N'DocViewSimulator';
                """, null, default)));
        var store = new SqlCatalogStore(FolderCreateSqlStandTests.Executor(), accounting);
        var first = await store.ReadLookupAsync(LookupKind.Accounting, "", new(0, 2), default);
        var second = await store.ReadLookupAsync(LookupKind.Accounting, "", new(2, 2), default);
        Assert.Equal(2, first.Items.Count); Assert.True(first.HasMore); Assert.Single(second.Items); Assert.False(second.HasMore);
        Assert.Equal(new[] { 910001, 910002, 910003 }, first.Items.Concat(second.Items).Select(x => x.Id).Order());
        Assert.Empty((await store.ReadLookupAsync(LookupKind.Accounting, "%_[]~", new(), default)).Items);
    }

    [SqlStandFact]
    public async Task AdHocSelectionDoesNotWriteFoundAndRequiresActualOperatorAtEachRead()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlSearchResultsReader(db);
        var found = new SqlFoundSearchStore(db); await found.SearchAsync(new([125], FoundSearchMode.Replace), default);
        var context = new AdHocQueryDocumentContext(1, Query(1, 2, 139));
        Assert.Equal(new[] { 1, 2 }, (await reader.ReadDocumentsAsync(context, new(), default)).Items.Select(x => x.DocumentId).Order());
        Assert.NotNull(await reader.ReadDetailsAsync(context, 1, default)); Assert.Null(await reader.ReadDetailsAsync(context, 139, default));
        Assert.Null(await reader.ReadDetailsAsync(new AdHocQueryDocumentContext(2, Query(1)), 1, default));
        Assert.Equal(125, Assert.Single((await found.ReadAsync(new(), default)).Items).DocumentId);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET SID = NULL
            WHERE КодСотрудника = 1;
            """);
        Assert.Null(await reader.ReadDetailsAsync(context, 1, default)); Assert.Empty((await reader.ReadDocumentsAsync(context, new(), default)).Items);
    }

    [SqlStandFact]
    public async Task LinkedPreviewChecksSourceMembershipDirectionAndCurrentRelationWithoutRequiringTargetInQuery()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlSearchResultsReader(db);
        await db.ExecuteAsync("""
            INSERT dbo.СвязиДокументов (КодДокументаОснования, КодДокументаВытекающего, ПорядокОснования, ПорядокВытекающего,
                Изменил, Изменено) VALUES (123, 124, 0, 0, 1, GETUTCDATE ());
            """);
        var origin = new AdHocQueryDocumentContext(1, Query(123));
        var related = new SearchLinkedPreviewContext(origin, 123, 124, CatalogLinkDirection.Results);
        Assert.Null(await reader.ReadDetailsAsync(origin, 124, default)); Assert.NotNull(await reader.ReadDetailsAsync(related, 124, default));
        Assert.Null(await reader.ReadDetailsAsync(new SearchLinkedPreviewContext(origin, 123, 124, CatalogLinkDirection.Bases), 124, default));
        Assert.Null(await reader.ReadDetailsAsync(new SearchLinkedPreviewContext(new(1, Query(125)), 123, 124, CatalogLinkDirection.Results), 124, default));
        await db.ExecuteAsync("""
            DELETE dbo.СвязиДокументов
            WHERE КодДокументаОснования = 123
            AND КодДокументаВытекающего = 124;
            """);
        Assert.Null(await reader.ReadDetailsAsync(related, 124, default));
    }

    [SqlStandFact]
    public async Task SavedSnapshotCannotReadAfterXmlChangesAndDoesNotUseFoundMembership()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlSearchResultsReader(db); var saved = new SqlSavedQueryStore(db);
        const string xml = "<Options><Option name='КодДокумента' value='123'/></Options>";
        var receipt = await saved.SaveAsync(new("DV-SOURCE-scope", xml), default);
        var snapshot = (await reader.ReadQueryAsync(1, receipt.Id!.Value, default))!;
        var context = new SavedQueryDocumentContext(1, snapshot, Query(123));
        Assert.Equal(123, Assert.Single((await reader.ReadDocumentsAsync(context, new(), default)).Items).DocumentId);
        Assert.Null(await reader.ReadQueryAsync(2, snapshot.Id, default));
        await db.ExecuteAsync("""
            UPDATE dbo.Запросы SET [XML] = @Xml
            WHERE КодЗапроса = @Id;
            """, new { Xml = xml + " ", snapshot.Id });
        Assert.Null(await reader.ReadDetailsAsync(context, 123, default)); Assert.Empty((await reader.ReadDocumentsAsync(context, new(), default)).Items);
    }

    [SqlStandFact]
    public async Task SavedLocateReturnsOneAuthorizedPageWithDeterministicDuplicateNameOrdering()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlSearchResultsReader(db);
        await db.ExecuteAsync("""
            DECLARE @Index int = 0;
            WHILE @Index < 230
            BEGIN
                INSERT dbo.Запросы (Запрос, КодСотрудника, [XML]) VALUES ('DV-SOURCE-' +
                    RIGHT ('000' + CONVERT (varchar (3), @Index), 3), 1, '<Options/>');
                SET @Index = @Index + 1;
            END;
            INSERT dbo.Запросы (Запрос, КодСотрудника, [XML]) VALUES ('DV-SOURCE-210', 1, '<Options/>'),
            ('DV-SOURCE-other', 2, '<Options/>');
            """);
        var ids = await db.QueryAsync<int>("Test.SourceLocate", """
            SELECT КодЗапроса
            FROM dbo.Запросы
            WHERE Запрос = 'DV-SOURCE-210'
            ORDER BY КодЗапроса
            """, null, default);
        Assert.Equal(2, ids.Count);
        foreach (int id in ids)
        {
            Assert.Equal(200, await reader.LocateQueryAsync(1, id, default));
            Assert.Null(await reader.LocateQueryAsync(2, id, default));
        }
        var page = await reader.ReadQueriesAsync(1, new(200), default);
        Assert.Equal(31, page.Items.Count); Assert.False(page.HasMore);
        Assert.Equal(ids, page.Items.Where(x => x.Name == "DV-SOURCE-210").Select(x => x.Id));
        Assert.Null(await reader.LocateQueryAsync(1, int.MaxValue, default));
    }
}
