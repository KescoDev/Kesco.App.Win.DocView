using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Shared-source stamp reservation, canonical receipts and uncertain-write quarantine without WPF or SQL.</summary>
public sealed class DocumentStampCommitTests
{
    [Fact]
    public async Task RestorePreservesKnownGeometryWithoutOpeningOrDecodingTheDocument()
    {
        await using var f = new Fixture();
        var result = await f.Restore();
        Assert.Equal(DocumentStampCommitOutcome.Committed, result.Outcome);
        Assert.Equal(75, result.Receipt!.Signature!.Zoom); Assert.Equal(17, result.Receipt.Signature.Rotation);
        Assert.True(f.Guard!.RestoreHistoricalGeometry); Assert.Equal(0, f.Guard.StoredPageRotation);
        Assert.Equal(0, f.Editing.SourceCalls); Assert.Equal(0, f.Editing.RenderCalls);
        Assert.Equal(0, f.Signatures.Adds); Assert.Equal(1, f.Writes);
    }

    [Fact]
    public async Task ConfirmedReceiptSurvivesCancellationArrivingAtProviderCompletion()
    {
        await using var f = new Fixture(); using var cancel = new CancellationTokenSource();
        f.BeforeWrite = _ => { cancel.Cancel(); return Task.CompletedTask; };
        var result = await f.Restore(cancel.Token);
        Assert.Equal(DocumentStampCommitOutcome.Committed, result.Outcome);
        Assert.Single(f.Signatures.Current.Properties.Signatures); Assert.Equal(1, f.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostOrMalformedReceiptBlocksRetryUntilExplicitFreshReconciliation(bool malformed)
    {
        await using var f = new Fixture(); f.BadReceipt = malformed; f.FailWrite = !malformed;
        var before = f.Signatures.Current;
        Assert.Equal(DocumentStampCommitOutcome.Unknown, (await f.Restore()).Outcome);
        // This fixture's uncertain responses leave storage unchanged; the client cannot assume that fact.
        Assert.Equal(DocumentStampCommitOutcome.Unknown, (await f.Restore()).Outcome); Assert.Equal(1, f.Writes);
        Assert.False(await f.Service.AcknowledgeReconciliationAsync(before with { ContentRevision = "obsolete" }, default));
        Assert.True(await f.Service.AcknowledgeReconciliationAsync(before, default));
        f.BadReceipt = false; f.FailWrite = false;
        Assert.Equal(DocumentStampCommitOutcome.Committed, (await f.Restore()).Outcome); Assert.Equal(2, f.Writes);
    }

    [Fact]
    public async Task SameImageConcurrentWriteIsBusyAndNeverEntersProviderTwice()
    {
        await using var f = new Fixture(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeWrite = async token => { entered.SetResult(); await release.Task.WaitAsync(token); };
        var first = f.Restore();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(DocumentStampCommitOutcome.Busy, (await f.Restore()).Outcome); Assert.Equal(1, f.Writes);
        }
        finally { release.TrySetResult(); }
        Assert.Equal(DocumentStampCommitOutcome.Committed, (await first.WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
    }

    [Fact]
    public async Task DirtySharedEditorRequiresActualSaveAndRetainsItsDraft()
    {
        await using var f = new Fixture(); var key = new DocumentEditingOwnerKey(f.Editing.Origin, f.Editing.Image);
        var owner = (await f.Owners.GetOrOpenAsync(key, default)).Owner!;
        var initial = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id], 1), default);
        try
        {
            Assert.Equal(DocumentStampCommitOutcome.DraftDecisionRequired, (await f.Restore()).Outcome);
            Assert.Equal(0, f.Writes); Assert.True((await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph.IsDirty);
        }
        finally
        {
            var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            await f.Owners.CloseAsync(key, state.Revision, true, default);
        }
    }

    [Fact]
    public async Task ChangedSourceDuringPageReviewPreventsSubmission()
    {
        await using var f = new Fixture(); f.AfterPageRead = () => f.Signatures.Current = f.Signatures.Current with { ContentRevision = "changed" };
        Assert.Equal(DocumentStampCommitOutcome.Conflict, (await f.Restore()).Outcome); Assert.Equal(0, f.Writes);
    }

    [Fact]
    public async Task CancellationBeforeSubmissionDoesNotQuarantineTheImage()
    {
        await using var f = new Fixture(); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.Equal(DocumentStampCommitOutcome.Cancelled, (await f.Restore(cancel.Token)).Outcome); Assert.Equal(0, f.Writes);
        Assert.Equal(DocumentStampCommitOutcome.Committed, (await f.Restore()).Outcome);
    }

    private sealed class Fixture : IAsyncDisposable, IDocumentStampPlacementStore, IDocumentStampOverlayReader, IDocumentStampCatalogReader
    {
        internal readonly EditingFixture Editing = new();
        internal readonly DocumentSignatureServiceTests.Store Signatures = new();
        internal readonly DocumentEditingOwnerRegistry Owners;
        internal readonly DocumentStampCommitService Service;
        internal Func<CancellationToken, Task>? BeforeWrite;
        internal Action? AfterPageRead;
        internal bool FailWrite, BadReceipt;
        internal int Writes;
        internal DocumentStampWriteGuard? Guard;
        internal Fixture()
        {
            Signatures.Current = Signatures.Current with { Properties = Editing.Properties.Current! };
            Owners = new(Editing.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            var signatures = DocumentSignatureServiceTests.Service(Signatures);
            // Restore of known geometry does not compose pixels or request internal artwork.
            var overlays = new DocumentStampOverlayService(this, signatures, NullLogger<DocumentStampOverlayService>.Instance, null!, null!);
            var catalog = new DocumentStampCatalogService(signatures, this, NullLogger<DocumentStampCatalogService>.Instance);
            Service = new(Owners, overlays, signatures, this, NullLogger<DocumentStampCommitService>.Instance, catalog);
        }
        internal Task<DocumentStampCommitResult> Restore(CancellationToken token = default) => Service.RestoreAsync(Signatures.Current,
            new(12, 10, 1, 1, new DateTime(2026, 1, 1), 101, null, 1, -3, 24, 75, 9), token).WaitAsync(TimeSpan.FromSeconds(5));
        public async Task<DocumentSignatureReceipt> AddStampAsync(DocumentSignatureSnapshot expected, DocumentSignatureIntent intent,
            DocumentStampWriteGuard guard, CancellationToken token)
        {
            Writes++; Guard = guard; if (BeforeWrite is not null) await BeforeWrite(token);
            if (FailWrite) throw new IOException("synthetic lost confirmation");
            var geometry = intent.Geometry!;
            var row = new DocumentPropertySignature(71, 10, 1, 1, new DateTime(2026, 1, 2), (byte)intent.Kind,
                geometry.StampId, geometry.Page, geometry.X, geometry.Y, geometry.Zoom, 17);
            var after = expected with
            {
                Properties = expected.Properties with { Signatures = expected.Properties.Signatures.Add(row) },
                Rows = expected.Rows.Add(new(row.Id, 1, 1, row.SignedAt, intent.Kind, "", "", "", true))
            };
            if (!BadReceipt) Signatures.Current = after;
            return new(DocumentSignatureOutcome.Committed, BadReceipt ? row with { X = 999 } : row, Scope: expected.Scope, Snapshot: after);
        }
        public Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope, int page, CancellationToken token)
        { token.ThrowIfCancellationRequested(); AfterPageRead?.Invoke(); return Task.FromResult<DocumentStampPageSource?>(new(page, 0, [])); }
        public Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope, int page, int signatureId, CancellationToken token) => throw new NotSupportedException();
        public Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentStampAppearanceSource?> ReadAppearanceAsync(DocumentSignatureScope scope, int stampId, CancellationToken token) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => Owners.DisposeAsync();
    }
}
