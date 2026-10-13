using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B11 real capability/display mapping and conditional signing on rollback-only stand data with original triggers.</summary>
[Collection("SQL stand")]
public sealed class DocumentSignaturesSqlStandTests
{
    private static readonly DocumentReadContext Origin = new WorkDocumentContext(new(1));
    private static DocumentSignatureService Service(Fixture db) => new(new SqlDocumentSignatureStore(db), NullLogger<DocumentSignatureService>.Instance);
    private static async Task<DocumentSignatureScope> ImageScope(Fixture db)
    {
        var content = await new SqlDocumentContentReader(db, Environment.MachineName).ReadAsync(Origin, 125, default);
        Assert.NotNull(content); return new(Origin, 125, content.Images[0].ImageId);
    }
    [SqlStandFact]
    public async Task ExactImageReadMapsAuditRowsSignerAndEmptyFinancialRevision()
    {
        await using var db = await Fixture.CreateAsync(); var scope = await ImageScope(db);
        var snapshot = await new SqlDocumentSignatureStore(db).ReadAsync(scope, default);
        Assert.NotNull(snapshot); Assert.Equal(scope, snapshot.Scope); Assert.Equal(0, snapshot.ConfirmationTransactionCount);
        Assert.NotEmpty(snapshot.ContentRevision); Assert.NotEmpty(snapshot.FinancialRevision);
        Assert.Contains(snapshot.Employees, x => x.Id == 1); Assert.All(snapshot.Rows.Where(x => x.Id <= 0), x => Assert.False(x.CanRemove));
        Assert.Null(await Service(db).ReadAsync(scope with { Origin = new WorkDocumentContext(new(2)) }, default));
    }
    [SqlStandFact]
    public async Task PrimaryAddAndOwnRemovalReturnActualServerIdentityAndCanonicalSnapshot()
    {
        await using var db = await Fixture.CreateAsync(); var scope = await ImageScope(db); var service = Service(db);
        var original = (await service.ReadAsync(scope, default))!; Assert.True(original.CanAdd(DocumentSignatureKind.Primary));
        var added = await service.AddAsync(original, new(DocumentSignatureKind.Primary, 1, false, false), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, added.Outcome); Assert.NotNull(added.Signature); Assert.NotNull(added.Snapshot);
        Assert.True(added.Signature.Id > 0); Assert.Equal(scope.ImageId, added.Signature.ImageId); Assert.Equal(1, added.Signature.ActorId); Assert.Equal(1, added.Signature.EmployeeForId);
        Assert.Equal((byte)DocumentSignatureKind.Primary, added.Signature.Kind); Assert.Contains(added.Snapshot.Properties.Signatures, x => x.Id == added.Signature.Id);
        Assert.True(added.Snapshot.HasSameRevision((await service.ReadAsync(scope, default))!));
        var removed = await service.RemoveAsync(added.Snapshot, added.Signature.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome); Assert.Equal(added.Signature, removed.Signature); Assert.Empty(removed.Snapshot!.Properties.Signatures);
    }
    [SqlStandFact]
    public async Task AuthorizedSubstituteEmployeeForNeverChangesAuthenticatedActualActor()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0); var scope = await ImageScope(db); var service = Service(db);
        var before = (await service.ReadAsync(scope, default))!; Assert.Contains(before.Employees, x => x.Id == 2);
        var receipt = await service.AddAsync(before, new(DocumentSignatureKind.Primary, 2, false, false), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome); Assert.Equal(1, receipt.Signature!.ActorId); Assert.Equal(2, receipt.Signature.EmployeeForId);
        Assert.Equal(DocumentSignatureOutcome.Committed, (await service.RemoveAsync(receipt.Snapshot!, receipt.Signature.Id, false, default)).Outcome);
    }
    [SqlStandFact]
    public async Task RevokedSubstitutionInvalidatesPreviouslyChosenEmployeeWithoutWriting()
    {
        await using var db = await Fixture.CreateAsync(); await db.GrantAsync(0); var scope = await ImageScope(db); var service = Service(db);
        var before = (await service.ReadAsync(scope, default))!; Assert.Contains(before.Employees, x => x.Id == 2); await db.ResetGrantAsync();
        var receipt = await service.AddAsync(before, new(DocumentSignatureKind.Primary, 2, false, false), default);
        Assert.Equal(DocumentSignatureOutcome.Conflict, receipt.Outcome); Assert.Empty((await service.ReadAsync(scope, default))!.Properties.Signatures);
    }
    [SqlStandFact]
    public async Task AnnulAppliesToExactImageAndStaleContentRevisionCannotSignAgain()
    {
        await using var db = await Fixture.CreateAsync(); var scope = await ImageScope(db); var service = Service(db);
        var before = (await service.ReadAsync(scope, default))!; var added = await service.AddAsync(before, new(DocumentSignatureKind.Annul, 1, false, false), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, added.Outcome); Assert.Equal((byte)DocumentSignatureKind.Annul, added.Signature!.Kind);
        Assert.Equal(scope.ImageId, added.Signature.ImageId); Assert.False(added.Snapshot!.CanAdd(DocumentSignatureKind.Final));
        Assert.Equal(DocumentSignatureOutcome.Conflict, (await service.AddAsync(before, new(DocumentSignatureKind.Primary, 1, false, false), default)).Outcome);
        Assert.Equal(DocumentSignatureOutcome.Committed, (await service.RemoveAsync(added.Snapshot, added.Signature.Id, false, default)).Outcome);
        var clean = (await service.ReadAsync(scope, default))!;
        await db.ExecuteAsync("""
            UPDATE dbo.ИзображенияДокументов SET Изменил = 2
            WHERE КодИзображенияДокумента = @ImageId
            """, new { ImageId = scope.ImageId });
        Assert.Equal(DocumentSignatureOutcome.Conflict, (await service.AddAsync(clean, new(DocumentSignatureKind.Primary, 1, false, false), default)).Outcome);
    }
}
