using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.Mail;

/// <summary>Native producer authority/audit/mark/ownership with actual DPAPI intent files and fake SQL/imaging ports.</summary>
public sealed class ArchiveMailPreparationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public async Task DownloadOrPrintRightsNeverGrantMail(int mask)
    {
        using var fixture = new Fixture(); fixture.Mask = mask;
        var refusal = await Assert.ThrowsAsync<DeliveryRefusalException>(fixture.OpenAsync);
        Assert.Equal(DeliveryIssue.Denied, refusal.Issue); Assert.Equal(0, fixture.Opens); Assert.Equal(0, fixture.Audits);
    }

    [Fact]
    public async Task OriginalMatrixMarksLastRecipientAndKeepsAllFinishedHandlesUntilRelease()
    {
        using var fixture = new Fixture(); await using var source = await fixture.OpenAsync(); var draft = Draft(source);
        var request = await RequestAsync(source, draft);
        var prepared = await source.PrepareAsync(request, default);
        Assert.Equal(1, fixture.Audits); Assert.Equal(4, fixture.Rows.Length); Assert.Equal(2, fixture.Marks.Count);
        Assert.All(fixture.Marks, mark => { Assert.Equal("E", mark.Transport); Assert.Equal(1, mark.EmployeeId); });
        Assert.Equal([101, 103], fixture.Marks.Select(mark => mark.LogId));
        Assert.Equal([1, 2], fixture.Marks.Select(mark => mark.ImageId));
        Assert.Equal(request.Plan.Items.Select(item => item.ReviewedFacts.ItemId), prepared.Attachments.Select(item => item.ItemId));
        Assert.All(prepared.Attachments, item => { Assert.True(item.Content.CanRead); Assert.False(item.Content.CanWrite); Assert.Equal(0, item.Content.Position); });
        Assert.All(fixture.Sources, lease => Assert.Equal(0, lease.Disposals));
        await prepared.ReleaseAsync(default); await source.DisposeAsync();
        Assert.All(fixture.Sources.Concat(fixture.Outputs), lease => Assert.Equal(1, lease.Disposals));
        Assert.All(prepared.Attachments, item => Assert.False(item.Content.CanRead));
        Assert.Equal(0, fixture.DownloadAudits);
    }

    [Theory]
    [InlineData("rights")]
    [InlineData("seal")]
    [InlineData("properties")]
    [InlineData("image")]
    public async Task FreshChangedFactsStopBeforeAudit(string change)
    {
        using var fixture = new Fixture(); await using var source = await fixture.OpenAsync(); var draft = Draft(source);
        var request = await RequestAsync(source, draft);
        switch (change)
        {
            case "rights": fixture.Mask = 6; break;
            case "seal": fixture.Sealed = false; break;
            case "properties": fixture.Property = fixture.Property with { Values = fixture.Property.Values with { Name = "Changed" } }; break;
            default: fixture.Images = [.. fixture.Images.Select(image => image with { Bytes = 101 })]; break;
        }
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request, default));
        Assert.Equal(0, fixture.Audits); Assert.Empty(fixture.Outputs);
    }

    [Fact]
    public async Task LostAuditOrMarkedPreparationNeverRepeatsOriginalInsertAndCleansPartialOutputs()
    {
        using var fixture = new Fixture(); await using var source = await fixture.OpenAsync(); var request = await RequestAsync(source, Draft(source));
        fixture.FailSecondMark = true;
        await Assert.ThrowsAsync<IOException>(async () => await source.PrepareAsync(request, default));
        Assert.Single(fixture.Outputs);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.PrepareAsync(request, default));
        Assert.Equal(1, fixture.Audits); await source.DisposeAsync(); Assert.Equal(1, fixture.Outputs[0].Disposals);
    }

    [Fact]
    public async Task RestartCorrelatesExactPersistedRowsOnlyAndNeverRepeatsCreateAfterLostReply()
    {
        using var fixture = new Fixture(); await using var source = await fixture.OpenAsync(); var request = await RequestAsync(source, Draft(source));
        await (await source.PrepareAsync(request, default)).ReleaseAsync(default);
        var restarted = new FileMailAuditIntentStore(fixture.Directory, fixture);
        fixture.FailCorrelation = true;
        await Assert.ThrowsAsync<IOException>(async () => await restarted.CorrelateAsync(request.Draft.IntentId, 1, "conversation", "item", default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await restarted.CorrelateAsync(request.Draft.IntentId, 2, "conversation", "item", default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await restarted.CorrelateAsync(request.Draft.IntentId, 1, "other", "item", default));
        fixture.FailCorrelation = false;
        await restarted.CorrelateAsync(request.Draft.IntentId, 1, "conversation", "item", default);
        await restarted.CorrelateAsync(request.Draft.IntentId, 1, "conversation", "item", default);
        Assert.Equal(2, fixture.Correlations); Assert.Equal(1, fixture.Audits);
        Assert.Equal(fixture.Rows.ToArray(), fixture.CorrelatedRows.ToArray());
        foreach (var file in System.IO.Directory.EnumerateFiles(fixture.Directory, "*.audit"))
            Assert.DoesNotContain("conversation", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)));

        var lost = request with { Draft = request.Draft with { IntentId = Guid.NewGuid() } }; fixture.LoseAuditReply = true;
        await Assert.ThrowsAsync<IOException>(async () => await restarted.CreateAsync(lost, default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await new FileMailAuditIntentStore(fixture.Directory, fixture).CreateAsync(lost, default));
        Assert.Equal(2, fixture.Audits);
    }

    [Fact]
    public async Task SubstitutionIsRefusedButSelectionOfOneOriginalAttachmentIsAccepted()
    {
        using var fixture = new Fixture(); await using var source = await fixture.OpenAsync(); var draft = Draft(source);
        Assert.Equal(OutputFactsReadStatus.Unavailable, (await source.ReadFactsAsync(draft with { ActorId = 2 }, default)).Status);
        var forged = draft with { Attachments = draft.Attachments with { Items = [draft.Attachments.Items[0] with { PageChoice = OutputPageChoice.Selected }] } };
        Assert.Equal(OutputFactsReadStatus.Unavailable, (await source.ReadFactsAsync(forged, default)).Status);
        draft = draft with { Attachments = draft.Attachments with { Items = [draft.Attachments.Items[0], draft.Attachments.Items[1] with { IsSelected = false }] } };
        var request = await RequestAsync(source, draft); var prepared = await source.PrepareAsync(request, default);
        Assert.Single(prepared.Attachments); Assert.Equal(2, fixture.Rows.Length); await prepared.ReleaseAsync(default);
    }

    [Fact]
    public async Task RetainedBorrowFailurePreventsOutputDeletionUntilExplicitCloseRetry()
    {
        using var fixture = new Fixture(); var source = await fixture.OpenAsync(); var prepared = await source.PrepareAsync(await RequestAsync(source, Draft(source)), default);
        fixture.Hold!.FailRelease = true;
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await prepared.ReleaseAsync(default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.DisposeAsync());
        Assert.All(fixture.Sources.Concat(fixture.Outputs), lease => Assert.Equal(0, lease.Disposals));
        fixture.Hold.FailRelease = false; await source.DisposeAsync(); await source.DisposeAsync();
        Assert.All(fixture.Sources.Concat(fixture.Outputs), lease => Assert.Equal(1, lease.Disposals));
    }

    private static MailDraft Draft(ArchiveMailPreparation source) => new(Guid.NewGuid(), 1, new("sender@example.invalid", "Sender"),
        [new("first@example.invalid", "First"), new("second@example.invalid", "Second")], "Synthetic", "<p>private</p>", source.Selection);
    [Fact]
    public async Task MaximumDeclaredAuditMatrixPersistsAllRowsAndRecoversOriginalIds()
    {
        using var fixture = new Fixture(); fixture.Images = [.. Enumerable.Range(1, 16).Select(id => fixture.Images[0] with { ImageId = id })];
        await using var source = await fixture.OpenAsync(); var draft = Draft(source) with
        { Recipients = [.. Enumerable.Range(0, 100).Select(index => new MailRecipient($"recipient{index}@example.invalid", ""))] };
        var prepared = await source.PrepareAsync(await RequestAsync(source, draft), default);
        Assert.Equal(1600, fixture.Rows.Length); Assert.Equal(16, prepared.Attachments.Length);
        await prepared.ReleaseAsync(default);
        await new FileMailAuditIntentStore(fixture.Directory, fixture).CorrelateAsync(draft.IntentId, 1, "conversation", "item", default);
        Assert.Equal(fixture.Rows.ToArray(), fixture.CorrelatedRows.ToArray()); Assert.Equal(1, fixture.Audits);
    }
    private static async Task<MailPreparationRequest> RequestAsync(ArchiveMailPreparation source, MailDraft draft) =>
        new(draft, OutputPlanReview.Review(draft.Attachments, await source.ReadFactsAsync(draft, default), default).Plan!);

    private sealed class Lease : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid();
        public ImmutableArray<EditingPageGeometry> NativePages => [new(96, 192, 96, 96, EditingCoordinateSpace.Pixels)];
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Tiff;
        public long Bytes => 100; public string Sha256 => new('A', 64); internal int Disposals;
        public ValueTask DisposeAsync() { if (Disposals == 0) Disposals++; return ValueTask.CompletedTask; }
    }
    private sealed class Hold(ImmutableArray<FinishedLocalDeliveryArtifact> artifacts) : IArchiveMailFinishedHold
    {
        internal bool FailRelease; public DeliveryIssue Issue => DeliveryIssue.None;
        public ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts => artifacts;
        public ValueTask ReleaseAsync(CancellationToken token)
        {
            if (FailRelease) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed);
            foreach (var item in artifacts) item.Content.Dispose(); return ValueTask.CompletedTask;
        }
    }
    private sealed class Fixture : IArchiveMailArtifactAccess, IDocumentContentReader, IDocumentPropertyStore,
        IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector, IArchiveDownloadAuditWriter, IMailBusinessAudit, IDisposable
    {
        private readonly LoggingTests.TemporaryLogs temporary = new();
        internal string Directory => temporary.Path;
        internal int Mask = 1, Opens, Audits, Correlations, DownloadAudits;
        internal bool Sealed = true, FailSecondMark, FailCorrelation, LoseAuditReply;
        internal List<Lease> Sources = [], Outputs = []; internal List<NativeArchiveReleaseMark> Marks = [];
        internal Hold? Hold;
        internal ImmutableArray<MailAuditRow> Rows = [], CorrelatedRows = [];
        internal DocumentPropertySnapshot Property = DocumentPropertyRulesTests.Snapshot();
        internal ImmutableArray<DocumentImageMetadata> Images = [new(1, 1, DocumentPropertyRulesTests.Audit, 1, DocumentPropertyRulesTests.Audit, 1, 0,
            DocumentPropertyRulesTests.Audit, 1, "TIF", 1, 100, null, ""), new(2, 1, DocumentPropertyRulesTests.Audit, 1, DocumentPropertyRulesTests.Audit, 1, 0,
            DocumentPropertyRulesTests.Audit, 1, "TIF", 1, 100, null, "")];
        internal Task<ArchiveMailPreparation> OpenAsync() => ArchiveMailPreparation.OpenAsync(this, this,
            new(this, NullLogger<DocumentPropertyService>.Instance), new(this, this, this, NullLogger<DocumentReleaseAdmission>.Instance),
            new WorkDocumentContext(new(1, 2)), Images, new(Directory, this), 1, default);
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { Opens++; var lease = new Lease(); Sources.Add(lease); return Task.FromResult<IEditingArtifactLease>(lease); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) => Task.FromResult(Sealed);
        public Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, NativeArchiveReleaseMark mark, CancellationToken token)
        { Marks.Add(mark); if (FailSecondMark && Marks.Count == 2) throw new IOException("Synthetic native preparation failure."); var lease = new Lease(); Outputs.Add(lease); return Task.FromResult<IEditingArtifactLease>(lease); }
        public ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token)
        { Hold = new([.. bindings.Select(binding => new FinishedLocalDeliveryArtifact(binding.Item, new MemoryStream(new byte[100], false), 100, "image/tiff"))]); return ValueTask.FromResult<IArchiveMailFinishedHold>(Hold); }
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentPropertySnapshot?>(Property);
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentContentSnapshot?>(new(id, 1, false, Images));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int image, int page, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? id, CancellationToken token) => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(Mask)));
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string raw, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token) { DownloadAudits++; throw new InvalidOperationException("Email cannot call Download."); }
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        { Audits++; if (LoseAuditReply) throw new IOException("Synthetic lost SQL reply."); int id = 100; Rows = [.. request.Plan.Items.SelectMany(item => request.Draft.Recipients.Select((_, index) => new MailAuditRow(request.Draft.IntentId, item.ReviewedFacts.ItemId, request.Draft.ActorId, index, id++)))]; return ValueTask.FromResult(Rows); }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversation, string item, CancellationToken token)
        { Correlations++; CorrelatedRows = rows; if (FailCorrelation) throw new IOException("Synthetic lost update reply."); return ValueTask.CompletedTask; }
        public void Dispose() => temporary.Dispose();
    }
}
