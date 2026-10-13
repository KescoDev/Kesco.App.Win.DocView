using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original rule writes with real trigger effects and externally owned rollback; the fault port has no transaction API.</summary>
[Collection("SQL stand")]
public sealed class FolderRuleCrudPatternSqlStandTests
{
    [SqlStandFact]
    public async Task OriginalFieldSetActualIdentityAndNullableUpdateHaveSeparateReceipts()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var boundary = new Boundary(db, "None", cancellation);
        var store = new SqlFolderRuleStore(boundary);
        var definition = new FolderRuleDefinition("DV-RULE-fields", SenderId: 2, RecipientId: 1, SignerId: 1,
            TypeId: 1, PersonId: 1, RelatedDocumentId: 123, MessageText: "a\r\n[%]_", NotSignerId: 3,
            NotPersonId: 2, UnrelatedDocumentId: 124);
        var first = (await store.SaveAsync(folder, definition, null, default)).Rule!;
        Assert.True(first.Id > 0); Assert.Equal(definition, first.Definition); Assert.Equal(1, first.ModifiedBy);
        var changed = definition with { Name = "DV-RULE-updated", SenderId = null, TypeId = null, RelatedDocumentId = null };
        var after = await store.SaveAsync(folder, changed, first, default);
        Assert.Equal(FolderRuleOutcome.Completed, after.Outcome); Assert.Equal(first.Id, after.Rule!.Id); Assert.Equal(changed, after.Rule.Definition);
        Assert.Equal(FolderRuleOutcome.Unchanged, (await store.SaveAsync(folder, changed, after.Rule, default)).Outcome);
        Assert.Equal(new[] { "FolderRule.Save", "FolderRule.Save" }, boundary.Commands);
        Assert.Equal(new[] { first.Id }, await ActualIds(db, folder));
    }

    [SqlStandTheory]
    [InlineData("LostSave")]
    [InlineData("ReceiptSave")]
    [InlineData("NullIdentity")]
    public async Task UnconfirmedSaveDoesNotReplayOrManufactureAnIdentity(string fault)
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var boundary = new Boundary(db, fault, cancellation);
        var error = await Assert.ThrowsAsync<FolderRuleException>(() => new SqlFolderRuleStore(boundary).SaveAsync(folder,
            new("DV-RULE-fault", MessageText: "raw"), null, default));
        Assert.True(error.MayHaveChangedRules); Assert.Equal(0, error.VerifiedDeleted);
        Assert.Single(boundary.Commands); Assert.Single(await ActualIds(db, folder));
    }

    [SqlStandFact]
    public async Task ActorReadFailureRejectsBeforeOriginalWrite()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var boundary = new Boundary(db, "ActorFailure", cancellation);
        var error = await Assert.ThrowsAsync<FolderRuleException>(() => new SqlFolderRuleStore(boundary).SaveAsync(folder,
            new("DV-RULE-before", MessageText: "raw"), null, default));
        Assert.False(error.MayHaveChangedRules); Assert.Empty(boundary.Commands); Assert.Empty(await ActualIds(db, folder));
    }

    [SqlStandFact]
    public async Task NormalSaveReceiptSurvivesLateCallerCancellation()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var boundary = new Boundary(db, "CancelSave", cancellation);
        var receipt = await new SqlFolderRuleStore(boundary).SaveAsync(folder, new("DV-RULE-cancel", MessageText: "raw"), null, cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(FolderRuleOutcome.Completed, receipt.Outcome);
        Assert.Equal(receipt.Rule!.Id, Assert.Single(await ActualIds(db, folder))); Assert.Single(boundary.Commands);
    }

    [SqlStandTheory]
    [InlineData("BeforeSecond", 1, 1)]
    [InlineData("LostSecond", 1, 0)]
    [InlineData("ReceiptSecond", 1, 0)]
    [InlineData("LostFirst", 0, 1)]
    [InlineData("ReceiptFirst", 0, 1)]
    [InlineData("CancelFirst", 1, 1)]
    [InlineData("StaleSecond", 1, 1)]
    [InlineData("RevokeFirst", 1, 1)]
    public async Task IndividualDeletesRetainVerifiedPrefixWithoutAFalseRollback(string fault, int verified, int remaining)
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        var first = (await store.SaveAsync(folder, new("DV-RULE-first", MessageText: "one"), null, default)).Rule!;
        var second = (await store.SaveAsync(folder, new("DV-RULE-second", MessageText: "two"), null, default)).Rule!;
        int? other = fault == "RevokeFirst" ? (await Folder(db)).FolderId : null;
        var boundary = new Boundary(db, fault, cancellation, folder, second.Id, other);
        var error = await Assert.ThrowsAsync<FolderRuleException>(() => new SqlFolderRuleStore(boundary).DeleteRulesAsync([first, second], cancellation.Token));
        Assert.True(error.MayHaveChangedRules); Assert.Equal(verified, error.VerifiedDeleted);
        Assert.Equal(remaining, (await ActualIds(db, folder)).Count);
        Assert.Equal(first.Id, boundary.DeletedIds[0]); Assert.InRange(boundary.Commands.Count, 1, 2);
        if (boundary.DeletedIds.Count > 1) Assert.Equal(second.Id, boundary.DeletedIds[1]);
    }

    [SqlStandFact]
    public async Task SourceInputOrderAndFinalReceiptSurviveLateCancellation()
    {
        await using var db = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = await Folder(db); var store = new SqlFolderRuleStore(db);
        var first = (await store.SaveAsync(folder, new("DV-RULE-a", MessageText: "one"), null, default)).Rule!;
        var second = (await store.SaveAsync(folder, new("DV-RULE-b", MessageText: "two"), null, default)).Rule!;
        var boundary = new Boundary(db, "CancelSecond", cancellation);
        var result = await new SqlFolderRuleStore(boundary).DeleteRulesAsync([second, first], cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(FolderRuleOutcome.Completed, result.Outcome); Assert.Equal(2, result.Deleted);
        Assert.Equal(new[] { second.Id, first.Id }, boundary.DeletedIds); Assert.Empty(await ActualIds(db, folder));
    }

    private static async Task<WorkFolderKey> Folder(Fixture db) =>
        (await new SqlFolderWriter(db).CreateAsync(new(1), "DV-RULE-" + Guid.NewGuid().ToString("N"), default))!.Key;
    private static Task<IReadOnlyList<int>> ActualIds(Fixture db, WorkFolderKey folder) => db.QueryAsync<int>("Test.ActualRules",
        """
            SELECT КодПравилаПапкиДокументов
            FROM dbo.ПравилаПапкиДокументов
            WHERE КодПапкиДокументов = @FolderId
            ORDER BY КодПравилаПапкиДокументов
            """, new { folder.FolderId }, default);

    /// <summary>Owned rollback fixture alone executes SQL; injected faults occur around original commands or independent receipts.</summary>
    private sealed class Boundary(Fixture inner, string fault, CancellationTokenSource cancellation,
        WorkFolderKey? folder = null, int? nextId = null, int? otherFolder = null) : INonTransactionalDatabaseExecutor
    {
        internal List<string> Commands { get; } = [];
        internal List<int> DeletedIds { get; } = [];
        private int receipts;
        public async Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text)
        {
            if (name == "FolderRule.Actor" && fault == "ActorFailure") throw Failure();
            Assert.DoesNotContain("UPDLOCK", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("HOLDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            if (name == "FolderRule.Crud.Receipt")
            {
                receipts++; Assert.False(token.IsCancellationRequested);
                if (fault == "ReceiptSave" || fault == "ReceiptFirst" && receipts == 1 || fault == "ReceiptSecond" && receipts == 2) throw Failure();
            }
            var result = await inner.QueryAsync<T>(name, sql, args, token, type);
            if (name == "FolderRule.Crud.Receipt" && receipts == 1)
            {
                if (fault == "StaleSecond") await inner.ExecuteAsync("""
                    UPDATE dbo.ПравилаПапкиДокументов SET Сообщение = 'changed'
                    WHERE КодПравилаПапкиДокументов = @Id
                    """, new { Id = nextId });
                if (fault == "RevokeFirst") await inner.ExecuteAsync("""
                    UPDATE dbo.ПапкиДокументов SET КодСотрудника = 2
                    WHERE КодПапкиДокументов IN (@FolderId, @Other)
                    """, new { folder!.FolderId, Other = otherFolder });
            }
            return result;
        }
        public async Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? args, CancellationToken token, CommandType type = CommandType.Text)
        {
            Commands.Add(name); var values = Assert.IsType<Dictionary<string, object?>>(args);
            Assert.DoesNotContain("TRANSACTION", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("UPDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("HOLDLOCK", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("Изменил", sql); Assert.DoesNotContain("Изменено", sql);
            Assert.DoesNotContain("OUTPUT", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("dbo.", sql);
            Assert.DoesNotContain("Originals", values.Keys); Assert.DoesNotContain("EmployeeId", values.Keys);
            if (name == "FolderRule.Delete")
            {
                Assert.Equal("""
                    DELETE
                    FROM vwПравилаПапкиДокументов
                    WHERE КодПравилаПапкиДокументов = @ID;
                    SELECT 1 AS Responded;
                    """, sql);
                Assert.Single(values); DeletedIds.Add(Assert.IsType<int>(values["ID"]));
            }
            else
            {
                var source = new[] { "Описание", "Режим", "РежимПоискаТипов", "КодСотрудникаОтправителя", "КодСотрудникаПолучателя", "КодСотрудникаПодписавшего", "КодТипаДокумента", "КодЛица", "КодДокумента", "Сообщение", "КодСотрудникаНеПодписавшего", "КодОтсутствующегоЛица", "КодДокументаНеСвязаного" };
                if (sql.StartsWith("INSERT", StringComparison.Ordinal))
                {
                    var columns = sql[(sql.IndexOf('(') + 1)..sql.IndexOf(')')].Split(',');
                    Assert.Equal(source.Append("КодПапкиДокументов").Order(), columns.Order()); Assert.Equal(14, values.Count);
                }
                else
                {
                    var columns = sql[(sql.IndexOf(" SET ", StringComparison.Ordinal) + 5)..sql.IndexOf(" WHERE ", StringComparison.Ordinal)].Split(',').Select(x => x.Split('=')[0]);
                    Assert.Equal(source.Order(), columns.Order()); Assert.DoesNotContain("FolderId", values.Keys); Assert.Equal(14, values.Count);
                }
            }
            if (fault == "BeforeSecond" && Commands.Count == 2) throw Failure();
            if (fault == "NullIdentity") sql = sql.Replace("SCOPE_IDENTITY()", "CAST(NULL AS decimal(38,0))", StringComparison.Ordinal);
            var result = await inner.ExecuteNonAtomicAsync<T>(name, sql, args, token, type);
            if (fault == "LostSave" || fault == "LostFirst" && Commands.Count == 1 || fault == "LostSecond" && Commands.Count == 2) throw Failure();
            if (fault == "CancelSave" || fault == "CancelFirst" && Commands.Count == 1 || fault == "CancelSecond" && Commands.Count == 2) cancellation.Cancel();
            return result;
        }
        private static DatabaseFailureException Failure() => new(DatabaseFailureKind.Unavailable, Guid.NewGuid(), true);
    }
}
