using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Fax;

public sealed class FaxLateFileTests
{
    [Fact]
    public async Task MissingFirstProbeCanAcquireLateFileAndRetainsSourceUntilReadRelease()
    {
        var source = new Source(); var row = FaxWorkflowTests.Row();
        var locator = new DirectoryFaxFileLocator((actor, folder, _) =>
        { Assert.Equal(7, actor); Assert.Equal(row.FolderId, folder); return ValueTask.FromResult<IIncomingFileSource>(source); });
        var held = await locator.OpenAsync(7, row, default);
        Assert.NotNull(held); Assert.Equal(2, source.Finds); Assert.False(source.Disposed);
        Assert.Equal(row.FileName, held.File.RelativeName); Assert.True(held.Content.CanRead);
        await held.DisposeAsync(); await held.DisposeAsync();
        Assert.True(source.Disposed); Assert.Equal(1, source.Releases);
    }

    [Fact]
    public async Task CancelWhileFileIsAbsentClosesOnlySourceAndNeverOpensOrDeletesOriginal()
    {
        using var stop = new CancellationTokenSource(); var source = new Source { FirstProbe = stop.Cancel };
        var locator = new DirectoryFaxFileLocator((_, _, _) => ValueTask.FromResult<IIncomingFileSource>(source));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await locator.OpenAsync(7, FaxWorkflowTests.Row(), stop.Token));
        Assert.True(source.Disposed); Assert.Equal(1, source.Finds); Assert.Equal(0, source.Opens);
    }

    private sealed class Source : IIncomingFileSource
    {
        internal int Finds, Opens, Releases;
        internal bool Disposed;
        internal Action? FirstProbe;
        private readonly Guid scope = Guid.NewGuid();
        public ValueTask<IncomingFile?> FindAsync(string relativeName, CancellationToken token)
        {
            Finds++;
            if (Finds == 1) { FirstProbe?.Invoke(); return ValueTask.FromResult<IncomingFile?>(null); }
            return ValueTask.FromResult<IncomingFile?>(new(scope, relativeName, 4, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "", "ready"));
        }
        public ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token) =>
            throw new InvalidOperationException("Late fax lookup must not enumerate a directory.");
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
        { Opens++; return ValueTask.FromResult<IIncomingFileRead>(new Read(file, () => Releases++)); }
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
        { await Task.CompletedTask; yield break; }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        private sealed class Read(IncomingFile file, Action release) : IIncomingFileRead
        {
            public IncomingFile File => file;
            public Stream Content { get; } = new MemoryStream(new byte[] { 1, 2, 3, 4 }, false);
            public ValueTask DisposeAsync() { Content.Dispose(); release(); return ValueTask.CompletedTask; }
        }
    }
}
