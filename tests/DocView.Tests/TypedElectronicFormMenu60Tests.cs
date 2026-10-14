using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class TypedElectronicFormMenu60Tests
{
    private static readonly DocumentReadContext Context = new WorkDocumentContext(new(1));
    private static readonly TypedElectronicFormTarget60 Child = new(8, 42, "Child", "https://example.test/create?mode=new#entry");
    private static readonly TypedElectronicFormTarget60 Answer = new(9, null, "Answer", "https://example.test/answer");
    private static readonly TypedElectronicFormMenu60 Snapshot = new(11507, 3, true, [Child], Answer);

    [Fact]
    public async Task ExistingChildRequiresConfirmationAndEveryLaunchRechecksType()
    {
        var reader = new Reader { Current = Snapshot, Existing = true };
        var service = new TypedElectronicFormService60(reader, new TypedElectronicFormAddress60());
        var proposal = await service.PrepareAsync(Context, Snapshot, Child, 20, false, default);
        Assert.True(proposal.ConfirmationRequired); Assert.Null(proposal.Address);
        var confirmed = await service.PrepareAsync(Context, Snapshot, Child, 20, true, default);
        Assert.Equal("https://example.test/create?mode=new&currentperson=20&docID=11507&fieldID=42#entry", confirmed.Address!.OriginalString);
        reader.Current = Snapshot with { Children = [Child with { UrlTemplate = "https://example.test/changed" }] };
        await Assert.ThrowsAsync<DocumentContentException>(() => service.PrepareAsync(Context, Snapshot, Child, 20, true, default));
        reader.Current = null;
        await Assert.ThrowsAsync<DocumentContentException>(() => service.PrepareAsync(Context, Snapshot, Answer, null, false, default));
    }

    [Fact]
    public async Task AnswerOmitsFieldAndContractParametersAndDoesNotCheckChildLinks()
    {
        var reader = new Reader { Current = Snapshot, Existing = true };
        var service = new TypedElectronicFormService60(reader, new TypedElectronicFormAddress60());
        var result = await service.PrepareAsync(Context, Snapshot, Answer, null, false, default);
        Assert.Equal("https://example.test/answer?docID=11507", result.Address!.OriginalString);
        Assert.Equal(0, reader.LinkReads);
    }

    [Fact]
    public async Task AdmissionCoalescesIdenticalSelectionAndDiscardsLatePreviousResult()
    {
        var reader = new Reader { Current = Snapshot };
        var old = new TaskCompletionSource<TypedElectronicFormMenu60?>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Pending = old.Task;
        var service = new TypedElectronicFormService60(reader, new TypedElectronicFormAddress60());
        await using var admission = new TypedFormMenuAdmission60(service, action => { action(); return Task.CompletedTask; });
        admission.Select(Context, 11507);
        await Until(() => reader.Reads == 1);
        for (int i = 0; i < 30; i++) admission.Select(Context, 11507);
        Assert.Equal(1, reader.Reads);
        reader.Pending = null; reader.Current = Snapshot with { DocumentId = 11508 };
        admission.Select(Context, 11508); old.SetResult(Snapshot);
        await Until(() => admission.Snapshot?.DocumentId == 11508);
        Assert.Equal(2, reader.Reads);
        admission.Select(null, null); Assert.Null(admission.Snapshot);
    }

    private static async Task Until(Func<bool> done)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!done()) await Task.Delay(10, limit.Token);
    }
    private sealed class Reader : ITypedElectronicFormMenuReader60
    {
        internal TypedElectronicFormMenu60? Current;
        internal Task<TypedElectronicFormMenu60?>? Pending;
        internal bool Existing;
        internal int Reads, LinkReads;
        public Task<TypedElectronicFormMenu60?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { Interlocked.Increment(ref Reads); return Pending ?? Task.FromResult(Current); }
        public Task<bool> HasExistingChildAsync(DocumentReadContext context, int documentId, TypedElectronicFormTarget60 target, CancellationToken token)
        { LinkReads++; return Task.FromResult(Existing); }
    }
}
