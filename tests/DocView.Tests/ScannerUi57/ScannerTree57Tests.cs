using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ScannerTree57Tests
{
    private static string Root => Path.Combine(Path.GetTempPath(), "DocView.Scanner57.Fixture");
    private static IncomingFile FileRow(int i) => new(Guid.Empty, $"{i:0000}.tif", 1, new(2026,1,1), new(2026,1,1), new(2026,1,1), "", i.ToString());
    [Fact]
    public async Task EntireRecursiveDirectoryTreeDrainsOnlyDirectoryPagesWithOneOwnerAndNoFileReads()
    {
        int active = 0, maximum = 0, opened = 0, disposed = 0;
        var reader = new ExternalDirectoryTreeReader((path, _, token) =>
        {
            token.ThrowIfCancellationRequested(); opened++; maximum = Math.Max(maximum, ++active);
            return Task.FromResult<IIncomingFileSource>(new Source(path == Root ? 1000 : 3, path == Root ? Enumerable.Range(0,205).Select(i => $"child-{i:000}").ToArray() : [],
                () => { active--; disposed++; }));
        });
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.True(result.Complete); Assert.Equal(206, result.Directories.Length); Assert.Equal(0, result.Directories.Sum(row => row.Files.Length));
        Assert.All(result.Directories,row=>Assert.False(row.FilesLoaded));
        Assert.Equal(1, maximum); Assert.Equal(opened, disposed); Assert.Equal(0, active);
    }
    [Fact]
    public async Task DeniedSubtreeIsExplicitlyPartialAndOtherSiblingStillCompletes()
    {
        var reader = new ExternalDirectoryTreeReader((path, _, _) => path.EndsWith("denied")
            ? Task.FromException<IIncomingFileSource>(new UnauthorizedAccessException())
            : Task.FromResult<IIncomingFileSource>(new Source(2, path == Root ? ["denied", "accessible"] : [])));
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.False(result.Complete); Assert.Equal(Path.Combine(Root,"denied"), Assert.Single(result.UnavailableDirectories));
        Assert.Contains(result.Directories, row => row.Path.EndsWith("accessible"));
    }
    [Theory]
    [InlineData("..")]
    [InlineData("../escape")]
    public async Task EscapingDirectoryNamesNeverBecomeTraversalTargets(string child)
    {
        int opens = 0;
        var reader = new ExternalDirectoryTreeReader((_, _, _) => { opens++; return Task.FromResult<IIncomingFileSource>(new Source(1,[child])); });
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.False(result.Complete); Assert.Equal(1, opens);
    }
    [Fact]
    public async Task CancellationDrainsItsCurrentSourceAndNeverReturnsComplete()
    {
        using var cancellation = new CancellationTokenSource(); bool disposed = false;
        var source = new Source(1, [], () => disposed = true) { Blocking = true };
        var reader = new ExternalDirectoryTreeReader((_, _, _) => Task.FromResult<IIncomingFileSource>(source));
        var pending = reader.ReadAsync(Root, IncomingFolderKind.Scanner, cancellation.Token);
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(2)); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending); Assert.True(disposed);
    }
    [Fact]
    public async Task RepeatedCursorRefusesInsteadOfLoopingOrClaimingComplete()
    {
        var source = new Source(1,[]) { RepeatCursor = true };
        var reader = new ExternalDirectoryTreeReader((_, _, _) => Task.FromResult<IIncomingFileSource>(source));
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.False(result.Complete); Assert.Equal(2, source.DirectoryReads); Assert.Equal(0,source.FileReads);
    }
    [Fact]
    public async Task ScannerRootAndDescendantIdentitiesSurviveRefreshWithoutDuplicatePathRoot()
    {
        await using var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        using var catalog = CatalogWorkflowTests.Store();
        await using var workspace = new ArchiveWorkspaceViewModel(work, new(CatalogWorkflowTests.Browser(catalog)));
        var scanner = new ExternalNavigationNode(LegacyWorkspaceContext.Scaner,"Сканер","External.Scaner");
        workspace.ConfigureExternalNavigation([scanner]);
        string child = Path.Combine(Root,"child");
        var snapshot = new ExternalDirectoryTreeSnapshot(Root,[new(Root,[FileRow(1)],[child]),new(child,[FileRow(2)],[])],[]);
        workspace.ShowExternalDirectory(Root, []);
        var first = workspace.InstallScannerTree(snapshot); var selected = Assert.Single(first.Children); selected.IsSelected = true;
        var row = Assert.Single(first.Files);
        workspace.ShowExternalDirectory(child, selected.Children.Concat(selected.Files).ToArray());
        var next = workspace.InstallScannerTree(snapshot);
        Assert.Same(first,next); Assert.Same(selected,Assert.Single(next.Children)); Assert.True(selected.IsSelected); Assert.Same(row,Assert.Single(next.Files));
        Assert.Same(scanner,Assert.Single(workspace.Folders.OfType<ExternalNavigationNode>()));
        Assert.DoesNotContain(workspace.Folders.OfType<LocalFileNavigationNode>(), node => node.FullPath == Root);
        Assert.Equal("Сканер",scanner.Caption);
    }
    [Fact]
    public async Task FullFolderModeReturnsOverOneHundredFilesWithoutNextOrContentDecode()
    {
        await using var session = new LocalFolderSession(Root,new Source(205,[]), action => action(), () => { },readAllPages:true);
        await session.RefreshAsync(default); Assert.Equal(205,session.Entries.Count); Assert.False(session.HasMore);
        var first = session.Entries; await session.RefreshAsync(default); Assert.Same(first,session.Entries);
    }
    private sealed class Source(int fileCount, string[] children, Action? disposed = null) : IIncomingFileSource, IIncomingFolderBrowser
    {
        internal bool Blocking, RepeatCursor;
        internal int FileReads, DirectoryReads;
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token)
        {
            FileReads++; Started.TrySetResult(); if (Blocking) await Task.Delay(Timeout.InfiniteTimeSpan,token);
            token.ThrowIfCancellationRequested(); int offset = continuation is null ? 0 : int.Parse(continuation);
            return new(Enumerable.Range(offset,Math.Min(100,Math.Max(0,fileCount-offset))).Select(FileRow).ToImmutableArray(),
                RepeatCursor ? "0" : offset+100<fileCount ? (offset+100).ToString() : null);
        }
        public async ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? continuation, CancellationToken token)
        {
            DirectoryReads++; Started.TrySetResult(); if (Blocking) await Task.Delay(Timeout.InfiniteTimeSpan,token);
            token.ThrowIfCancellationRequested(); int offset = continuation is null ? 0 : int.Parse(continuation);
            return new IncomingDirectoryPage(children.Skip(offset).Take(100).Select(name => new IncomingDirectory(name)).ToImmutableArray(),
                RepeatCursor ? "0" : offset+100<children.Length ? (offset+100).ToString() : null);
        }
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token) => throw new InvalidOperationException("Metadata traversal must not open pixels.");
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
        { await Task.Delay(Timeout.InfiniteTimeSpan,token); yield break; }
        public ValueTask DisposeAsync() { disposed?.Invoke(); return ValueTask.CompletedTask; }
    }
}
