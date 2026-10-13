using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Actual original individual grant effects with external rollback isolation; fault port exposes no transaction API.</summary>
[Collection("SQL stand")]
public sealed class SharedGrantPatternSqlStandTests
{
    [SqlStandTheory]
    [InlineData("BeforeSecond", 1, false)]
    [InlineData("LostSecond", 1, true)]
    [InlineData("ReceiptSecond", 1, true)]
    [InlineData("CancelFirst", 1, false)]
    [InlineData("RevokeFirst", 1, false)]
    [InlineData("LostFirst", 0, false)]
    [InlineData("ReceiptFirst", 0, false)]
    public async Task LaterFailureRetainsActualOriginalPrefixAndNeverRetries(string fault, int confirmed, bool secondChanged)
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = (await new SqlFolderWriter(database).CreateAsync(new(1), "DV-GR-" + Guid.NewGuid().ToString("N"), default))!.Key;
        var store = new SqlSharedFolderStore(database, database);
        var originals = (await store.EditGrantsAsync(folder,
            [new(2, SharedFolderAccess.ReadOnly, null), new(3, SharedFolderAccess.ReadOnly, null)], default)).Grants;
        // The original one-folder notification trigger assumes one owner in inserted/deleted.
        // Transfer two owned fixture folders together so revocation is real without that legacy scalar-subquery defect.
        int? secondFolder = fault == "RevokeFirst" ? (await new SqlFolderWriter(database).CreateAsync(new(1),
            "DV-GR-" + Guid.NewGuid().ToString("N"), default))!.Key.FolderId : null;
        var boundary = new Boundary(database, fault, cancellation, folder, secondFolder);
        var provider = new SqlSharedFolderStore(database, boundary);
        var error = await Assert.ThrowsAsync<SharedFolderException>(() => provider.EditGrantsAsync(folder,
            [new(2, null, originals.Single(grant => grant.RecipientId == 2)),
                new(3, SharedFolderAccess.FullAccess, originals.Single(grant => grant.RecipientId == 3))], cancellation.Token));
        Assert.True(error.MayHaveCommitted); Assert.Equal(confirmed, error.ConfirmedCount);
        Assert.Equal("Shared.GrantRemove", boundary.Commands[0]); Assert.InRange(boundary.Commands.Count, 1, 2);
        var actual = await database.QueryAsync<Actual>("Test.ActualGrant", """
            SELECT КодСотрудника AS Recipient,
            Права AS Access
            FROM dbo.ПапкиДокументовОбщийДоступ
            WHERE КодПапкиДокументов = @FolderId
            ORDER BY КодСотрудника;
            """, new { folder.FolderId }, default);
        var remaining = Assert.Single(actual); Assert.Equal(3, remaining.Recipient);
        Assert.Equal(secondChanged ? (byte)1 : (byte)0, remaining.Access);
    }

    [SqlStandFact]
    public async Task OriginalSameRightsCommandStillUpdatesServerAuditAndSurvivesLateCancellation()
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = (await new SqlFolderWriter(database).CreateAsync(new(1), "DV-GR-" + Guid.NewGuid().ToString("N"), default))!.Key;
        var store = new SqlSharedFolderStore(database, database);
        var first = Assert.Single((await store.EditGrantsAsync(folder, [new(2, SharedFolderAccess.ReadOnly, null)], default)).Grants);
        await Task.Delay(20); // Distinguish original datetime audit ticks; no application timer or UI blocking.
        var boundary = new Boundary(database, "CancelRights", cancellation, folder);
        var receipt = await new SqlSharedFolderStore(database, boundary).EditGrantsAsync(folder,
            [new(2, first.Access, first)], cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(SharedGrantOutcome.Completed, receipt.Outcome);
        var after = Assert.Single(receipt.Grants); Assert.Equal(first.Id, after.Id); Assert.Equal(first.Access, after.Access);
        Assert.Equal(1, after.ModifiedBy); Assert.True(after.ModifiedUtc > first.ModifiedUtc);
        Assert.Equal(new[] { "Shared.GrantRights" }, boundary.Commands);
    }

    [SqlStandFact]
    public async Task SourceInputOrderAndActualScopeIdentityArePreservedForIndividualAdds()
    {
        await using var database = await Fixture.CreateAsync(); using var cancellation = new CancellationTokenSource();
        var folder = (await new SqlFolderWriter(database).CreateAsync(new(1), "DV-GR-" + Guid.NewGuid().ToString("N"), default))!.Key;
        var boundary = new Boundary(database, "None", cancellation, folder);
        var receipt = await new SqlSharedFolderStore(database, boundary).EditGrantsAsync(folder,
            [new(3, SharedFolderAccess.ReadOnly, null), new(2, SharedFolderAccess.ReadOnly, null)], default);
        Assert.Equal(SharedGrantOutcome.Completed, receipt.Outcome); Assert.Equal(new[] { 3, 2 }, boundary.AddedRecipients);
        Assert.Equal(2, receipt.Grants.Count); Assert.All(receipt.Grants, grant => Assert.True(grant.Id > 0));
        Assert.Equal(new[] { "Shared.GrantAdd", "Shared.GrantAdd" }, boundary.Commands);
    }

    private sealed record Actual(int Recipient, byte Access);

    /// <summary>Failure around exact original responses/receipts; the fixture alone owns test rollback and synthetic ownership changes.</summary>
    private sealed class Boundary(Fixture inner, string fault, CancellationTokenSource cancellation, WorkFolderKey folder, int? secondFolder = null)
        : INonTransactionalDatabaseExecutor
    {
        internal List<string> Commands { get; } = [];
        internal List<int> AddedRecipients { get; } = [];
        private int receipts;

        public async Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text)
        {
            if (name == "Shared.GrantReceipt")
            {
                receipts++;
                if (fault == "ReceiptFirst" && receipts == 1 || fault == "ReceiptSecond" && receipts == 2) throw Failure();
            }
            var result = await inner.QueryAsync<T>(name, sql, parameters, token, type);
            if (name == "Shared.GrantReceipt" && fault == "RevokeFirst" && receipts == 1)
            {
                Assert.NotNull(secondFolder);
                await inner.ExecuteAsync("""
                    UPDATE dbo.ПапкиДокументов SET КодСотрудника = 2
                    WHERE КодПапкиДокументов IN (@FolderId, @SecondFolder)
                    """,
                    new { folder.FolderId, SecondFolder = secondFolder });
                Assert.Equal(2, Assert.Single(await inner.QueryAsync<int>("Test.ActualOwner",
                    """
                        SELECT КодСотрудника
                        FROM dbo.ПапкиДокументов
                        WHERE КодПапкиДокументов = @FolderId
                        """, new { folder.FolderId }, default)));
            }
            return result;
        }

        public async Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token,
            CommandType type = CommandType.Text)
        {
            Commands.Add(name); var values = Assert.IsType<Dictionary<string, object?>>(parameters);
            Assert.DoesNotContain("TRANSACTION", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UPDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("HOLDLOCK", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Изменил", sql); Assert.DoesNotContain("Изменено", sql);
            Assert.DoesNotContain("xml", sql, StringComparison.OrdinalIgnoreCase);
            if (name == "Shared.GrantAdd")
            {
                Assert.Equal(3, values.Count); Assert.IsType<byte>(values["Rights"]); AddedRecipients.Add(Assert.IsType<int>(values["ClientID"]));
                Assert.Contains("SELECT SCOPE_IDENTITY() AS Id", sql); Assert.IsType<int>(values["FolderID"]);
            }
            else
            {
                Assert.IsType<int>(values["ID"]); Assert.Equal(name == "Shared.GrantRights" ? 2 : 1, values.Count);
                if (name == "Shared.GrantRights") Assert.IsType<byte>(values["Rights"]);
            }
            if (fault == "BeforeSecond" && Commands.Count == 2) throw Failure();
            var result = await inner.ExecuteNonAtomicAsync<T>(name, sql, parameters, token, type);
            if (fault == "LostFirst" && Commands.Count == 1 || fault == "LostSecond" && Commands.Count == 2) throw Failure();
            if (fault == "CancelFirst" && Commands.Count == 1 || fault == "CancelRights" && name == "Shared.GrantRights") cancellation.Cancel();
            return result;
        }

        private static DatabaseFailureException Failure() => new(DatabaseFailureKind.Unavailable, Guid.NewGuid(), false);
    }
}
