using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Dapper;

namespace DocView.Tests;

public sealed class ExternalFolderNavigationTests
{
    [Fact]
    public void AllElevenOriginalContextValuesPreserveReservedMailsAndNone()
    {
        Assert.Equal(11, Enum.GetValues<LegacyWorkspaceContext>().Length);
        Assert.Equal(-1, (int)LegacyWorkspaceContext.None); Assert.Equal(0, (int)LegacyWorkspaceContext.Catalog);
        Assert.Equal(9, (int)LegacyWorkspaceContext.Mails);
        Assert.Throws<DeliveryRefusalException>(() => new ExternalContextProjection(new(LegacyWorkspaceContext.Mails), (_, _) => throw new Exception(), (_, _, _) => throw new Exception()));
    }

    [Theory]
    [InlineData("../foreign")]
    [InlineData("a/../../foreign")]
    [InlineData("/foreign")]
    [InlineData("C:\\foreign")]
    [InlineData(".. \\foreign")]
    [InlineData("child.")]
    [InlineData("child/./other")]
    [InlineData("child//other")]
    [InlineData("child:stream")]
    public void RelativeSourceCannotEscapeOrUseWindowsNormalizationAliases(string path)
        => Assert.Throws<DeliveryRefusalException>(() => ExternalFolderCatalog.WithinRoot(Path.GetTempPath(), path));

    [Fact]
    public async Task AuthorizedRelativeFaxUsesOriginalServersAndPerOpenRecheckNotConfiguredSingleFolder()
    {
        var source = new CatalogPorts(); source.Rows.AddRange([new(3, FaxDirection.Incoming, "One", "first"), new(8, FaxDirection.Incoming, "Two", "second")]);
        source.Servers.Add(new(1, "server", Path.GetTempPath(), Path.GetTempPath(), Path.GetTempPath()));
        var catalog = new ExternalFolderCatalog(source, source, source);
        var page = await catalog.ReadFaxAsync(7, FaxDirection.Incoming, 0, true, default);
        Assert.Equal(new[] { 3, 8 }, page.Items.Select(row => row.Id));
        string root = await catalog.ResolveFaxAsync(7, page.Items[1], default);
        Assert.Equal(ExternalFolderCatalog.WithinRoot(Path.GetTempPath(), "second"), root);
        source.Rows.RemoveAt(1);
        var denial = await Assert.ThrowsAsync<DeliveryRefusalException>(() => catalog.ResolveFaxAsync(7, page.Items[1], default));
        Assert.Equal(DeliveryIssue.Denied, denial.Issue); Assert.Equal(1, source.Probes);
    }

    [Fact]
    public async Task ChangedRelativeFolderIsNotRedirectedAndAbsoluteFolderDoesNotInvokeEffectfulDiscovery()
    {
        var ports = new CatalogPorts(); var captured = new AuthorizedFaxFolder(9, FaxDirection.Outgoing, "Allowed", Path.GetTempPath()); ports.Rows.Add(captured);
        var catalog = new ExternalFolderCatalog(ports, ports, ports);
        Assert.Equal(Path.GetFullPath(Path.GetTempPath()), await catalog.ResolveFaxAsync(7, captured, default)); Assert.Equal(0, ports.ServerReads);
        ports.Rows[0] = captured with { Path = "elsewhere" };
        var failure = await Assert.ThrowsAsync<DeliveryRefusalException>(() => catalog.ResolveFaxAsync(7, captured, default));
        Assert.Equal(DeliveryIssue.SourceChanged, failure.Issue); Assert.Equal(1, ports.Probes);
    }

    [Fact]
    public async Task ScannerUsesItsOwnRootAndInvalidConfiguredRootDoesNotSilentlyFallback()
    {
        var ports = new CatalogPorts(); ports.Servers.Add(new(1, "server", Path.GetTempPath(), Path.GetTempPath(), "unrelated"));
        var catalog = new ExternalFolderCatalog(ports, ports, ports);
        Assert.Equal(Path.GetFullPath(Path.GetTempPath()), await catalog.ResolveScannerAsync(7, null, default));
        Assert.Equal(IncomingFolderKind.Scanner, ports.LastKind);
        ports.Accessible = false;
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => catalog.ResolveScannerAsync(7, Path.GetTempPath(), default));
        Assert.Equal(1, ports.ServerReads);
    }

    [Theory]
    [InlineData(FaxDirection.Incoming)]
    [InlineData(FaxDirection.Outgoing)]
    public async Task SqlFaxPagesRetainAllVisibleFoldersWithSourceCaptionAndDirection(FaxDirection direction)
    {
        var database = new DatabasePorts { Direction = direction, Count = 101 };
        var reader = new SqlAuthorizedFaxFolderReader(database);
        var page = await reader.ReadAsync(7, direction, 100, false, default);
        Assert.Equal(100, page.Items.Length); Assert.True(page.HasMore); Assert.All(page.Items, row => Assert.Equal(direction, row.Direction));
        SqlTokenAssert.Contains("FROM vwПапкиФаксов WHERE Direction=@Direction", database.Sql);
        SqlTokenAssert.Contains("ПапкаФаксовЛат", database.Sql); SqlTokenAssert.Contains("ROW_NUMBER()", database.Sql);
        SqlTokenAssert.Contains("SID=SUSER_SID()", database.Sql); SqlTokenAssert.DoesNotContain("UPDATE", database.Sql);
        Assert.Equal(201, database.Parameters!.GetType().GetProperty("EndRow")!.GetValue(database.Parameters));
        database.Count = 0; Assert.Null(await reader.FindAsync(7, 3, direction, true, default));
    }
    [Fact]
    public async Task FirstScannerRootDenialDoesNotSilentlySelectAnotherArchive()
    {
        var ports = new CatalogPorts { Accessible = false };
        ports.Servers.Add(new(1, "first", "archive", Path.GetTempPath(), Path.GetTempPath()));
        ports.Servers.Add(new(2, "second", "archive", Path.GetTempPath(), Path.GetTempPath()));
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => new ExternalFolderCatalog(ports, ports, ports).ResolveScannerAsync(7, null, default));
        Assert.Equal(1, ports.Probes);
    }
    [Fact]
    public async Task InitiatingDiscoveryCancellationWaitsForActualSqlDrainAndCannotReplay()
    {
        var database = new DatabasePorts { DiscoveryDrain = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var cancellation = new CancellationTokenSource();
        var reader = new SqlExternalArchiveServerReader(database, database); var reading = reader.ReadAsync(7, cancellation.Token);
        cancellation.Cancel(); await database.DrainEntered.Task;
        Assert.False(reading.IsCompleted); database.DiscoveryDrain.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(7, default)); Assert.Equal(1, database.Discoveries);
    }

    [Fact]
    public async Task DuplicateOrWrongDirectionFolderRowsRefuseRatherThanExposePartialAuthority()
    {
        var database = new DatabasePorts { Count = 2, Duplicate = true };
        var reader = new SqlAuthorizedFaxFolderReader(database);
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => reader.ReadAsync(7, FaxDirection.Incoming, 0, true, default));
        database.Duplicate = false; database.Direction = FaxDirection.Outgoing;
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => reader.ReadAsync(7, FaxDirection.Incoming, 0, true, default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => reader.ReadAsync(7, FaxDirection.Incoming, 1, true, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalDiscoverySuccessOrFailureIsNotAutomaticallyReplayed(bool fail)
    {
        var database = new DatabasePorts { DiscoveryFails = fail };
        var reader = new SqlExternalArchiveServerReader(database, database);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (fail) await Assert.ThrowsAsync<IOException>(() => reader.ReadAsync(7, default));
            else
            {
                var result = await reader.ReadAsync(7, default);
                Assert.Equal("scan-root", Assert.Single(result).ScanPath); Assert.Equal("fax-root", result[0].FaxPath);
            }
        }
        Assert.Equal(1, database.Discoveries);
        await Assert.ThrowsAsync<DeliveryRefusalException>(() => reader.ReadAsync(8, default));
    }

    [Theory]
    [InlineData(LegacyWorkspaceContext.FaxIn)]
    [InlineData(LegacyWorkspaceContext.FaxOut)]
    [InlineData(LegacyWorkspaceContext.Scaner)]
    [InlineData(LegacyWorkspaceContext.SystemFolder)]
    public async Task IndependentExternalContextsClearRevokedRefreshAndRejectStaleRows(LegacyWorkspaceContext kind)
    {
        bool revoked = false; int opens = 0;
        ExternalContextEntry Row() => kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut
            ? new("Fax", Fax: new(3, kind == LegacyWorkspaceContext.FaxIn ? FaxDirection.Incoming : FaxDirection.Outgoing, "Fax", "folder")) : new("Child", "child");
        await using var model = new ExternalContextProjection(new(kind, Path.GetTempPath()), (_, _) =>
            revoked ? throw new DeliveryRefusalException(DeliveryIssue.Denied) : Task.FromResult(new ExternalContextPage([Row()], kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut ? null : Path.GetTempPath(), false)),
            (_, _, _) => { opens++; return Task.CompletedTask; });
        Assert.Null(model.Page); await model.RefreshAsync(); var old = model.Page!.Items[0]; model.Selected = old;
        await model.OpenAsync(); Assert.Equal(1, opens);
        await model.RefreshAsync(); model.Selected = old; Assert.Null(model.Selected);
        revoked = true; await model.RefreshAsync(); Assert.Null(model.Page); Assert.False(model.CanOpen);
        await model.OpenAsync(); Assert.Equal(1, opens);
    }

    [Fact]
    public async Task DirectoryBackNextAndRefreshUseConfirmedLocationsAndNeverImport()
    {
        var seen = new List<ExternalContextLocation>(); int opens = 0;
        await using var model = new ExternalContextProjection(new(LegacyWorkspaceContext.Scaner, Path.GetTempPath()), (location, _) =>
        {
            seen.Add(location); return Task.FromResult(new ExternalContextPage([new("child", "child")], location.Path, true, "next-cursor"));
        }, (_, _, _) => { opens++; return Task.CompletedTask; });
        await model.RefreshAsync(); model.Selected = model.Page!.Items[0]; await model.NavigateAsync();
        Assert.EndsWith("child", model.Location.Path); Assert.True(model.CanBack);
        await model.NextAsync(); Assert.Equal(100, model.Location.Offset); Assert.Equal("next-cursor", seen[^1].Continuation);
        await model.BackAsync(); Assert.Equal(Path.GetTempPath(), model.Location.Path); Assert.Equal(0, model.Location.Offset); Assert.False(model.CanBack);
        await model.RefreshAsync(); Assert.Null(model.Selected); Assert.Equal(0, opens);
    }

    [Fact]
    public async Task BusyDuplicateRefreshJoinsAndCloseCancelsWithoutPublishingLatePage()
    {
        int reads = 0; var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var model = new ExternalContextProjection(new(LegacyWorkspaceContext.SystemFolder, Path.GetTempPath()), async (_, token) =>
        { reads++; entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return new([], Path.GetTempPath(), false); }, (_, _, _) => Task.CompletedTask);
        var first = model.RefreshAsync(); await entered.Task; var second = model.RefreshAsync(); Assert.Same(first, second); Assert.True(model.IsBusy);
        await model.DisposeAsync(); await first; Assert.Equal(1, reads); Assert.Null(model.Page);
        await model.RefreshAsync(); Assert.Equal(1, reads);
    }

    [Fact]
    public async Task LocalDirectoryPagesRemainBoundedAndSourceBoundAcrossTwoIndependentOwners()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-R07-folders-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            for (int index = 0; index < 205; index++) Directory.CreateDirectory(Path.Combine(root, index.ToString("D4")));
            await using var first = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            await using var second = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            var page1 = await first.ReadDirectoriesAsync(null, default); Assert.Equal(100, page1.Items.Length);
            var page2 = await first.ReadDirectoriesAsync(page1.Continuation, default); Assert.Equal(100, page2.Items.Length);
            var page3 = await first.ReadDirectoriesAsync(page2.Continuation, default); Assert.Equal(5, page3.Items.Length); Assert.Null(page3.Continuation);
            Assert.Equal(205, page1.Items.Concat(page2.Items).Concat(page3.Items).Select(row => row.Name).Distinct().Count());
            await Assert.ThrowsAsync<DeliveryRefusalException>(() => second.ReadDirectoriesAsync(page1.Continuation, default).AsTask());
            await Assert.ThrowsAsync<DeliveryRefusalException>(() => first.ReadDirectoriesAsync("malformed", default).AsTask());
        }
        finally { if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); }
    }

    private sealed class CatalogPorts : IAuthorizedFaxFolderReader, IExternalArchiveServerReader, IExternalDirectoryAccess
    {
        internal readonly List<AuthorizedFaxFolder> Rows = []; internal readonly List<ExternalArchiveServer> Servers = [];
        internal int Probes, ServerReads; internal bool Accessible = true; internal IncomingFolderKind LastKind;
        public Task<AuthorizedFaxFolderPage> ReadAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token)
            => Task.FromResult(new AuthorizedFaxFolderPage(Rows.Where(row => row.Direction == direction).Skip(offset).Take(100).ToImmutableArray(), false));
        public Task<AuthorizedFaxFolder?> FindAsync(int actor, int folder, FaxDirection direction, bool russian, CancellationToken token)
            => Task.FromResult(Rows.SingleOrDefault(row => row.Id == folder && row.Direction == direction));
        public Task<IReadOnlyList<ExternalArchiveServer>> ReadAsync(int actor, CancellationToken token) { ServerReads++; return Task.FromResult<IReadOnlyList<ExternalArchiveServer>>(Servers); }
        public Task<bool> CanReadAsync(string path, IncomingFolderKind kind, CancellationToken token) { Probes++; LastKind = kind; return Task.FromResult(Accessible); }
    }
    [Theory]
    [InlineData(LegacyWorkspaceContext.FaxIn)]
    [InlineData(LegacyWorkspaceContext.FaxOut)]
    [InlineData(LegacyWorkspaceContext.Scaner)]
    [InlineData(LegacyWorkspaceContext.SystemFolder)]
    public async Task LocalProfilesRoundtripPerSourceAndDoNotOverwriteOtherContexts(LegacyWorkspaceContext kind)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-R07-profiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonExternalListProfileStore(root); Assert.Null(await store.ReadAsync(kind, default));
            var profile = new ExternalListProfile(kind, [new("Date", 1, 170, true), new("Name", 0, 321, true)]);
            await store.WriteAsync(profile, default); var actual = await store.ReadAsync(kind, default);
            Assert.NotNull(actual); Assert.Equal(profile.Context, actual.Context); Assert.Equal(profile.Columns, actual.Columns);
            foreach (var other in new[] { LegacyWorkspaceContext.FaxIn, LegacyWorkspaceContext.FaxOut, LegacyWorkspaceContext.Scaner, LegacyWorkspaceContext.SystemFolder }.Where(value => value != kind))
                Assert.Null(await store.ReadAsync(other, default));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        }
        finally { if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); }
    }
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(34)]
    [InlineData(2001)]
    public void CorruptExternalProfileCannotReachPresentation(double width)
    {
        Assert.Throws<InvalidDataException>(() => new ExternalListProfile(LegacyWorkspaceContext.Scaner, [new("File", 0, width, true)]).Validate());
        Assert.Throws<InvalidDataException>(() => new ExternalListProfile(LegacyWorkspaceContext.Mails, [new("File", 0, 150, true)]).Validate());
        Assert.Throws<InvalidDataException>(() => new ExternalListProfile(LegacyWorkspaceContext.Scaner, [new("../File", 0, 150, true)]).Validate());
        Assert.Throws<InvalidDataException>(() => new ExternalListProfile(LegacyWorkspaceContext.Scaner, [new("File", 0, 150, false)]).Validate());
    }
    [Fact]
    public async Task StartupFileOutsideFirstListPageIsResolvedDirectlyWithoutImportAndNextRefreshReturnsFolder()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-R07-launch-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            for (int index = 0; index < 105; index++) await File.WriteAllBytesAsync(Path.Combine(root, index.ToString("D4") + ".pdf"), [1, 2, 3]);
            await using var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var consumer = new NeverSave();
            await using var model = new AcquisitionViewModel(source, new(source, consumer, delivery), 7, AcquisitionMode.NewDocument, null);
            model.ConfigureInitialFile("0000.pdf"); await model.RefreshAsync();
            Assert.Equal("0000.pdf", Assert.Single(model.Selected).RelativeName); Assert.Single(model.Page!.Items);
            Assert.Null(model.CapturedImport); Assert.Equal(0, consumer.Calls);
            await model.RefreshAsync(); Assert.Empty(model.Selected); Assert.Equal(100, model.Page!.Items.Length); Assert.NotNull(model.Page.Continuation);
        }
        finally { if (Directory.Exists(root) && Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); }
    }
    private sealed class NeverSave : IAcquisitionSaveConsumer
    {
        internal int Calls;
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        { Calls++; throw new InvalidOperationException("StartupMustNotSave"); }
    }
    private sealed class DatabasePorts : IDatabaseExecutor, IOriginalArchiveDiscoveryExecutor
    {
        internal int Count, Discoveries; internal bool Duplicate, DiscoveryFails; internal FaxDirection Direction = FaxDirection.Incoming;
        internal string Sql = ""; internal object? Parameters;
        internal TaskCompletionSource? DiscoveryDrain;
        internal readonly TaskCompletionSource DrainEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Sql = sql; Parameters = parameters;
            if (name == "External.ServerActor") return Task.FromResult<IReadOnlyList<T>>([(T)(object)7]);
            return Task.FromResult<IReadOnlyList<T>>(Enumerable.Range(0, Count).Select(index => (T)Activator.CreateInstance(typeof(T),
                [Duplicate ? 3 : index + 3, (int)Direction, "Folder" + index, "relative" + index])!).ToArray());
        }
        public Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token)
        {
            Discoveries++; Assert.Equal(32, maximumRows);
            if (DiscoveryDrain is not null) return DrainAsync<T>(token);
            if (DiscoveryFails) throw new IOException("Unknown original discovery");
            using var table = new DataTable(); table.Columns.Add("КодАрхиваИзображений", typeof(int));
            foreach (string name in new[] { "Сервер", "СетевойПуть", "СетевойПутьScan", "СетевойПутьFax" }) table.Columns.Add(name, typeof(string));
            table.Rows.Add(1, "server", "archive-root", "scan-root", "fax-root"); using var reader = table.CreateDataReader();
            var parse = reader.GetRowParser<T>(); Assert.True(reader.Read());
            return Task.FromResult<IReadOnlyList<T>>([parse(reader)]);
        }
        private async Task<IReadOnlyList<T>> DrainAsync<T>(CancellationToken token)
        {
            try { await Task.Delay(Timeout.Infinite, token); return []; }
            finally { DrainEntered.TrySetResult(); await DiscoveryDrain!.Task; }
        }
    }
}
