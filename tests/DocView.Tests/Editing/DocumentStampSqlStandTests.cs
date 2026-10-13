using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests.Editing;

/// <summary>Rollback-only stamp acceptance against original stand ACL functions and insert/delete triggers.</summary>
[Collection("SQL stand")]
public sealed class DocumentStampSqlStandTests
{
    private static async Task<DocumentSignatureSnapshot> Review(Fixture db)
    {
        var origin = new WorkDocumentContext(new(1));
        var content = await new SqlDocumentContentReader(db, Environment.MachineName).ReadAsync(origin, 125, default);
        Assert.NotNull(content);
        return (await new SqlDocumentSignatureStore(db).ReadAsync(new(origin, 125, content.Images[0].ImageId), default))!;
    }

    private static DocumentSignatureIntent Internal(int zoom = 100, int rotation = 0, int page = 1) =>
        new(DocumentSignatureKind.Internal, 1, false, false, new(null, page, -12, 34, zoom, rotation));

    [SqlStandFact]
    public async Task InternalPlacementReturnsActualRowRejectsDuplicateAndRemovesOwnRow()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlDocumentSignatureStore(db);
        var before = await Review(db); Assert.Empty(before.Properties.Signatures);
        var receipt = await store.AddStampAsync(before, Internal(), new(0, default, null), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome);
        Assert.True(receipt.Signature!.Id > 0); Assert.Equal(1, receipt.Signature.ActorId);
        Assert.Equal(-12, receipt.Signature.X); Assert.Equal(34, receipt.Signature.Y); Assert.Equal(100, receipt.Signature.Zoom);
        Assert.True(receipt.Snapshot!.HasSameRevision(await Review(db)));
        var duplicate = await store.AddStampAsync(receipt.Snapshot, Internal(), new(0, default, null), default);
        Assert.Equal(DocumentSignatureOutcome.Conflict, duplicate.Outcome);
        Assert.Single((await Review(db)).Properties.Signatures);
        var removed = await store.RemoveAsync(receipt.Snapshot, receipt.Signature.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome);
        Assert.Empty((await Review(db)).Properties.Signatures);
    }

    [SqlStandFact]
    public async Task HistoricalGeometryRequiresExplicitRestoreAndSurvivesInsertTrigger()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlDocumentSignatureStore(db);
        var before = await Review(db); var intent = Internal(75, 12);
        Assert.Equal(DocumentSignatureOutcome.Denied,
            (await store.AddStampAsync(before, intent, new(0, default, null), default)).Outcome);
        var receipt = await store.AddStampAsync(before, intent, new(0, default, null, RestoreHistoricalGeometry: true), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome);
        Assert.Equal(75, receipt.Signature!.Zoom); Assert.Equal(-12, receipt.Signature.X); Assert.Equal(34, receipt.Signature.Y);
        Assert.Null(receipt.Signature.Rotation); // The original trigger owns the angle, including NULL for DSP.
        Assert.True(receipt.Snapshot!.HasSameRevision(await Review(db)));
    }

    [SqlStandFact]
    public async Task InvalidPageRotationAndStaleReviewNeverInsert()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlDocumentSignatureStore(db);
        var before = await Review(db);
        Assert.Equal(DocumentSignatureOutcome.Denied,
            (await store.AddStampAsync(before, Internal(page: 999), new(0, default, null), default)).Outcome);
        Assert.Equal(DocumentSignatureOutcome.Conflict,
            (await store.AddStampAsync(before, Internal(), new(90, default, null), default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE dbo.ИзображенияДокументов SET Изменил = 2
            WHERE КодИзображенияДокумента = @ImageId
            """, new { before.Scope.ImageId });
        Assert.Equal(DocumentSignatureOutcome.Conflict,
            (await store.AddStampAsync(before, Internal(), new(0, default, null), default)).Outcome);
        Assert.Empty((await Review(db)).Properties.Signatures);
    }

    [SqlStandFact]
    public async Task RegularStampChecksExactBytesCaptionAndRevokedRightsBeforeWriting()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlDocumentSignatureStore(db);
        var before = await Review(db); byte[] bytes = new byte[9000]; bytes[^1] = 4;
        var id = await db.SeedStampAsync(bytes);
        await db.ExecuteAsync("""
            INSERT dbo.ПраваНаУстановкуШтампов (КодШтампа, КодСотрудника) VALUES (@Id, 1)
            """, new { Id = id });
        var reader = new SqlDocumentStampCatalogReader(db);
        var choice = Assert.Single(await reader.ReadDefinitionsAsync(before.Scope, default), x => x.Id == id);
        Assert.True(choice.CanPlace); Assert.Equal(bytes.Length, choice.ImageBytes);
        var appearance = await reader.ReadAppearanceAsync(before.Scope, id, default);
        Assert.NotNull(appearance); Assert.Equal(bytes, appearance.Encoded);
        var intent = new DocumentSignatureIntent(DocumentSignatureKind.Stamp, 1, false, false, new(id, 1, 15, 22, 100, 0));
        byte[] changed = (byte[])bytes.Clone(); changed[^1] = 5;
        Assert.Equal(DocumentSignatureOutcome.Conflict,
            (await store.AddStampAsync(before, intent, new(0, changed, choice.Caption), default)).Outcome);
        Assert.Equal(DocumentSignatureOutcome.Conflict,
            (await store.AddStampAsync(before, intent, new(0, bytes, choice.Caption + " "), default)).Outcome);
        var receipt = await store.AddStampAsync(before, intent, new(0, bytes, choice.Caption), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome);
        Assert.InRange(receipt.Signature!.Rotation!.Value, -8, 8);
        Assert.True(receipt.Snapshot!.HasSameRevision(await Review(db)));
        var removed = await store.RemoveAsync(receipt.Snapshot, receipt.Signature.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome);
        var restored = await store.AddStampAsync(removed.Snapshot!, intent with { Geometry = intent.Geometry! with { Zoom = 75, Rotation = 30 } },
            new(0, bytes, choice.Caption, RestoreHistoricalGeometry: true), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, restored.Outcome); Assert.Equal(75, restored.Signature!.Zoom);
        Assert.InRange(restored.Signature.Rotation!.Value, -8, 8); // Actual trigger result, never requested angle 30.
        removed = await store.RemoveAsync(restored.Snapshot!, restored.Signature.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome);
        await db.ExecuteAsync("""
            DELETE dbo.ПраваНаУстановкуШтампов
            WHERE КодШтампа = @Id
            """, new { Id = id });
        Assert.Equal(DocumentSignatureOutcome.Denied,
            (await store.AddStampAsync(removed.Snapshot!, intent, new(0, bytes, choice.Caption), default)).Outcome);
        Assert.Empty((await Review(db)).Properties.Signatures);
    }
}
