using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B10 SQL2022 mapping/authority integration on rollback-only data with the original schema/triggers.</summary>
[Collection("SQL stand")]
public sealed class DocumentViewerContentSqlStandTests
{
    [SqlStandFact]
    public async Task NonMainImageMapsCompleteAuditAndRotationWithoutReplacingIdentity()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlDocumentContentReader(db, Environment.MachineName); var scope = new WorkDocumentContext(new(1));
        var before = await reader.ReadAsync(scope, 125, default); Assert.NotNull(before); Assert.NotEmpty(before.Images);
        int added = Assert.Single(await db.QueryAsync<int>("Test.ContentExtraVersion", """
            DECLARE @New TABLE (Id int);
            INSERT dbo.ИзображенияДокументов (КодДокумента, Сохранил, КодХранилища, ТипИзображения, Страниц, Размер, Изменил,
                Изменено) OUTPUT INSERTED.КодИзображенияДокумента INTO @New
            SELECT TOP (1) КодДокумента,
            Сохранил,
            КодХранилища,
            'PDF',
            3,
            1000,
            Изменил,
            GETUTCDATE ()
            FROM dbo.ИзображенияДокументов
            WHERE КодДокумента = 125;
            SELECT Id
            FROM @New;
            """, null, default));
        // Original rotation trigger requires a signed rendition; seed the signature only inside this rollback transaction.
        await db.ExecuteAsync("""
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, @Image,
                1, 2);
            INSERT dbo.ИзображенияДокументовСтраницы (КодИзображенияДокумента, НомерСтраницы, УголПоворота) VALUES (@Image,
                2, 90);
            """, new { Image = added });
        var snapshot = await reader.ReadAsync(scope, 125, default); Assert.NotNull(snapshot); Assert.Equal(before.MainImageId, snapshot.MainImageId);
        var image = Assert.Single(snapshot.Images, x => x.ImageId == added); Assert.Equal("PDF", image.Format); Assert.Equal(1000, image.Bytes); Assert.Equal(3, image.Pages);
        Assert.True(image.SavedBy > 0); Assert.True(image.ModifiedBy > 0); Assert.True(image.StorageModifiedBy > 0);
        var page = await reader.ReadPageAsync(scope, 125, added, 1, default); Assert.NotNull(page); Assert.Equal(added, page.Image.ImageId); Assert.Equal(1, page.StoredQuarterTurns);
        Assert.Null(await reader.ReadPageAsync(scope, 124, added, 1, default));
        Assert.Empty((await ((IArchiveLocationProvider)reader).ReadAsync(scope, 125, added, default))!);
    }
    [SqlStandFact]
    public async Task WorkRevocationClearsCatalogExactPageCopiesAndFormMetadataUnderSameContext()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlDocumentContentReader(db, Environment.MachineName); var scope = new WorkDocumentContext(new(1));
        var snapshot = await reader.ReadAsync(scope, 125, default); Assert.NotNull(snapshot); int image = snapshot.Images[0].ImageId;
        await db.ExecuteAsync("""
            DELETE dbo.ДокументыВРаботе
            WHERE КодСотрудника = 1
            AND КодДокумента = 125;
            """);
        Assert.Null(await reader.ReadAsync(scope, 125, default)); Assert.Null(await reader.ReadPageAsync(scope, 125, image, 0, default));
        Assert.Null(await ((IArchiveLocationProvider)reader).ReadAsync(scope, 125, image, default)); Assert.Null(await reader.ReadFormAsync(scope, 125, default));
    }
    [SqlStandFact]
    public async Task SubstitutionScopeRechecksGrantAndMainPointerDoesNotProveDataPresence()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlDocumentContentReader(db, Environment.MachineName); var scope = new WorkDocumentContext(new(2, 4));
        Assert.Null(await reader.ReadAsync(scope, 139, default)); await db.GrantAsync(0);
        var snapshot = await reader.ReadAsync(scope, 139, default); Assert.NotNull(snapshot); Assert.NotEmpty(snapshot.Images);
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (139);
            UPDATE dbo.Документы SET КодИзображенияДокументаОсновного = NULL
            WHERE КодДокумента = 139;
            """);
        snapshot = await reader.ReadAsync(scope, 139, default); Assert.NotNull(snapshot); Assert.True(snapshot.HasElectronicData); Assert.Null(snapshot.MainImageId);
        Assert.NotEmpty(snapshot.Images); var form = await reader.ReadFormAsync(scope, 139, default); Assert.NotNull(form); Assert.True(form.HasElectronicData); Assert.True(form.HasImages);
        await db.ResetGrantAsync(); Assert.Null(await reader.ReadAsync(scope, 139, default));
    }
    [SqlStandFact]
    public async Task CorruptStoredFormatIsIntegrityErrorRatherThanEmptyOrAnotherVariant()
    {
        await using var db = await Fixture.CreateAsync(); var reader = new SqlDocumentContentReader(db, Environment.MachineName);
        await db.ExecuteAsync("""
            UPDATE dbo.ИзображенияДокументов SET ТипИзображения = 'JPG'
            WHERE КодДокумента = 125;
            """);
        await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAsync(new WorkDocumentContext(new(1)), 125, default));
    }

    [SqlStandFact]
    public async Task SharedGrantRevocationInvalidatesEveryContentPortIncludingDescendants()
    {
        await using var db = await Fixture.CreateAsync();
        var writer = new SqlFolderWriter(db);
        var root = (await writer.CreateAsync(new(1), "DV-Content-root", default))!.Key;
        var child = (await writer.CreateAsync(root, "DV-Content-child", default))!.Key;
        var grants = new SqlSharedFolderStore(db, db);
        Assert.Equal(SharedGrantOutcome.Completed, (await grants.EditGrantsAsync(root, [new(1, SharedFolderAccess.ReadOnly, null)], default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE dbo.ПапкиДокументов SET КодСотрудника = 2
            WHERE КодПапкиДокументов IN (@Root, @Child);
            INSERT dbo.ДокументыВРаботе (КодДокумента, КодСотрудника, КодПапкиДокументов) VALUES (124, 2, @Child),
            (140, 2, @Child);
            """, new { Root = root.FolderId, Child = child.FolderId });
        var reader = new SqlDocumentContentReader(db, Environment.MachineName);
        var scope = new SharedDocumentContext(new(2, child.FolderId!.Value));
        int image = await AssertReadable(reader, scope, 124);
        Assert.Null(await reader.ReadAsync(scope, 140, default));
        await db.ExecuteAsync("""
            DELETE dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @Id;
            """, new { Id = root.FolderId });
        await AssertRevoked(reader, scope, 124, image);
        Assert.NotNull(await reader.ReadAsync(new DocumentNodeContext(124), 124, default));
    }

    [SqlStandFact]
    public async Task CatalogPreferenceSnapshotAndFoundMembershipAreRecheckedOnEveryContentRead()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (11, 'DV-Content-catalog');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (11, 1);
            """);
        var store = new SqlCatalogStore(db);
        var preferences = new CatalogPreferences(null, CatalogGrouping.None);
        Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(preferences, null, default)).Outcome);
        var reader = new SqlDocumentContentReader(db, Environment.MachineName);
        var catalog = new CatalogDocumentContext(CatalogPath.Root, preferences);
        int image = await AssertReadable(reader, catalog, 125);
        Assert.Equal(CatalogWriteOutcome.Completed, (await store.SavePreferencesAsync(new(null, CatalogGrouping.Type), preferences, default)).Outcome);
        // The rollback executor deliberately uses the same connection/transaction and exposes original RAISERROR.
        // Production DataAccess translates this into a safe access exception; either path returns no stale content.
        await AssertCatalogChanged(() => reader.ReadAsync(catalog, 125, default));
        await AssertCatalogChanged(() => reader.ReadPageAsync(catalog, 125, image, 0, default));
        await AssertCatalogChanged(() => ((IArchiveLocationProvider)reader).ReadAsync(catalog, 125, image, default));
        await AssertCatalogChanged(() => reader.ReadFormAsync(catalog, 125, default));
        var foundStore = new SqlFoundSearchStore(db);
        await foundStore.SearchAsync(new([125], FoundSearchMode.Replace), default);
        var found = new FoundDocumentContext(1);
        Assert.Equal(image, await AssertReadable(reader, found, 125));
        await foundStore.SearchAsync(new([124], FoundSearchMode.Replace), default);
        await AssertRevoked(reader, found, 125, image);
    }

    [SqlStandFact]
    public async Task SavedXmlAndAdHocOperatorAreRequiredForAllContentPorts()
    {
        await using var db = await Fixture.CreateAsync();
        const string xml = "<Options><Option name='КодДокумента' value='125'/></Options>";
        var receipt = await new SqlSavedQueryStore(db).SaveAsync(new("DV-Content-query", xml), default);
        var snapshot = (await new SqlSearchResultsReader(db).ReadQueryAsync(1, receipt.Id!.Value, default))!;
        var query = new FoundCriteriaSearch([new DocumentIdsCriterion([125])], FoundSearchMode.Replace);
        var reader = new SqlDocumentContentReader(db, Environment.MachineName);
        var saved = new SavedQueryDocumentContext(1, snapshot, query);
        int image = await AssertReadable(reader, saved, 125);
        await db.ExecuteAsync("""
            UPDATE dbo.Запросы SET [XML] = @Xml
            WHERE КодЗапроса = @Id;
            """, new { Xml = xml + " ", snapshot.Id });
        await AssertRevoked(reader, saved, 125, image);
        var direct = new AdHocQueryDocumentContext(1, query);
        Assert.Equal(image, await AssertReadable(reader, direct, 125));
        await AssertRevoked(reader, new AdHocQueryDocumentContext(2, query), 125, image);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET SID = NULL
            WHERE КодСотрудника = 1;
            """);
        await AssertRevoked(reader, direct, 125, image);
    }

    [SqlStandFact]
    public async Task LinkRemovalRevokesNodeAndNestedPreviewWithoutBroadeningToVisibleTarget()
    {
        await using var db = await Fixture.CreateAsync();
        await db.ExecuteAsync("""
            INSERT dbo.СвязиДокументов (КодДокументаОснования, КодДокументаВытекающего, ПорядокОснования, ПорядокВытекающего,
                Изменил, Изменено) VALUES (123, 124, 0, 0, 1, GETUTCDATE ());
            """);
        var reader = new SqlDocumentContentReader(db, Environment.MachineName);
        var node = new DocumentNodeContext(123, CatalogLinkDirection.Results);
        var origin = new AdHocQueryDocumentContext(1, new([new DocumentIdsCriterion([123])], FoundSearchMode.Replace));
        var related = new SearchLinkedPreviewContext(origin, 123, 124, CatalogLinkDirection.Results);
        int image = await AssertReadable(reader, node, 124);
        Assert.Equal(image, await AssertReadable(reader, related, 124));
        await AssertRevoked(reader, origin, 124, image);
        await db.ExecuteAsync("""
            DELETE dbo.СвязиДокументов
            WHERE КодДокументаОснования = 123
            AND КодДокументаВытекающего = 124;
            """);
        await AssertRevoked(reader, node, 124, image);
        await AssertRevoked(reader, related, 124, image);
        Assert.NotNull(await reader.ReadAsync(new DocumentNodeContext(124), 124, default));
        Assert.Null(await reader.ReadAsync(new DocumentNodeContext(140), 140, default));
    }

    private static async Task<int> AssertReadable(SqlDocumentContentReader reader, DocumentReadContext context, int document)
    {
        var snapshot = await reader.ReadAsync(context, document, default); Assert.NotNull(snapshot);
        int image = snapshot.Images[0].ImageId;
        Assert.NotNull(await reader.ReadPageAsync(context, document, image, 0, default));
        Assert.NotNull(await ((IArchiveLocationProvider)reader).ReadAsync(context, document, image, default));
        Assert.NotNull(await reader.ReadFormAsync(context, document, default));
        return image;
    }

    private static async Task AssertRevoked(SqlDocumentContentReader reader, DocumentReadContext context, int document, int image)
    {
        Assert.Null(await reader.ReadAsync(context, document, default));
        Assert.Null(await reader.ReadPageAsync(context, document, image, 0, default));
        Assert.Null(await ((IArchiveLocationProvider)reader).ReadAsync(context, document, image, default));
        Assert.Null(await reader.ReadFormAsync(context, document, default));
    }

    private static async Task AssertCatalogChanged(Func<Task> read)
    {
        var error = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(read);
        Assert.Equal(50000, error.Number);
    }
}
