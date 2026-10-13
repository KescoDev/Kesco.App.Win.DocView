using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class Ui59ScannerEnumerationTests
{
    private static string Root => Path.Combine(Path.GetTempPath(), "DocView.B59.Scanner");

    [Fact]
    public async Task EagerTreeNeverReadsFilesAndDrainsDirectoryPages()
    {
        int opens = 0, disposals = 0, fileReads = 0;
        var reader = new ExternalDirectoryTreeReader((path, _, _) =>
        {
            opens++;
            return Task.FromResult<IIncomingFileSource>(new Source(path == Root ? 205 : 0,
                () => fileReads++, () => disposals++));
        });
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.True(result.Complete);
        Assert.Equal(206, result.Directories.Length);
        Assert.All(result.Directories, directory => { Assert.Empty(directory.Files); Assert.False(directory.FilesLoaded); });
        Assert.Equal(0, fileReads);
        Assert.Equal(opens, disposals);
    }

    [Fact]
    public async Task SelectedFolderAppendsBoundedFilePagesAndStopsAtEnd()
    {
        int reads = 0;
        await using var session = new LocalFolderSession(Root, new Source(0, () => reads++, () => { }), action => action(), () => { });
        await session.RefreshAsync(default);
        Assert.Equal(100, session.Entries.Count); Assert.True(session.HasMore); Assert.Equal(1, reads);
        await session.NextAsync(default);
        Assert.Equal(200, session.Entries.Count); Assert.True(session.HasMore);
        await session.NextAsync(default);
        Assert.Equal(205, session.Entries.Count); Assert.False(session.HasMore);
        await session.NextAsync(default);
        Assert.Equal(3, reads); Assert.Equal(205, session.Entries.Select(row => row.FullPath).Distinct().Count());
    }

    [Fact]
    public async Task DeniedSubtreeRemainsIncompleteWithoutReadingSiblingFiles()
    {
        var reader = new ExternalDirectoryTreeReader((path, _, _) => path != Root
            ? Task.FromException<IIncomingFileSource>(new UnauthorizedAccessException())
            : Task.FromResult<IIncomingFileSource>(new Source(1, () => throw new InvalidOperationException("Tree read files"), () => { })));
        var result = await reader.ReadAsync(Root, IncomingFolderKind.Scanner, default);
        Assert.False(result.Complete); Assert.Single(result.UnavailableDirectories);
    }

    private sealed class Source(int children, Action fileRead, Action dispose) : IIncomingFileSource, IIncomingFolderBrowser
    {
        public ValueTask<IncomingFilePage> ListAsync(string? cursor, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); fileRead();
            int offset = cursor is null ? 0 : int.Parse(cursor);
            var rows = Enumerable.Range(offset, Math.Min(100, 205 - offset))
                .Select(i => new IncomingFile(Guid.Empty, $"{i:000}.tif", 1, new(2026,1,1), new(2026,1,1), new(2026,1,1), "", i.ToString())).ToImmutableArray();
            return ValueTask.FromResult(new IncomingFilePage(rows, offset + 100 < 205 ? (offset + 100).ToString() : null));
        }
        public ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? cursor, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); int offset = cursor is null ? 0 : int.Parse(cursor);
            return ValueTask.FromResult(new IncomingDirectoryPage(Enumerable.Range(offset, Math.Min(100, Math.Max(0, children - offset)))
                .Select(i => new IncomingDirectory($"child-{i:000}")).ToImmutableArray(), offset + 100 < children ? (offset + 100).ToString() : null));
        }
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token) => throw new InvalidOperationException();
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
        { await Task.Delay(Timeout.InfiniteTimeSpan, token); yield break; }
        public ValueTask DisposeAsync() { dispose(); return ValueTask.CompletedTask; }
    }
}
