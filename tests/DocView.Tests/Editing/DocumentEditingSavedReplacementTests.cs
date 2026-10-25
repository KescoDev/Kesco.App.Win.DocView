using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentEditingSavedReplacementTests
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    public async Task ActualPreparationCompletesSameOwnerAndPreservesLaterHistoryAndOriginalBytes(bool laterUndo, int failedProbe)
    {
        var fixture = new EditingFixture();
        fixture.Content.SetRotation(fixture.Image.ImageId, 0, 1);
        await using var registry = new DocumentEditingOwnerRegistry(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var originalKey = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(originalKey, default)).Owner!;
        var first = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var rotated = (await owner.ExecuteAsync(new RotateEditingPages([first.Pages[0].Id], 1), default)).State!.Graph;
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content,
            NullLogger<DocumentEditingAccessService>.Instance);
        var readBaseline = (await access.ReadAsync(fixture.Origin, fixture.Image, default)).Access!;
        var baseline = readBaseline with { Properties = readBaseline.Properties with
            { Persons = readBaseline.Properties.Persons.ToArray().ToImmutableArray(), Signatures = readBaseline.Properties.Signatures.ToArray().ToImmutableArray() } };
        var request = Request(owner, rotated, baseline);
        var preparation = new DocumentSavePreparation(fixture, fixture, NullLogger<DocumentSavePreparation>.Instance, registry);
        var artifact = await preparation.PrepareAsync(request, default);
        var originalLease = fixture.Leases[0];
        if (laterUndo) await owner.ExecuteAsync(new UndoEditing(), default);
        var replacement = fixture.Image with { ModifiedAt = fixture.Image.ModifiedAt.AddSeconds(1), Bytes = artifact.Bytes, Pages = artifact.Pages };
        fixture.Content.Set(new(1, replacement.ImageId, false, [replacement]));
        fixture.Content.SetRotation(replacement.ImageId, 0, 0);
        // Notification may observe the physically changed source before required metadata completion.
        await owner.ExecuteAsync(new RevalidateEditing { RefreshThumbnails = true }, default);
        var receipt = Completed(request, artifact); var journal = new Journal { Entry = receipt };
        int probes = 0;
        var completion = registry.CreateSaveCompletion(journal, (entry, ct) => Task.FromResult<DocumentSaveProbe?>(
            ++probes == failedProbe ? null : new(entry.Identities!, 1, artifact, true, entry.Required, entry.Backend, replacement, replacement.ImageId, fixture.Properties.Current!)));
        if (failedProbe != 0)
        {
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => completion.CompleteAsync(receipt, default));
            Assert.True((await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph.IsDirty);
            Assert.Equal(originalKey, owner.Key); Assert.False(originalLease.Disposed);
        }
        await completion.CompleteAsync(receipt, default);
        var saved = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        Assert.Equal(DocumentEditingAvailability.Available, saved.Availability);
        Assert.Equal(laterUndo, saved.Graph.IsDirty); Assert.Equal(replacement, owner.Key.Image);
        Assert.False(originalLease.Disposed); Assert.Equal(1, fixture.SourceCalls);
        Assert.Equal(first.Pages.Select(page => page.ArtifactId), saved.Graph.Pages.Select(page => page.ArtifactId));
        if (laterUndo)
        {
            Assert.True(saved.Graph.CanRedo);
            Assert.False((await owner.ExecuteAsync(new RedoEditing(), default)).State!.Graph.IsDirty);
        }
        else
        {
            Assert.True(saved.Graph.CanUndo);
            Assert.True((await owner.ExecuteAsync(new UndoEditing(), default)).State!.Graph.IsDirty);
            await owner.ExecuteAsync(new RedoEditing(), default);
        }
        var currentGraph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        await owner.ExecuteAsync(new RenderEditingPage(first.Pages[0].Id, currentGraph.Revision, 50, 50,
            Purpose: DocumentRenderPurpose.Thumbnail), default);
        Assert.Equal(2, fixture.LastRenderedPage!.Transform.QuarterTurns);
        // Subsequent edits and save preparation use the adopted authority, without reopening source bytes.
        var edited = (await owner.ExecuteAsync(new RotateEditingPages([first.Pages[0].Id], 1), default)).State!.Graph;
        Assert.True(edited.IsDirty);
        var nextBaseline = (await access.ReadAsync(fixture.Origin, replacement, default)).Access!;
        var next = Request(owner, edited, nextBaseline);
        await preparation.PrepareAsync(next, default);
        Assert.Equal(1, fixture.SourceCalls);
        await preparation.ReleaseAsync(next.OperationId, default);
        await preparation.ReleaseAsync(request.OperationId, default);
        // Entry originally opened on the old metadata must now reserve the SAME owner on its adopted
        // baseline for SavePart's separate remainder write, without closing or copying that owner.
        await using (var remainder = await registry.ReserveCapturedRemainderReplacementAsync(
            (EditingDocumentSaveSource)next.Source, nextBaseline, default))
        {
            Assert.Equal(EditingRequestOutcome.Busy, (await owner.ExecuteAsync(new UndoEditing(), default)).Outcome);
            await remainder.FinishAsync(EditingRemainderReplacementOutcome.ProvenNoWrite);
        }
        Assert.Equal(DocumentEditingAvailability.Available, (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Availability);
        var beforeReplay = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        await completion.CompleteAsync(receipt, default);
        Assert.Equal(beforeReplay, (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph);
        Assert.Equal(EditingRequestOutcome.Closed, (await registry.CloseAsync(originalKey, beforeReplay.Revision, true, default)).Outcome);
    }

    [Theory]
    [InlineData("simulator")]
    [InlineData("missing-journal")]
    [InlineData("wrong-hash")]
    [InlineData("partial")]
    [InlineData("new-image")]
    [InlineData("no-ticket")]
    public async Task ScalarOrIncompleteReceiptNeverCheckpoints(string refusal)
    {
        var fixture = new EditingFixture();
        await using var registry = new DocumentEditingOwnerRegistry(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var initial = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var graph = (await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id], 1), default)).State!.Graph;
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content, NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await access.ReadAsync(fixture.Origin, fixture.Image, default)).Access!;
        var request = Request(owner, graph, baseline);
        var preparation = new DocumentSavePreparation(fixture, fixture, NullLogger<DocumentSavePreparation>.Instance, registry);
        var artifact = refusal == "no-ticket" ? new DocumentSaveArtifact(Guid.NewGuid(), graph.Format, 2, 1000, new('A', 64)) : await preparation.PrepareAsync(request, default);
        var receipt = Completed(request, artifact);
        if (refusal == "simulator") receipt = receipt with { Backend = DocumentSaveBackend.SimulatorArchive };
        if (refusal == "wrong-hash") receipt = receipt with { Artifact = artifact with { Sha256 = new('B', 64) } };
        if (refusal == "partial") receipt = receipt with { Phase = DocumentSavePhase.ContentConfirmed, Completed = DocumentSaveRequiredSteps.None };
        if (refusal == "new-image") receipt = receipt with { Mode = DocumentSaveMode.NewImage };
        var journal = new Journal { Entry = refusal == "missing-journal" ? null : receipt };
        await registry.CreateSaveCompletion(journal, (entry, ct) => Task.FromResult<DocumentSaveProbe?>(
            new(entry.Identities!, 1, artifact, true, entry.Required, entry.Backend, fixture.Image, fixture.Image.ImageId, fixture.Properties.Current!)))
            .CompleteAsync(receipt, default);
        var untouched = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.Equal(graph, untouched); Assert.True(untouched.IsDirty); Assert.Equal(key, owner.Key);
        await preparation.ReleaseAsync(request.OperationId, default);
        await registry.CloseAsync(key, untouched.Revision, true, default);
    }

    private static DocumentSaveRequest Request(DocumentEditingOwner owner, DocumentEditingSnapshot graph, DocumentEditingAccess baseline)
        => new(Guid.NewGuid(), baseline.Properties.ActorId, baseline.Origin, baseline.Properties,
            new EditingDocumentSaveSource(owner.DraftId, graph.Revision, baseline),
            new(DocumentSaveMode.ReplaceImage, 1, baseline.Image.DocumentId, baseline.Image.ImageId, null, false, null,
                new(baseline.Properties.Values, true, false, [])), new(graph.Format, [], []), [], null, []);

    private static DocumentSaveJournalEntry Completed(DocumentSaveRequest request, DocumentSaveArtifact artifact)
        => new(request.OperationId, 7, request.ActorId, request.Intent.Mode, 1, request.Intent.DocumentId, request.Intent.ImageId,
            DocumentSavePhase.Completed, artifact, Guid.NewGuid(), new(request.Intent.DocumentId!.Value, request.Intent.ImageId!.Value), request.Required, request.Required)
        { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 1, false), ReplacementMain = new(request.Intent.ImageId) };

    private sealed class Journal : IDocumentSaveJournal
    {
        internal DocumentSaveJournalEntry? Entry;
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(Entry?.OperationId == operationId ? Entry : null);
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => throw new NotSupportedException();
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult<ImmutableArray<DocumentSaveJournalEntry>>([]);
    }
}
