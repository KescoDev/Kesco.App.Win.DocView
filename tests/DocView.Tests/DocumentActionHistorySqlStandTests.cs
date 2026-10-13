using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Whole-action property/link/signature replay through actual legacy tables, procedures and triggers; fixture always rolls back.</summary>
[Collection("SQL stand")]
public sealed class DocumentActionHistorySqlStandTests
{
    private static readonly DocumentReadContext Origin = new WorkDocumentContext(new(1));
    [SqlStandFact]
    public async Task PropertyUndoRedoRestoresMetadataAndPeopleTogetherAndRejectsInterveningEdit()
    {
        await using var db = await Fixture.CreateAsync();
        var (history, properties, _, _) = Services(db); var before = (await properties.ReadAsync(Origin, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with { EditablePersonIds = [2], Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 history" } };
        var review = (await properties.ReviewAsync(Origin, before, draft, default))!;
        var receipt = await properties.SaveAsync(review, review.Validation.Confirmations, default); history.RecordProperties(Origin, before, receipt);
        Assert.Single(history.Undo); Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        var restored = (await properties.ReadAsync(Origin, 125, default))!; Assert.Equal(before.Values, restored.Values);
        Assert.Equal(before.Persons.Select(x => x.PersonId).Order(), restored.Persons.Select(x => x.PersonId).Order());
        Assert.Equal(1, await history.ReplayAsync(true, 1, default)); var replayed = (await properties.ReadAsync(Origin, 125, default))!;
        Assert.Equal(draft.Values.Description, replayed.Values.Description); Assert.Equal(2, Assert.Single(replayed.Persons).PersonId);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET Описание = N'DOCVIEW-TEST-v1:B11 unrelated edit',
            Изменено = @SameTime
            WHERE КодДокумента = 125
            """, new { SameTime = replayed.ModifiedAt });
        Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Single(history.Undo); Assert.Empty(history.Redo);
    }
    [SqlStandFact]
    public async Task SignatureUndoRedoUsesFreshServerIdentityAndRetainsActualActorWithoutFollowups()
    {
        await using var db = await Fixture.CreateAsync(); var (history, _, signatures, _) = Services(db);
        var image = (await new SqlDocumentContentReader(db, Environment.MachineName).ReadAsync(Origin, 125, default))!.Images[0].ImageId;
        var scope = new DocumentSignatureScope(Origin, 125, image); var before = (await signatures.ReadAsync(scope, default))!;
        var receipt = await signatures.AddAsync(before, new(DocumentSignatureKind.Primary, 1, false, false), default); history.RecordSignature(before, receipt, true);
        Assert.Equal(1, await history.ReplayAsync(false, 1, default)); Assert.Empty((await signatures.ReadAsync(scope, default))!.Properties.Signatures);
        Assert.Equal(1, await history.ReplayAsync(true, 1, default)); var actual = Assert.Single((await signatures.ReadAsync(scope, default))!.Properties.Signatures);
        Assert.NotEqual(receipt.Signature!.Id, actual.Id); Assert.Equal(receipt.Signature.Kind, actual.Kind); Assert.Equal(receipt.Signature.ActorId, actual.ActorId);
        Assert.Equal(receipt.Signature.EmployeeForId, actual.EmployeeForId); Assert.Equal(actual.Id, Assert.IsType<DocumentSignatureHistoryEntry>(Assert.Single(history.Undo)).Signature.Id);
        Assert.Equal(1, await history.ReplayAsync(false, 1, default)); Assert.Empty((await signatures.ReadAsync(scope, default))!.Properties.Signatures);
    }
    [SqlStandFact]
    public async Task GeneralLinkHistoryRecreatesActualIdAndOrderHistoryReplaysWholePair()
    {
        await using var db = await Fixture.CreateAsync(); var (history, _, _, links) = Services(db);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = NULL
            WHERE КодДокумента IN (125, 126, 127)
            """);
        var scope = new DocumentLinkScope(Origin, 125); var firstProposal = new DocumentLinkProposal(scope, new(new DocumentNodeContext(126), 126), CatalogLinkDirection.Results);
        var first = await links.AddAsync((await links.ReviewAsync(firstProposal, default))!, default); history.RecordLinks(scope, first, firstProposal, null);
        var original = first.Changes[0].After!; Assert.Equal(1, await history.ReplayAsync(false, 1, default)); Assert.Null(await links.ReadAsync(scope, original.Id, default));
        Assert.Equal(1, await history.ReplayAsync(true, 1, default)); var recreated = Assert.IsType<DocumentLinkHistoryEntry>(Assert.Single(history.Undo)).Relation;
        Assert.NotEqual(original.Id, recreated.Id); Assert.Equal(original.ParentId, recreated.ParentId); Assert.Equal(original.ChildId, recreated.ChildId);
        var secondProposal = firstProposal with { Target = new(new DocumentNodeContext(127), 127) };
        var second = await links.AddAsync((await links.ReviewAsync(secondProposal, default))!, default);
        var a = (await links.ReadAsync(scope, recreated.Id, default))!; var b = (await links.ReadAsync(scope, second.Changes[0].After!.Id, default))!;
        var swap = await links.SwapAsync(a, b, default); history.RecordLinks(scope, swap, null, null);
        Assert.IsType<DocumentLinkOrderHistoryEntry>(history.Undo[0]); Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        Assert.Equal(a.Relation.ChildOrder, (await links.ReadAsync(scope, a.Relation.Id, default))!.Relation.ChildOrder);
        Assert.Equal(b.Relation.ChildOrder, (await links.ReadAsync(scope, b.Relation.Id, default))!.Relation.ChildOrder);
        Assert.Equal(1, await history.ReplayAsync(true, 1, default));
        Assert.Equal(b.Relation.ChildOrder, (await links.ReadAsync(scope, a.Relation.Id, default))!.Relation.ChildOrder);
    }
    private static (WorkHistory History, DocumentPropertyService Properties, DocumentSignatureService Signatures, DocumentLinkService Links) Services(Fixture db)
    {
        var properties = new DocumentPropertyService(new SqlDocumentPropertyStore(db), NullLogger<DocumentPropertyService>.Instance);
        var signatures = new DocumentSignatureService(new SqlDocumentSignatureStore(db), NullLogger<DocumentSignatureService>.Instance);
        var links = new DocumentLinkService(new SqlDocumentLinkStore(db, db), properties, NullLogger<DocumentLinkService>.Instance);
        var actions = new DocumentActionHistoryService(properties, signatures, NullLogger<DocumentActionHistoryService>.Instance, new Confirmation(), links);
        return (new(new(new SqlWorkBatchStore(db), NullLogger<WorkBatchService>.Instance), documents: actions), properties, signatures, links);
    }
    private sealed class Confirmation : IDocumentHistoryConfirmation
    {
        public Task<ImmutableArray<DocumentPropertyIssue>?> ConfirmAsync(DocumentPropertyReview review, CancellationToken token) =>
            Task.FromResult<ImmutableArray<DocumentPropertyIssue>?>(review.Validation.Confirmations);
    }
}
