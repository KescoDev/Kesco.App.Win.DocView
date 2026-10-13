using System.Collections.Immutable;
using System.Data;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Fax;

public sealed class FaxDesktopRemediationTests
{
    [Fact]
    public async Task NativeReadBatchPreservesOneOriginalSetFieldWriteForCapturedIdsAndBit()
    {
        var database = new FaxDatabase(); var native = new SqlFaxWorkspaceStore(database, new Rights());
        var first = (await native.ReadAsync(7, 1, default))!; var second = (await native.ReadAsync(7, 2, default))!;
        var batch = new FaxReadBatch(Guid.NewGuid(), 7, 9, [new(first.Id, first.Version), new(second.Id, second.Version)], true);
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var service = new FaxWorkspaceService(native, new MissingFile(), owner);
        Assert.Equal(DeliveryState.Accepted, (await service.SetReadBatchAsync(batch, default)).State);
        Assert.Equal(DeliveryState.Accepted, (await service.SetReadBatchAsync(batch, default)).State);
        var sql = Assert.Single(database.Writes);
        SqlTokenAssert.Contains("""
            UPDATE vwФаксы SET Прочитан = @Value
            WHERE КодФакса IN (@Fax0, @Fax1)
            """, sql);
        Assert.DoesNotContain("Редактор=", sql); Assert.DoesNotContain("Изменено=", sql); Assert.DoesNotContain("Status=", sql);
        var parameters = Assert.IsType<Dictionary<string, object?>>(database.Parameters);
        Assert.Equal(1, parameters["Fax0"]); Assert.Equal(2, parameters["Fax1"]); Assert.Equal(true, parameters["Value"]);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("revoked")]
    [InlineData("foreign-folder")]
    [InlineData("duplicate")]
    public async Task OneInvalidCapturedBatchRowPreventsEveryServerWrite(string failure)
    {
        var database = new FaxDatabase(); var rights = new Rights(); var native = new SqlFaxWorkspaceStore(database, rights);
        var first = (await native.ReadAsync(7, 1, default))!; var second = (await native.ReadAsync(7, 2, default))!;
        var batch = new FaxReadBatch(Guid.NewGuid(), 7, 9, [new(first.Id, first.Version), new(second.Id, second.Version)], false);
        if (failure == "stale") batch = batch with { Targets = [new(first.Id, first.Version), new(second.Id, Guid.NewGuid())] };
        if (failure == "revoked") rights.Denied = 2;
        if (failure == "foreign-folder") database.ForeignFolder = true;
        if (failure == "duplicate") batch = batch with { Targets = [new(first.Id, first.Version), new(first.Id, first.Version)] };
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var receipt = await new FaxWorkspaceService(native, new MissingFile(), owner).SetReadBatchAsync(batch, default);
        Assert.Equal(DeliveryState.NotStarted, receipt.State); Assert.Empty(database.Writes);
    }

    [Fact]
    public async Task UnknownBatchSurvivesRefreshAndReselectionWithoutNewMutationIntent()
    {
        var database = new FaxDatabase { LoseResponse = true }; var native = new SqlFaxWorkspaceStore(database, new Rights());
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new FaxViewModel(new(native, new MissingFile(), owner), new(7, 9, FaxDirection.Incoming, false));
        await model.RefreshAsync(); model.SelectMany(model.Page!.Items);
        Assert.True(model.CanSetReadSelection); await model.SetReadSelectionAsync(true);
        Assert.Equal(DeliveryState.Unknown, model.Receipt!.State); var intent = model.Receipt.IntentId;
        await model.RefreshAsync(); model.SelectMany(model.Page!.Items); await model.SetReadSelectionAsync(false);
        Assert.False(model.CanSetReadSelection); Assert.Single(database.Writes); Assert.Equal(intent, model.Receipt.IntentId);
    }

    [Fact]
    public async Task SaveAndMailRequireSingleCurrentAuthorizedSelectionAndRefreshClearsIt()
    {
        var database = new FaxDatabase(); var native = new SqlFaxWorkspaceStore(database, new Rights());
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); int mail = 0;
        await using var model = new FaxViewModel(new(native, new MissingFile(), owner), new(7, 9, FaxDirection.Incoming, false),
            save: (_, _) => throw new InvalidOperationException("SyntheticSaveMustNotRun"), composeMail: (_, _) => { mail++; return Task.CompletedTask; });
        Assert.False(model.CanSaveSelected); Assert.False(model.CanComposeSelected);
        await model.RefreshAsync(); model.Select(model.Page!.Items[0]);
        Assert.True(model.CanSaveSelected); Assert.True(model.CanComposeSelected);
        await model.ComposeMailAsync(); Assert.Equal(1, mail);
        model.SelectMany(model.Page.Items); Assert.False(model.CanSaveSelected); Assert.False(model.CanComposeSelected);
        await model.ComposeMailAsync(); Assert.Equal(1, mail);
        await model.RefreshAsync(); Assert.Null(model.Selected); Assert.Empty(model.Selection); Assert.False(model.CanSaveSelected);
        var forged = model.Page!.Items[0] with { FolderId = 999 }; model.Select(forged); Assert.Null(model.Selected);
    }

    [Fact]
    public async Task FullServerFactsAreReadOnlyAndFormattedWithoutInventingMissingValues()
    {
        var database = new FaxDatabase(); var native = new SqlFaxWorkspaceStore(database, new Rights(), 3);
        var row = (await native.ReadAsync(7, 1, default))!;
        Assert.Equal("synthetic-csid", row.Facts!.Csid); Assert.Equal("14400", row.Facts.Speed);
        Assert.Equal("25", row.Facts.Duration); Assert.Equal(7, row.Facts.EditorId);
        Assert.Contains("CSID", Assert.Single(database.Reads)); Assert.Contains("ItemsRecv", database.Reads[0]);
        Assert.Contains("dbo.ErrorMessages", database.Reads[0]); Assert.Empty(database.Writes);
        var display = FaxPropertyDisplay.For(row);
        Assert.Equal("14400 бод", display.Single(value => value.Label == "Скорость").Value);
        Assert.Equal("25 с", display.Single(value => value.Label == "Длительность").Value);
        Assert.Equal("Да", FaxPropertyDisplay.Boolean(true)); Assert.Equal("Нет", FaxPropertyDisplay.Boolean(false));
        Assert.Contains("Synthetic status", FaxPropertyDisplay.Status(row));
        Assert.Empty(FaxPropertyDisplay.For(row with { Rights = new(false, false, false, false, false) }));
        Assert.DoesNotContain("synthetic-csid", row.ToString()); Assert.DoesNotContain("synthetic-csid", row.Facts.ToString());
    }

    [Fact]
    public void OriginalNumericFaxHintIgnoresOtherFolderMalformedAndLateNotifications()
    {
        using var owner = new FaxNotificationSession(9); int reload = 0; owner.Invalidated += () => reload++;
        owner.Notify(12, 9); owner.Notify(12, 9); owner.Notify(12, 0); owner.Notify(12, 10); owner.Notify(14, 9);
        Assert.Equal(2, reload); owner.Dispose(); owner.Notify(12, 9); Assert.Equal(2, reload);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FaxNotificationSession(0));
    }

    private sealed class Rights : IFaxOperatorRights
    {
        internal int Denied;
        public ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token) =>
            ValueTask.FromResult(new FaxRights(actorId == 7 && faxId != Denied, faxId != Denied, true, true, false));
    }
    private sealed class MissingFile : IFaxFileLocator
    { public ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token) => ValueTask.FromResult<IIncomingFileRead?>(null); }
    private sealed class FaxDatabase : INonTransactionalDatabaseExecutor
    {
        internal readonly List<string> Writes = [], Reads = [];
        internal object? Parameters;
        internal bool LoseResponse, ForeignFolder;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Reads.Add(sql);
            int? id = parameters?.GetType().GetProperty("Id")?.GetValue(parameters) as int?;
            var rows = new[] { 1, 2 }.Where(value => id is null || value == id).Select(value => new
            {
                Id = value, FolderId = ForeignFolder && value == 2 ? 10 : 9, Direction = 1, Status = 0,
                Read = value == 2, Spam = false, Saved = false, TransferEnded = new DateTime(2026, 10, 9),
                Description = "Synthetic", FileName = "synthetic.tif", Sender = "Synthetic sender", Recipient = "Synthetic recipient",
                CSID = "synthetic-csid", SenderAddress = "synthetic-from", RecipientAddress = "synthetic-to", Modem = "3",
                Speed = "14400", Duration = "25", ReceivedPages = "2", SentPages = "", EditorId = 7,
                Edited = new DateTime(2026, 10, 9), StatusMessage = "Synthetic status"
            }).ToArray();
            return Task.FromResult<IReadOnlyList<T>>(JsonSerializer.Deserialize<T[]>(JsonSerializer.Serialize(rows))!);
        }
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Writes.Add(sql); Parameters = parameters;
            if (LoseResponse) throw new OperationCanceledException();
            return Task.FromResult<IReadOnlyList<T>>([(T)(object)2]);
        }
    }
}
