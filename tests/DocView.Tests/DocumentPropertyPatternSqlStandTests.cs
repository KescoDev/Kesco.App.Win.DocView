using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real original view/trigger effects under external rollback isolation; native port exposes no transaction API.</summary>
[Collection("SQL stand")]
public sealed class DocumentPropertyPatternSqlStandTests
{
    private static readonly DocumentReadContext Scope = new WorkDocumentContext(new(1));

    [SqlStandTheory]
    [InlineData("MetadataLost", false, DocumentPropertyConfirmedSteps.None)]
    [InlineData("MetadataReceipt", false, DocumentPropertyConfirmedSteps.None)]
    [InlineData("PersonsBefore", false, DocumentPropertyConfirmedSteps.Metadata)]
    [InlineData("PersonsLost", true, DocumentPropertyConfirmedSteps.Metadata)]
    [InlineData("PersonsReceipt", true, DocumentPropertyConfirmedSteps.Metadata)]
    [InlineData("MetadataCancel", false, DocumentPropertyConfirmedSteps.Metadata)]
    [InlineData("RevokeAfterMetadata", false, DocumentPropertyConfirmedSteps.Metadata)]
    [InlineData("ChangeAfterMetadata", false, DocumentPropertyConfirmedSteps.Metadata)]
    public async Task LaterFailurePreservesOriginalMetadataAndTruthfulMaskWithoutReplay(string fault, bool personsChanged,
        DocumentPropertyConfirmedSteps confirmed)
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var boundary = new Boundary(database, fault, cancellation);
        var service = Service(boundary); var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with
        { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 original separate writes" }, EditablePersonIds = [2] };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        Assert.True(review.Validation.IsValid);
        var error = await Assert.ThrowsAsync<DocumentPropertyException>(() => service.SaveAsync(review, review.Validation.Confirmations, cancellation.Token));
        Assert.True(error.MayHaveCommitted); Assert.Equal(confirmed, error.ConfirmedSteps);
        Assert.Equal(1, boundary.MetadataWrites); Assert.InRange(boundary.PersonWrites, 0, 1);
        Assert.Equal(fault == "ChangeAfterMetadata" ? "DOCVIEW-TEST-v1:B11 competing action" : draft.Values.Description,
            Assert.Single(await database.QueryAsync<string>("Test.PropertyActual", """
                SELECT Описание
                FROM dbo.Документы
                WHERE КодДокумента = 125
                """, null, default)));
        var actualPersons = await database.QueryAsync<int>("Test.PersonActual", """
            SELECT КодЛица
            FROM dbo.ЛицаДокументов
            WHERE КодДокумента = 125
            ORDER BY КодЛица
            """, null, default);
        Assert.Equal(personsChanged ? new[] { 2 } : new[] { 1, 2 }, actualPersons);
        Assert.Equal(draft.Values.Description, review.Draft.Values.Description);
    }

    [SqlStandFact]
    public async Task LateCancellationAfterPersonsNormalResponseRetainsCompleteIndependentReceipt()
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var boundary = new Boundary(database, "PersonsCancel", cancellation); var service = Service(boundary);
        var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with
        { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 late cancel" }, EditablePersonIds = [2] };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        var receipt = await service.SaveAsync(review, review.Validation.Confirmations, cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(DocumentPropertyWriteOutcome.Saved, receipt.Outcome);
        Assert.Equal(draft.Values.Description, receipt.Snapshot!.Values.Description);
        Assert.Equal(2, Assert.Single(receipt.Snapshot.Persons).PersonId);
        Assert.Equal(1, boundary.MetadataWrites); Assert.Equal(1, boundary.PersonWrites);
    }

    [SqlStandFact]
    public async Task NullDateOmitsOriginalParameterAndUsesByteProtectionWithoutWritingAuditFields()
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var boundary = new Boundary(database, "None", cancellation); var service = Service(boundary);
        var before = (await service.ReadAsync(Scope, 125, default))!;
        var draft = DocumentPropertyRulesTests.Draft(before) with { Values = before.Values with { Date = null } };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        var receipt = await service.SaveAsync(review, review.Validation.Confirmations, default);
        Assert.Equal(DocumentPropertyWriteOutcome.Saved, receipt.Outcome); Assert.Null(receipt.Snapshot!.PersistedDate);
        Assert.False(boundary.HadDateParameter); Assert.Equal(1, boundary.MetadataWrites); Assert.Equal(0, boundary.PersonWrites);
    }

    [SqlStandFact]
    public async Task EmptySelectionCannotAdmitOriginalUnsafeDeleteOfSignedPositionZeroRole()
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        await database.ExecuteAsync("""
            INSERT dbo.ПодписиДокументов (КодДокумента, КодИзображенияДокумента, КодСотрудника, КодСотрудникаЗА, ТипПодписи,
                Page, X, Y, Zoom, Rotate)
            SELECT 125,
            КодИзображенияДокументаОсновного,
            1,
            1,
            101,
            1,
            0,
            0,
            100,
            0
            FROM dbo.Документы
            WHERE КодДокумента = 125;
            UPDATE dbo.ПодписиДокументов SET Дата = (
                SELECT Изменено
                FROM dbo.ЛицаДокументов
                WHERE КодДокумента = 125
                AND КодЛица = 1)
            WHERE КодДокумента = 125
            AND ТипПодписи = 101;
            """);
        // Original guard compares SQL datetime values. Separate fixture audit ticks so only person1 is protected;
        // the real person trigger overwrites explicit audit assignments, so use its normal update instead.
        await Task.Delay(20);
        await database.ExecuteAsync("""
            UPDATE dbo.ЛицаДокументов SET КодЛица = КодЛица
            WHERE КодДокумента = 125
            AND КодЛица = 2
            """);
        var boundary = new Boundary(database, "None", cancellation); var service = Service(boundary);
        var before = (await service.ReadAsync(Scope, 125, default))!;
        Assert.True(before.Persons.Single(person => person.PersonId == 1).SignatureProtected);
        Assert.False(before.Persons.Single(person => person.PersonId == 2).SignatureProtected);
        var draft = DocumentPropertyRulesTests.Draft(before) with
        { Values = before.Values with { Description = "DOCVIEW-TEST-v1:B11 unsafe empty branch" }, EditablePersonIds = [] };
        var review = (await service.ReviewAsync(Scope, before, draft, default))!;
        Assert.True(review.Validation.IsValid);
        Assert.Equal(DocumentPropertyWriteOutcome.ReviewRequired,
            (await service.SaveAsync(review, review.Validation.Confirmations, default)).Outcome);
        Assert.Equal(0, boundary.MetadataWrites); Assert.Equal(0, boundary.PersonWrites);
        Assert.True(before.HasSameRevision((await service.ReadAsync(Scope, 125, default))!));
    }

    private static DocumentPropertyService Service(INonTransactionalDatabaseExecutor boundary) =>
        new(new SqlDocumentPropertyStore(boundary), NullLogger<DocumentPropertyService>.Instance);

    /// <summary>Fails around actual original boundaries while the test fixture alone owns a rollback transaction.</summary>
    private sealed class Boundary(Fixture inner, string fault, CancellationTokenSource cancellation) : INonTransactionalDatabaseExecutor
    {
        internal int MetadataWrites { get; private set; }
        internal int PersonWrites { get; private set; }
        internal bool HadDateParameter { get; private set; }

        public async Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text)
        {
            if (fault == "MetadataReceipt" && name == "Properties.Metadata.Receipt" ||
                fault == "PersonsReceipt" && name == "Properties.Persons.Receipt") throw Failure();
            var result = await inner.QueryAsync<T>(name, sql, parameters, token, type);
            if (name == "Properties.Metadata.Receipt")
            {
                if (fault == "RevokeAfterMetadata") await inner.ExecuteAsync("""
                    DELETE dbo.ДокументыВРаботе
                    WHERE КодДокумента = 125
                    AND КодСотрудника = 1
                    """);
                if (fault == "ChangeAfterMetadata") await inner.ExecuteAsync("""
                    UPDATE dbo.Документы SET Описание = N'DOCVIEW-TEST-v1:B11 competing action'
                    WHERE КодДокумента = 125
                    """);
            }
            return result;
        }

        public async Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text)
        {
            Assert.DoesNotContain("TRANSACTION", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UPDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("HOLDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            if (name == "Properties.Metadata")
            {
                MetadataWrites++; var values = Assert.IsType<Dictionary<string, object?>>(parameters);
                Assert.IsType<byte>(values["Protected"]); HadDateParameter = values.ContainsKey("Date");
                Assert.Equal(HadDateParameter ? 7 : 6, values.Count);
                Assert.StartsWith("UPDATE vwДокументы SET", sql);
                Assert.DoesNotContain("Изменил", sql); Assert.DoesNotContain("Изменено", sql); Assert.DoesNotContain("Сохранил", sql);
            }
            else
            {
                Assert.Equal("Properties.Persons", name); Assert.StartsWith("""
                    DELETE
                    FROM vwЛицаДокументов
                    """, sql);
                Assert.Contains("""
                    IF NOT EXISTS (
                        SELECT *
                        FROM vwЛицаДокументов (NOLOCK)
                    """, sql);
                Assert.Contains("""
                    INSERT INTO vwЛицаДокументов (КодДокумента, КодЛица) VALUES
                    """, sql);
                if (fault == "PersonsBefore") throw Failure();
                PersonWrites++;
            }
            var result = await inner.ExecuteNonAtomicAsync<T>(name, sql, parameters, token, type);
            if (fault == "MetadataLost" && name == "Properties.Metadata" || fault == "PersonsLost" && name == "Properties.Persons") throw Failure();
            if (fault == "MetadataCancel" && name == "Properties.Metadata" || fault == "PersonsCancel" && name == "Properties.Persons") cancellation.Cancel();
            return result;
        }

        private static DatabaseFailureException Failure() => new(DatabaseFailureKind.Unavailable, Guid.NewGuid(), false);
    }
}
