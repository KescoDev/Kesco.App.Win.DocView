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
    [Fact]
    public async Task ErrorIncludesOffscreenDamageAndRemainsOnReopenWithoutHidingRows()
    {
        var store = new SimulatedFoundSearchStore(Enumerable.Range(1, 125)
            .Select(id => new FoundDocument(id, "test", "type", "", null) { ContentMissing = id == 125 }));
        var service = new FoundSearchService(store, NullLogger<FoundSearchService>.Instance);
        await using (var controller = new FoundSearchController(service))
        {
            await controller.SearchAsync(string.Join(',', Enumerable.Range(1, 125)), FoundSearchMode.Replace);
            Assert.Equal(125, controller.Receipt!.Count);
            Assert.Equal(1, controller.Receipt.MissingContentCount);
            Assert.Equal(100, controller.Items.Count);
            Assert.Contains("Ошибка целостности БД", controller.IntegrityError);
            Assert.True(controller.CanSearch);
            await controller.ChangePageAsync(1);
            Assert.Contains("125", controller.IntegrityError);
            Assert.True(controller.Items.Single(x => x.DocumentId == 125).ContentMissing);
            await controller.SearchAsync("125", FoundSearchMode.Intersect);
            Assert.Single(controller.Items); Assert.Equal(1, controller.Receipt!.MissingContentCount);
        }
        await using var reopened = new FoundSearchController(service);
        await reopened.RefreshAsync();
        Assert.Contains("125", reopened.IntegrityError); Assert.Single(reopened.Items);
        await reopened.SearchAsync("1", FoundSearchMode.Replace);
        Assert.Empty(reopened.IntegrityError); Assert.Equal(1, Assert.Single(reopened.Items).DocumentId);
    }

    [SqlStandFact]
    public async Task PhysicalContentCheckPreservesVisibilityAndDoesNotRequireMainImage()
    {
        await using var db = await Fixture.CreateAsync();
        var store = new SqlFoundSearchStore(db);
        // Rollback-only records avoid calling the production document-deletion integration.
        var ids = await db.QueryAsync<int>("Test.IntegrityDocuments", """
            DECLARE @New TABLE(Id int);
            INSERT dbo.Документы(КодТипаДокумента) OUTPUT INSERTED.КодДокумента INTO @New
                SELECT КодТипаДокумента FROM dbo.Документы WHERE КодДокумента IN(1,2);
            SELECT Id FROM @New ORDER BY Id;
            """, null, default);
        int broken = ids[0], electronic = ids[1];
        await db.ExecuteAsync("INSERT dbo.ДокументыДанные(КодДокумента) VALUES(@Id); UPDATE dbo.Документы SET КодИзображенияДокументаОсновного=NULL WHERE КодДокумента=125;", new { Id = electronic });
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
