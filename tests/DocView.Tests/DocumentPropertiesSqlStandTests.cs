using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>B11 rollback-only real SQL mapping/preflight tests on the guarded synthetic stand, with original business triggers.</summary>
[Collection("SQL stand")]
public sealed class DocumentPropertiesSqlStandTests
{
    private static readonly DocumentReadContext Scope = new WorkDocumentContext(new(1));
    private static DocumentPropertyService Service(Fixture database) => new(new SqlDocumentPropertyStore(database), NullLogger<DocumentPropertyService>.Instance);
    [SqlStandFact]
    public async Task SnapshotIncludesActualAuditDatesPersonsAndExactOrigin()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db);
        var snapshot = await new SqlDocumentPropertyStore(db).ReadAsync(Scope, 125, default); Assert.NotNull(snapshot); Assert.Equal(1, snapshot.ActorId);
        Assert.Equal(snapshot.PersistedDate is { } date ? DateOnly.FromDateTime(date) : null, snapshot.Values.Date);
        Assert.False(snapshot.Persons.IsDefault); Assert.False(snapshot.Signatures.IsDefault); Assert.Equal(DocumentPropertyFields.All, snapshot.AllowedFields);
        Assert.Equal(new[] { 1, 2 }, snapshot.Persons.Select(x => x.PersonId).Order()); Assert.Empty(snapshot.Signatures);
        Assert.Null(await service.ReadAsync(new WorkDocumentContext(new(2)), 125, default));
    }
    [SqlStandFact]
    public async Task DescriptionWriteUsesActualCanonicalReceiptAndChangesNoOtherRequisites()
    {
        await using var db = await Fixture.CreateAsync(); await SeedPeopleAsync(db); var service = Service(db); var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 updated" } };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        Assert.True(review.Validation.IsValid);
        var result = await service.SaveAsync(review, review.Validation.Confirmations, default);
        Assert.Equal(DocumentPropertyWriteOutcome.Saved, result.Outcome); Assert.NotNull(result.Snapshot);
        Assert.Equal(draft.Values.Description, result.Snapshot.Values.Description);
        Assert.Equal(before.Values with { Description = draft.Values.Description }, result.Snapshot.Values);
        Assert.Equal(before.PersistedDate, result.Snapshot.PersistedDate);
        Assert.True(result.Snapshot.HasSameRevision((await service.ReadAsync(Scope, 125, default))!));
    }
    [SqlStandFact]
    public async Task SameTimestampConcurrentChangeCannotOverwriteAndRetainsUserDraft()
    {
        await using var db = await Fixture.CreateAsync(); await SeedPeopleAsync(db); var service = Service(db); var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 wanted" } };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET Описание = N'DOCVIEW-TEST-v1:B11 concurrent',
            Изменено = @SameDate
            WHERE КодДокумента = 125
            """, new { SameDate = before.ModifiedAt });
        var result = await service.SaveAsync(review, review.Validation.Confirmations, default);
        Assert.Equal(DocumentPropertyWriteOutcome.Conflict, result.Outcome); Assert.Equal(draft.Values.Description, review.Draft.Values.Description);
        Assert.Equal("DOCVIEW-TEST-v1:B11 concurrent", (await service.ReadAsync(Scope, 125, default))!.Values.Description);
    }
    [SqlStandFact]
    public async Task MetadataThenEditablePersonsReturnCanonicalReceiptUnderExternalRollbackIsolation()
    {
        await using var db = await Fixture.CreateAsync(); await SeedPeopleAsync(db); var service = Service(db); var before = (await service.ReadAsync(Scope, 125, default))!;
        await db.ExecuteAsync("SAVE TRANSACTION BeforeProperties");
        var draft = DocumentPropertyRulesTests.Draft(before) with { EditablePersonIds = [2], Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 people separate" } };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!; Assert.True(review.Validation.IsValid);
        var result = await service.SaveAsync(review, review.Validation.Confirmations, default); Assert.Equal(DocumentPropertyWriteOutcome.Saved, result.Outcome);
        Assert.Equal(2, Assert.Single(result.Snapshot!.Persons).PersonId); Assert.Equal(draft.Values.Description, result.Snapshot.Values.Description);
        Assert.Equal(before.Persons.Single(x => x.PersonId == 2), result.Snapshot.Persons[0]);
        await db.ExecuteAsync("ROLLBACK TRANSACTION BeforeProperties");
        Assert.True(before.HasSameRevision((await service.ReadAsync(Scope, 125, default))!));
    }
    [SqlStandFact]
    public async Task RevokedExactWorkMembershipCannotSaveAReviewedDraft()
    {
        await using var db = await Fixture.CreateAsync(); await SeedPeopleAsync(db); var service = Service(db); var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 denied" } };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        await db.ExecuteAsync("""
            DELETE dbo.ДокументыВРаботе
            WHERE КодДокумента = 125
            AND КодСотрудника = 1
            """);
        Assert.Equal(DocumentPropertyWriteOutcome.Denied, (await service.SaveAsync(review, review.Validation.Confirmations, default)).Outcome);
    }
    [SqlStandFact]
    public async Task ActualImageSignatureLocksRequisitesWhileDescriptionRemainsAnAllowedEdit()
    {
        await using var db = await Fixture.CreateAsync(); var service = Service(db);
        var scope = new DocumentSignatureScope(Scope, 125, (await new SqlDocumentContentReader(db, Environment.MachineName).ReadAsync(Scope, 125, default))!.Images[0].ImageId);
        var signatures = new DocumentSignatureService(new SqlDocumentSignatureStore(db), NullLogger<DocumentSignatureService>.Instance);
        var signing = (await signatures.ReadAsync(scope, default))!;
        var added = await signatures.AddAsync(signing, new(DocumentSignatureKind.Primary, 1, false, false), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, added.Outcome);
        var before = (await service.ReadAsync(Scope, 125, default))!; Assert.True(before.HasAnySignature);
        var draft = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Number = "forged-number", TypeId = before.Values.TypeId + 1 } };
        var rejected = (await service.ReviewAsync(Scope, before, draft, default))!;
        Assert.Contains(DocumentPropertyIssue.ReadOnlyChanged, rejected.Validation.Errors);
        Assert.Equal(DocumentPropertyWriteOutcome.ReviewRequired, (await service.SaveAsync(rejected, rejected.Validation.Confirmations, default)).Outcome);
        Assert.True(before.HasSameRevision((await service.ReadAsync(Scope, 125, default))!));
        var allowed = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 signed description" } };
        var review = (await service.ReviewAsync(Scope, before, allowed, default))!; Assert.True(review.Validation.IsValid);
        var receipt = await service.SaveAsync(review, review.Validation.Confirmations, default); Assert.Equal(DocumentPropertyWriteOutcome.Saved, receipt.Outcome);
        Assert.Equal(before.Values with { Description = allowed.Values.Description }, receipt.Snapshot!.Values);
        Assert.Equal(before.Signatures.ToArray(), receipt.Snapshot.Signatures.ToArray()); Assert.Equal(before.PersistedDate, receipt.Snapshot.PersistedDate);
    }
    [SqlStandFact]
    public async Task RightsAndDatedPeoplePagesPreserveSourceContractAndRecheckExactOrigin()
    {
        await using var db = await Fixture.CreateAsync(); await SeedPeopleAsync(db); var service = Service(db); var before = (await service.ReadAsync(Scope, 125, default))!;
        var rights = await new DocumentRightsService(new SqlDocumentRightsReader(db), NullLogger<DocumentRightsService>.Instance).ReadAsync(Scope, 125, new(0, 100), default);
        Assert.NotNull(rights); Assert.Contains(rights.Items, x => x.EmployeeId == 1 && x.InWork); Assert.DoesNotContain(rights.Items, x => x.EmployeeId == 143);
        var peopleService = new DocumentPropertyPersonsService(new SqlDocumentPropertyPersonsReader(db), NullLogger<DocumentPropertyPersonsService>.Instance);
        var first = await peopleService.ReadAsync(Scope, before, DocumentPropertyRulesTests.Draft(before), new(0, 1), default);
        Assert.NotNull(first); Assert.Single(first.Items); Assert.True(first.HasMore); Assert.NotNull(first.Items[0].Caption); Assert.False(first.Items[0].Locked);
        var second = await peopleService.ReadAsync(Scope, before, DocumentPropertyRulesTests.Draft(before), new(1, 1), default);
        Assert.NotNull(second); Assert.Single(second.Items); Assert.False(second.HasMore); Assert.NotEqual(first.Items[0].PersonId, second.Items[0].PersonId);
        Assert.Null(await peopleService.ReadAsync(new WorkDocumentContext(new(2)), before, DocumentPropertyRulesTests.Draft(before), new(0, 100), default));
    }
    private static Task SeedPeopleAsync(Fixture database) => database.ExecuteAsync("""
        INSERT dbo.ЛицаДокументов (КодДокумента, КодЛица)
        SELECT 125,
        Id
        FROM (
            SELECT 1 AS Id
            UNION ALL
            SELECT 2) fixture
        WHERE NOT EXISTS (
            SELECT 1
            FROM dbo.ЛицаДокументов existing
            WHERE existing.КодДокумента = 125
            AND existing.КодЛица = fixture.Id);
        """);
}
