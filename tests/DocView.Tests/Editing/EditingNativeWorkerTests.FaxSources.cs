using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeFaxCaptureKeepsHeldBytesAfterOriginalCloseAndRefusesCopiedAuthorityOrChangedAssociation(bool pdf)
    {
        string path = Path.Combine(directory, pdf ? "fax.pdf" : "fax.tif");
        if (pdf) FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 2);
        var read = new FaxRead(path);
        var facts = FaxFacts(read.File.RelativeName);
        var reader = new FaxFactsReader(facts);
        await using var provider = Provider();
        await using var registry = new NativeFaxSourceRegistry(provider, reader, 1, NullLogger<NativeFaxSourceRegistry>.Instance);
        var source = await registry.RegisterAsync(new(Guid.NewGuid(), facts), read, default);
        Assert.True(read.Content.CanRead); // The registry borrowed, rather than transferred, the original read.
        await read.DisposeAsync(); File.Move(path, path + ".old"); await File.WriteAllBytesAsync(path, [1, 2, 3]);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            await using var prepared = await registry.OpenAsync(source, default);
            Assert.Equal(source.Artifact.Sha256, prepared.Sha256);
            Assert.Equal(pdf ? 3 : 2, prepared.NativePages.Length);
        }
        var forged = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.OpenAsync(source with { }, default));
        Assert.Equal(DocumentSaveIssue.Denied, forged.Issue);
        reader.Current = facts with { AssociatedImageId = 91 };
        var changed = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.OpenAsync(source, default));
        Assert.Equal(DocumentSaveIssue.Conflict, changed.Issue);
        await registry.DisposeAsync(); await provider.DisposeAsync();
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
        Assert.True(!Directory.Exists(Path.Combine(directory, "work")) ||
            !Directory.EnumerateFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Any());
    }

    [Theory]
    [InlineData("filename")]
    [InlineData("actor")]
    [InlineData("changed")]
    public async Task NativeFaxCaptureRejectsStaleOrForeignBindingAndCleansPartialSnapshotWithoutClosingBorrowedRead(string failure)
    {
        string path = Path.Combine(directory, "fax.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        await using var read = new FaxRead(path);
        var facts = FaxFacts(read.File.RelativeName);
        if (failure == "filename") facts = facts with { SourceFileName = "other.tif" };
        if (failure == "actor") facts = facts with { ActorId = 2, Origin = new FaxAcquisitionContext(2, 101, true) };
        var reader = new FaxFactsReader(facts) { ChangeAfterFirstRead = failure == "changed" };
        await using var provider = Provider();
        await using var registry = new NativeFaxSourceRegistry(provider, reader, 1, NullLogger<NativeFaxSourceRegistry>.Instance);
        var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.RegisterAsync(new(Guid.NewGuid(), facts), read, default));
        Assert.Equal(failure == "changed" ? DocumentSaveIssue.Conflict : DocumentSaveIssue.Denied, error.Issue);
        await registry.DisposeAsync(); await provider.DisposeAsync();
        Assert.True(read.Content.CanRead);
        Assert.True(!Directory.Exists(Path.Combine(directory, "work")) ||
            !Directory.EnumerateFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories).Any());
    }

    private static DocumentFaxSaveFacts FaxFacts(string name) => new(new FaxAcquisitionContext(1, 101, true), 1,
        new(101, true), 1, new DateTime(2026, 10, 8), null, "", 0, "", 0, "")
    { SourceFileName = name };

    private sealed class FaxFactsReader(DocumentFaxSaveFacts facts) : IDocumentFaxSaveFactsReader
    {
        internal DocumentFaxSaveFacts Current = facts;
        internal bool ChangeAfterFirstRead;
        private int reads;
        public Task<DocumentFaxSaveFacts?> ReadAsync(DocumentReadContext origin, int actor, DocumentSaveFax fax, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult<DocumentFaxSaveFacts?>(ChangeAfterFirstRead && ++reads > 1 ? Current with { AssociatedImageId = 91 } : Current);
        }
    }

    private sealed class FaxRead : IIncomingFileRead
    {
        internal FaxRead(string path)
        {
            var info = new FileInfo(path);
            File = new(Guid.NewGuid(), info.Name, info.Length, info.CreationTimeUtc, info.LastWriteTimeUtc, info.CreationTimeUtc, "", "fixture");
            Content = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        }
        public IncomingFile File { get; }
        public Stream Content { get; }
        public ValueTask DisposeAsync() => Content.DisposeAsync();
    }
}
