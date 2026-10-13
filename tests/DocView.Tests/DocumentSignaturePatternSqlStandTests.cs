using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original field omissions/identity and separate financial/signature effects, with external fixture rollback only.</summary>
[Collection("SQL stand")]
public sealed class DocumentSignaturePatternSqlStandTests
{
    private static readonly DocumentReadContext Origin = new WorkDocumentContext(new(1));
    private static async Task<DocumentSignatureSnapshot> ImageAsync(Fixture db)
    {
        var content = (await new SqlDocumentContentReader(db, Environment.MachineName).ReadAsync(Origin, 125, default))!;
        return (await new SqlDocumentSignatureStore(db).ReadAsync(new(Origin, 125, content.Images[0].ImageId), default))!;
    }

    [SqlStandTheory]
    [InlineData("LostAdd")]
    [InlineData("ReceiptAdd")]
    [InlineData("InvalidIdentity")]
    public async Task ActualInsertIsNotRetriedOrInventedAsCompletedWithoutItsOriginalResponseAndReceipt(string fault)
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var before = await ImageAsync(db); var boundary = new Boundary(db, fault, cancellation);
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => new SqlDocumentSignatureStore(boundary)
            .AddAsync(before, new(DocumentSignatureKind.Primary, 1, false, false), default));
        Assert.True(error.MayHaveCommitted); Assert.Equal(0, error.RemovedConfirmationTransactions);
        Assert.Equal(new[] { "Signature.Add" }, boundary.Commands);
        Assert.Single((await ImageAsync(db)).Properties.Signatures);
    }

    [SqlStandFact]
    public async Task OriginalImageInsertAndIdOnlyDeleteRetainLateCancelledNormalReceipts()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var before = await ImageAsync(db); var boundary = new Boundary(db, "CancelAdd", cancellation);
        var store = new SqlDocumentSignatureStore(boundary);
        var added = await store.AddAsync(before, new(DocumentSignatureKind.Primary, 1, false, false), cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(DocumentSignatureOutcome.Committed, added.Outcome);
        var removed = await store.RemoveAsync(added.Snapshot!, added.Signature!.Id, false, default);
        Assert.Equal(DocumentSignatureOutcome.Committed, removed.Outcome); Assert.Empty((await ImageAsync(db)).Properties.Signatures);
        Assert.Equal(new[] { "Signature.Add", "Signature.Remove" }, boundary.Commands);
    }

    [SqlStandTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalStampInsertUsesOnlyActualDefinitionAndGeometryColumns(bool regular)
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var before = await ImageAsync(db); int? stampId = null; string? caption = null; byte[] bytes = [];
        if (regular)
        {
            bytes = new byte[9000]; bytes[^1] = 4; stampId = await db.SeedStampAsync(bytes);
            await db.ExecuteAsync("""
                INSERT dbo.ПраваНаУстановкуШтампов (КодШтампа, КодСотрудника) VALUES (@Id, 1)
                """, new { Id = stampId });
            caption = (await new SqlDocumentStampCatalogReader(db).ReadDefinitionsAsync(before.Scope, default)).Single(x => x.Id == stampId).Caption;
        }
        var boundary = new Boundary(db, "None", cancellation);
        var receipt = await new SqlDocumentSignatureStore(boundary).AddStampAsync(before,
            new(regular ? DocumentSignatureKind.Stamp : DocumentSignatureKind.Internal, 1, false, false, new(stampId, 1, -12, 34, 100, 0)),
            new(0, bytes, caption), default);
        Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome); Assert.Equal(stampId, receipt.Signature!.StampId);
        Assert.Equal(-12, receipt.Signature.X); Assert.Equal(34, receipt.Signature.Y); Assert.Equal(100, receipt.Signature.Zoom);
        Assert.Equal(new[] { "Signature.Add" }, boundary.Commands);
    }

    [SqlStandTheory]
    [InlineData("BeforeSignature", 1, false)]
    [InlineData("LostFinancial", 0, false)]
    [InlineData("ReceiptFinancial", 0, false)]
    [InlineData("CancelFinancial", 1, false)]
    [InlineData("RevokeFinancial", 1, false)]
    [InlineData("LostRemove", 1, true)]
    [InlineData("ReceiptRemove", 1, true)]
    public async Task FinancialPrefixSurvivesLaterSignatureFailureAndNeverReceivesFalseRollback(string fault, int confirmed, bool removed)
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var before = await FinancialAsync(db); int id = Assert.Single(before.Properties.Signatures).Id;
        var boundary = new Boundary(db, fault, cancellation);
        var error = await Assert.ThrowsAsync<DocumentSignatureException>(() => new SqlDocumentSignatureStore(boundary)
            .RemoveAsync(before, id, true, cancellation.Token));
        Assert.True(error.MayHaveCommitted); Assert.Equal(confirmed, error.RemovedConfirmationTransactions);
        Assert.Equal("Signature.RemoveFinancial", boundary.Commands[0]); Assert.InRange(boundary.Commands.Count, 1, 2);
        var counts = Assert.Single(await db.QueryAsync<Counts>("Test.ActualSignaturePrefix", """
            SELECT (
                SELECT COUNT (*)
                FROM dbo.Транзакции
                WHERE КодДокументаПодтверждения = 125) AS Financial,
            (
                SELECT COUNT (*)
                FROM dbo.ПодписиДокументов
                WHERE КодПодписиДокумента = @Id) AS Signatures,
            (
                SELECT COUNT (*)
                FROM dbo.Транзакции
                WHERE КодДокументаОснования = 125
                AND КодДокументаПодтверждения IS NULL) AS Basis;
            """, new { Id = id }, default));
        Assert.Equal(0, counts.Financial); Assert.Equal(removed ? 0 : 1, counts.Signatures); Assert.Equal(1, counts.Basis);
    }

    [SqlStandFact]
    public async Task OriginalFormColumnsAndNormalSeparateFinancialCompletionPreserveBasisRows()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var before = await FinancialAsync(db);
        var boundary = new Boundary(db, "CancelRemove", cancellation);
        var receipt = await new SqlDocumentSignatureStore(boundary).RemoveAsync(before, before.Properties.Signatures.Single().Id, true, cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(DocumentSignatureOutcome.Committed, receipt.Outcome);
        Assert.Equal(1, receipt.RemovedConfirmationTransactions); Assert.Empty(receipt.Snapshot!.Properties.Signatures);
        Assert.Equal(new[] { "Signature.RemoveFinancial", "Signature.Remove" }, boundary.Commands);
    }

    /// <summary>Seeds financial rows through active original triggers/role checks; fixture rollback restores every row and type flag.</summary>
    private static async Task<DocumentSignatureSnapshot> FinancialAsync(Fixture db)
    {
        await db.ExecuteAsync("""
            INSERT dbo.ДокументыДанные (КодДокумента, ТекстДокумента) VALUES (125, N'DV-SIGN-financial-fixture');
            UPDATE dbo.ТипыДокументов SET Финансовый = 1
            WHERE КодТипаДокумента = (
                SELECT КодТипаДокумента
                FROM dbo.Документы
                WHERE КодДокумента = 125);
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (74, 'DV-SIGN-fixture');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (74, 1);
            INSERT dbo.ТипыТранзакций (КодТипаТранзакции, ТипТранзакции, ТипТранзакцииEN, КодГруппыТиповТранзакций, ГруппаАктаСверки,
                ПорядокАктаСверки, ОписаниеАктаСверки) VALUES (90001, 'DV-SIGN', 'DV-SIGN', 1, 0, 0, 'DV-SIGN');
            """);
        var scope = new DocumentSignatureScope(Origin, 125, null); var store = new SqlDocumentSignatureStore(db);
        var review = (await store.ReadAsync(scope, default))!; Assert.True(review.CanAdd(DocumentSignatureKind.Final));
        using var cancellation = new CancellationTokenSource();
        var formBoundary = new Boundary(db, "None", cancellation);
        Assert.Equal(DocumentSignatureOutcome.Committed, (await new SqlDocumentSignatureStore(formBoundary)
            .AddAsync(review, new(DocumentSignatureKind.Final, 1, false, false), default)).Outcome);
        await db.ExecuteAsync("""
            INSERT dbo.vwТранзакции (КодТипаТранзакции, КодГруппыТиповТранзакций, КодДокументаПодтверждения, КодЛицаДО, КодЛицаПОСЛЕ,
                СуммаРуб, КодВалюты, Сумма, КодРесурса, Количество) VALUES (90001, 1, 125, 1, 1, 1, 0, 1, 0, 1);
            INSERT dbo.vwТранзакции (КодТипаТранзакции, КодГруппыТиповТранзакций, КодДокументаОснования, КодЛицаДО, КодЛицаПОСЛЕ,
                СуммаРуб, КодВалюты, Сумма, КодРесурса, Количество) VALUES (90001, 1, 125, 1, 1, 1, 0, 1, 0, 1);
            """);
        var current = (await store.ReadAsync(scope, default))!;
        Assert.Equal(1, current.ConfirmationTransactionCount); Assert.True(DocumentSignatureRules.CanRemove(current, current.Properties.Signatures.Single().Id, true));
        return current;
    }

    private sealed record Counts(int Financial, int Signatures, int Basis);

    /// <summary>Original mutation port has no transaction API; faults occur around real acknowledgements/independent receipts.</summary>
    private sealed class Boundary(Fixture inner, string fault, CancellationTokenSource cancellation) : INonTransactionalDatabaseExecutor
    {
        internal List<string> Commands { get; } = [];
        public async Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            if (name == "Signature.FinancialReceipt" && fault == "ReceiptFinancial" || name == "Signature.Receipt" && fault is "ReceiptAdd" or "ReceiptRemove") throw Failure();
            var result = await inner.QueryAsync<T>(name, sql, parameters, token, type);
            if (name == "Signature.FinancialReceipt" && fault == "RevokeFinancial")
                await inner.ExecuteAsync("""
                    DELETE dbo.ДокументыВРаботе
                    WHERE КодДокумента = 125
                    AND КодСотрудника = 1
                    """);
            return result;
        }
        public async Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Commands.Add(name); var values = Assert.IsType<Dictionary<string, object?>>(parameters);
            Assert.DoesNotContain("TRANSACTION", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UPDLOCK", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("HOLDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            if (name == "Signature.Add")
            {
                Assert.Contains("Дата", sql); Assert.Contains("GETUTCDATE()", sql); Assert.Contains("SELECT @@IDENTITY AS Id", sql);
                Assert.IsType<byte>(values["ТипПодписи"]); Assert.All(values.Where(x => x.Key != "ТипПодписи"), x => Assert.IsType<int>(x.Value));
                var columns = sql[(sql.IndexOf('(') + 1)..sql.IndexOf(')')].Split(',');
                if (values.ContainsKey("Page"))
                {
                    Assert.Equal(values.ContainsKey("КодШтампа") ? 11 : 10, values.Count);
                    Assert.All(new[] { "Page", "X", "Y", "Zoom", "Rotate" }, field => Assert.Contains(field, columns));
                    if (!values.ContainsKey("КодШтампа")) Assert.DoesNotContain("КодШтампа", columns);
                }
                else
                {
                    Assert.Equal(values.ContainsKey("КодИзображенияДокумента") ? 5 : 4, values.Count);
                    foreach (string field in new[] { "КодШтампа", "Page", "X", "Y", "Zoom", "Rotate" }) Assert.DoesNotContain(field, columns);
                }
                if (!values.ContainsKey("КодИзображенияДокумента")) Assert.DoesNotContain("КодИзображенияДокумента", sql);
            }
            else
            {
                Assert.Single(values); Assert.IsType<int>(values.Single().Value);
                Assert.StartsWith(name == "Signature.RemoveFinancial" ? """
                    DELETE vwТранзакции
                    WHERE КодДокументаПодтверждения = @DocID;
                    """ :
                    """
                        DELETE
                        FROM ПодписиДокументов
                        WHERE КодПодписиДокумента = @ID;
                        """, sql);
            }
            if (name == "Signature.Remove" && fault == "BeforeSignature") throw Failure();
            var result = await inner.ExecuteNonAtomicAsync<T>(name, sql, parameters, token, type);
            if (fault == "InvalidIdentity") typeof(T).GetProperty("Id")!.SetValue(result.Single(), 0m);
            if (name == "Signature.Add" && fault == "LostAdd" || name == "Signature.RemoveFinancial" && fault == "LostFinancial" || name == "Signature.Remove" && fault == "LostRemove") throw Failure();
            if (name == "Signature.Add" && fault == "CancelAdd" || name == "Signature.RemoveFinancial" && fault == "CancelFinancial" || name == "Signature.Remove" && fault == "CancelRemove") cancellation.Cancel();
            return result;
        }
        private static DatabaseFailureException Failure() => new(DatabaseFailureKind.Unavailable, Guid.NewGuid(), false);
    }
}
