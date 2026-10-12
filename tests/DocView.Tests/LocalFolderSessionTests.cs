using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class LocalFolderSessionTests
{
    [Fact]
    public async Task UnchangedMetadataAndUnrelatedFilesPreserveItemSourceWithoutUiNotification()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-Folders56-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "document.png"), [1]);
            var source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            int notifications = 0;
            await using var session = new LocalFolderSession(directory, source, action => action(), () => Interlocked.Increment(ref notifications));
            await session.RefreshAsync(default);
            var entries = session.Entries;
            var selected = Assert.Single(entries);
            Assert.Equal(1, notifications);
            for (int i = 0; i < 10; i++)
            {
                await File.WriteAllTextAsync(Path.Combine(directory, "unrelated.json"), i.ToString());
                await session.RefreshAsync(default);
                Assert.Same(entries, session.Entries);
                Assert.Same(selected, Assert.Single(session.Entries));
                Assert.Equal(1, Volatile.Read(ref notifications));
            }
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact]
    public async Task ActualReaderPagesAllSupportedFilesAndImmediateFoldersWithoutArchiveIdentity()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-Folders50-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "nested"));
            for (int i = 0; i < 205; i++) await File.WriteAllBytesAsync(Path.Combine(directory, $"{i:000}.png"), [1]);
            await File.WriteAllTextAsync(Path.Combine(directory, "unrelated.txt"), "leave unchanged");
            var source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            await using var session = new LocalFolderSession(directory, source, action => action(), () => { });
            await session.RefreshAsync(default);
            Assert.Equal(101, session.Entries.Count); Assert.True(session.HasMore);
            while (session.HasMore) await session.NextAsync(default);
            Assert.Equal(206, session.Entries.Count);
            Assert.Single(session.Entries, row => row.IsDirectory);
            Assert.DoesNotContain(session.Entries, row => row.FullPath.EndsWith(".txt"));
            Assert.Equal(205, session.Entries.Count(row => row.File is { Length: 1 }));
            Assert.Equal("leave unchanged", await File.ReadAllTextAsync(Path.Combine(directory, "unrelated.txt")));
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact]
    public async Task SelectedFileBeyondFirstPageSurvivesWatcherRefreshWithoutPagingWholeFolder()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-Folders50-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            for (int i = 0; i < 205; i++) await File.WriteAllBytesAsync(Path.Combine(directory, $"{i:000}.png"), [1]);
            var source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            await using var session = new LocalFolderSession(directory, source, action => action(), () => { });
            await session.RefreshAsync(default);
            string selected = Path.GetFileName(Directory.GetFiles(directory, "*.png")
                .First(path => session.Entries.All(row => row.FullPath != path)));
            await session.SelectFileAsync(selected, default);
            Assert.Equal(101, session.Entries.Count);
            await session.RefreshAsync(default);
            Assert.Equal(101, session.Entries.Count);
            Assert.Contains(session.Entries, row => Path.GetFileName(row.FullPath) == selected);
            Assert.True(session.HasMore);
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact]
    public async Task ActualWatcherReconcilesAddRenameDeleteAndDisposesBeforeOwnedCleanup()
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView-Folders50-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var signal = new SemaphoreSlim(0);
            var source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            await using var session = new LocalFolderSession(directory, source, action => action(), () => signal.Release());
            await session.RefreshAsync(default); Assert.Empty(session.Entries);
            string file = Path.Combine(directory, "new.png"), renamed = Path.Combine(directory, "renamed.png");
            await File.WriteAllBytesAsync(file, [1]);
            await UntilAsync(() => session.Entries.Any(row => row.FullPath == file));
            File.Move(file, renamed);
            await UntilAsync(() => session.Entries.Any(row => row.FullPath == renamed) && session.Entries.All(row => row.FullPath != file));
            File.Delete(renamed);
            await UntilAsync(() => session.Entries.Count == 0);
            async Task UntilAsync(Func<bool> check)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (!check()) await signal.WaitAsync(timeout.Token);
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
