using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>DIV-013 reports corruption while preserving legacy rows, atomic set algebra and lazy pages.</summary>
[Collection("SQL stand")]
public sealed class FoundContentIntegrityTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ErrorIncludesOffscreenDamageAndRemainsOnReopenWithoutHidingRows(bool missingContent, bool signatureWithoutForm)
    {
        var store = new SimulatedFoundSearchStore(Enumerable.Range(1, 125)
            .Select(id => new FoundDocument(id, "test", "type", "", null)
            { ContentMissing = id == 125 && missingContent, SignatureWithoutForm = id == 125 && signatureWithoutForm }));
        var service = new FoundSearchService(store, NullLogger<FoundSearchService>.Instance);
        await using (var controller = new FoundSearchViewModel(service))
        {
            await controller.SearchAsync(string.Join(',', Enumerable.Range(1, 125)), FoundSearchMode.Replace);
            Assert.Equal(125, controller.Receipt!.Count);
            Assert.Equal(missingContent ? 1 : 0, controller.Receipt.MissingContentCount);
            Assert.Equal(signatureWithoutForm ? 1 : 0, controller.Receipt.SignatureWithoutFormCount);
            Assert.Equal(100, controller.Items.Count);
            Assert.Contains("Ошибка целостности БД", controller.IntegrityError);
            Assert.True(controller.CanSearch);
            await controller.ChangePageAsync(1);
            Assert.Contains("125", controller.IntegrityError);
            Assert.Equal(missingContent, controller.Items.Single(x => x.DocumentId == 125).ContentMissing);
            Assert.Equal(signatureWithoutForm, controller.Items.Single(x => x.DocumentId == 125).SignatureWithoutForm);
            if (signatureWithoutForm) Assert.Contains("завершающая подпись", controller.IntegrityError);
            await controller.SearchAsync("125", FoundSearchMode.Intersect);
            Assert.Single(controller.Items); Assert.Equal(missingContent ? 1 : 0, controller.Receipt!.MissingContentCount);
        }
        await using var reopened = new FoundSearchViewModel(service);
        await reopened.RefreshAsync();
        Assert.Contains("125", reopened.IntegrityError); Assert.Single(reopened.Items);
        await reopened.SearchAsync("1", FoundSearchMode.Replace);
        Assert.Empty(reopened.IntegrityError); Assert.Equal(1, Assert.Single(reopened.Items).DocumentId);
    }

    [SqlStandFact]
    public async Task CompletionSignatureRequiresPhysicalFormWithoutChangingFoundMembership()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await db.ExecuteAsync("""
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, 1, 0);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи, КодИзображенияДокумента)
            SELECT 124,
            1,
            2,
            КодИзображенияДокументаОсновного
            FROM dbo.Документы
            WHERE КодДокумента = 124;
            """);
        Assert.Equal(0, (await store.SearchAsync(new([124, 125], FoundSearchMode.Replace), default))!.SignatureWithoutFormCount);
        await db.ExecuteAsync("""
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (125, 1, 1);
            INSERT dbo.ПодписиДокументов (КодДокумента, КодСотрудникаЗА, ТипПодписи) VALUES (139, 1, 1);
            """);
        // The signature trigger grants its author document access. Revoke that fixture-only grant to test visibility.
        await db.ExecuteAsync("""
            DELETE dbo.ПраваДокументы
            WHERE КодДокумента = 139
            AND КодСотрудника = 1;
            """);
        var receipt = await store.SearchAsync(new([124, 125, 139], FoundSearchMode.Replace), default);
        Assert.Equal(2, receipt!.Count); Assert.Equal(0, receipt.MissingContentCount); Assert.Equal(1, receipt.SignatureWithoutFormCount);
        var page = await store.ReadAsync(new(), default);
        Assert.False(page.Items.Single(x => x.DocumentId == 124).SignatureWithoutForm);
        Assert.True(page.Items.Single(x => x.DocumentId == 125).SignatureWithoutForm);
        Assert.Equal(1, (await store.SearchAsync(new([124], FoundSearchMode.Add), default))!.SignatureWithoutFormCount);
        Assert.Equal(0, (await store.SearchAsync(new([124], FoundSearchMode.Intersect), default))!.SignatureWithoutFormCount);
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (125);
            """);
        Assert.Equal(0, (await store.SearchAsync(new([125], FoundSearchMode.Replace), default))!.SignatureWithoutFormCount);
        Assert.False(Assert.Single((await store.ReadAsync(new(), default)).Items).SignatureWithoutForm);
    }

    [SqlStandFact]
    public async Task PhysicalContentCheckPreservesVisibilityAndDoesNotRequireMainImage()
    {
        await using var db = await Fixture.CreateAsync();
        var store = new SqlFoundSearchStore(db);
        // Rollback-only records avoid calling the production document-deletion integration.
        var ids = await db.QueryAsync<int>("Test.IntegrityDocuments", """
            DECLARE @New TABLE (Id int);
            INSERT dbo.Документы (КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New
            SELECT КодТипаДокумента
            FROM dbo.Документы
            WHERE КодДокумента IN (1, 2);
            SELECT Id
            FROM @New
            ORDER BY Id;
            """, null, default);
        int broken = ids[0], electronic = ids[1];
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента) VALUES (@Id);
            UPDATE dbo.Документы SET КодИзображенияДокументаОсновного = NULL
            WHERE КодДокумента = 125;
            """, new { Id = electronic });
        var result = await store.SearchAsync(new([broken, electronic, 125, 139, 140, int.MaxValue], FoundSearchMode.Replace), default);
        Assert.Equal(3, result!.Count); Assert.Equal(1, result.MissingContentCount);
        var page = await store.ReadAsync(new(), default);
        Assert.Equal(new[] { broken, electronic, 125 }.Order(), page.Items.Select(x => x.DocumentId));
        Assert.True(page.Items.Single(x => x.DocumentId == broken).ContentMissing);
        Assert.False(page.Items.Single(x => x.DocumentId == electronic).ContentMissing); // Electronic form only.
        Assert.False(page.Items.Single(x => x.DocumentId == 125).ContentMissing); // Image exists despite missing main pointer.
        Assert.Equal(1, (await store.SearchAsync(new([electronic], FoundSearchMode.Add), default))!.MissingContentCount);
        Assert.Equal(0, (await store.SearchAsync(new([electronic, 125], FoundSearchMode.Intersect), default))!.MissingContentCount);
        Assert.Equal(0, (await store.SearchAsync(new([int.MaxValue], FoundSearchMode.Replace), default))!.MissingContentCount);
    }
}
