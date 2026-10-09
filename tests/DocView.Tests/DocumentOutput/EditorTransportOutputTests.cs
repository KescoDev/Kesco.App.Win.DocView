using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Real editor queue, transport rights/audits and retained ownership; fake SQL/native ports are explicit.</summary>
public sealed class EditorTransportOutputTests
{
    [Theory]
    [InlineData(OutputTransport.Email, 0)]
    [InlineData(OutputTransport.Email, 2)]
    [InlineData(OutputTransport.Email, 4)]
    [InlineData(OutputTransport.Email, 6)]
    [InlineData(OutputTransport.Print, 0)]
    [InlineData(OutputTransport.Print, 1)]
    [InlineData(OutputTransport.Print, 2)]
    [InlineData(OutputTransport.Print, 3)]
    public async Task OtherChannelRightsNeverPrepareEditedOutput(OutputTransport channel, int mask)
    {
        await using var ports = new Ports { Mask = mask };
        var capture = await ports.CaptureAsync(channel);
        Assert.Equal(DeliveryIssue.Denied, (await Assert.ThrowsAsync<DeliveryRefusalException>(() => ports.OpenAsync(capture))).Issue);
        Assert.Single(ports.Edit.Leases); Assert.Equal(0, ports.Audits); Assert.Equal(0, ports.DownloadAudits);
    }

    [Theory]
    [InlineData(OutputTransport.Email)]
    [InlineData(OutputTransport.Print)]
    public async Task SelectedCroppedDirtyCaptureKeepsIdentityGeometryAndCheckpoint(OutputTransport channel)
    {
        await using var ports = new Ports { Mask = channel == OutputTransport.Email ? 1 : 4 };
        var capture = await ports.CaptureAsync(channel);
        await using var facts = await ports.OpenAsync(capture);
        var page = Assert.Single(facts.Selection.Items[0].Editing!.Pages);
        Assert.Equal(capture.Selection.EditingPages[0], page.Id);
        Assert.Equal(EditingOutputGeometryPolicy.For(capture.CapturedGraph!.Pages[0], capture.Selection.Format), page.Geometry);
        Assert.Equal(0, page.SourcePageIndex); Assert.Equal(facts.Artifact.Id, page.ArtifactId);
        var current = (await ports.Owner!.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.Equal(capture.Source.GraphRevision, current.Revision); Assert.True(current.IsDirty);
        Assert.Equal(1, current.Pages[0].Transform.QuarterTurns); Assert.Equal(0, ports.Edit.Properties.Saves);
        Assert.Equal(1, ports.Edit.SourceCalls); Assert.Equal(0, ports.ArchiveByteReads);
        Assert.False(ports.Edit.Leases[0].Disposed);
    }

    [Theory]
    [InlineData("mutation")]
    [InlineData("freeze")]
    [InlineData("close")]
    public async Task MutationFreezeOrCloseAfterCaptureInvalidatesRelease(string change)
    {
        await using var ports = new Ports(); var capture = await ports.CaptureAsync(OutputTransport.Print);
        await using var facts = await ports.OpenAsync(capture);
        if (change == "mutation") await ports.Owner!.ExecuteAsync(new RotateEditingPages([capture.Selection.EditingPages[0]], 1), default);
        else if (change == "freeze")
        {
            ports.Edit.Properties.Current = ports.Edit.Properties.Current! with
            { Values = ports.Edit.Properties.Current!.Values with { Description = "concurrent metadata" } };
            await ports.Owner!.ExecuteAsync(new RotateEditingPages([capture.Selection.EditingPages[0]], 1), default);
        }
        else await ports.Owners.CloseAsync(ports.Key, capture.Source.GraphRevision, true, default);
        Assert.False(capture.IsCurrent);
        await using var print = ports.Print(facts);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.PrepareAsync(ports.PrintRequest(print), default));
        Assert.Equal(0, ports.Audits); Assert.Equal(0, ports.Edit.RenderCalls);
    }

    [Fact]
    public async Task CancellationAfterPreparedOutputRetainsExactlyOneOwnedCleanupWithoutRetry()
    {
        await using var ports = new Ports(); var capture = await ports.CaptureAsync(OutputTransport.Print);
        using var cancellation = new CancellationTokenSource(); ports.Edit.AfterOutputPrepared = cancellation.Cancel;
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => capture.PrepareAsync(ports.Owners, cancellation.Token));
        Assert.Equal(2, ports.Edit.Leases.Count); Assert.False(ports.Edit.Leases[1].Disposed);
        await Assert.ThrowsAsync<InvalidOperationException>(() => capture.PrepareAsync(ports.Owners, default));
        await capture.DisposeAsync(); await capture.DisposeAsync();
        Assert.Equal(1, ports.Edit.Leases[1].Disposals); Assert.False(ports.Edit.Leases[0].Disposed);
    }

    [Fact]
    public async Task PrintUsesCapturedSubsetOriginalAuditAndRetainsOutputUntilDeliveryRelease()
    {
        await using var ports = new Ports(); var capture = await ports.CaptureAsync(OutputTransport.Print);
        var facts = await ports.OpenAsync(capture); var print = ports.Print(facts); var request = ports.PrintRequest(print);
        await print.PreviewAsync(request, capture.Selection.EditingPages[0], default);
        Assert.Equal(0, ports.Audits);
        var prepared = Assert.IsAssignableFrom<IPreparedRasterPrint>(await print.PrepareAsync(request, default));
        Assert.Equal((ports.Edit.Image.ImageId, "fixture-machine", "fixture-printer", ""), ports.LastPrint);
        Assert.Equal(capture.Selection.EditingPages.ToArray(), prepared.OrderedPageIds.ToArray());
        var rendered = await prepared.RenderAsync(0, 96, 96, default);
        var geometry = facts.Artifact.NativePages[0];
        Assert.Equal(geometry.Width / geometry.DpiX!.Value * 25.4, rendered.WidthMillimetres, 5);
        Assert.Equal(geometry.Height / geometry.DpiY!.Value * 25.4, rendered.HeightMillimetres, 5);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.DisposeAsync());
        Assert.False(ports.Edit.Leases[1].Disposed);
        await prepared.ReleaseAsync(default); await prepared.ReleaseAsync(default); await print.DisposeAsync();
        Assert.Equal(1, ports.Edit.Leases[1].Disposals); Assert.False(ports.Edit.Leases[0].Disposed);
        Assert.Equal(0, ports.DownloadAudits); Assert.Equal(0, ports.ArchiveByteReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulOrLostPrintAuditIsNeverRepeated(bool lost)
    {
        await using var ports = new Ports { LoseAudit = lost }; var facts = await ports.OpenAsync(await ports.CaptureAsync(OutputTransport.Print));
        await using var print = ports.Print(facts); var request = ports.PrintRequest(print);
        if (lost) await Assert.ThrowsAsync<IOException>(async () => await print.PrepareAsync(request, default));
        else await (await print.PrepareAsync(request, default)).ReleaseAsync(default);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.PrepareAsync(request, default));
        Assert.Equal(1, ports.Audits);
    }

    [Fact]
    public async Task RevocationDuringRenderDoesNotPublishPixels()
    {
        await using var ports = new Ports(); var facts = await ports.OpenAsync(await ports.CaptureAsync(OutputTransport.Print));
        await using var print = ports.Print(facts); var request = ports.PrintRequest(print);
        ports.Edit.AfterRender = () => { ports.Mask = 2; return Task.CompletedTask; };
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.PreviewAsync(request, facts.Selection.Items[0].Editing!.Pages[0].Id, default));
        Assert.Equal(1, ports.Edit.RenderCalls); Assert.Equal(0, ports.Audits);
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("page")]
    [InlineData("artifact")]
    [InlineData("revision")]
    public async Task SubstitutionCannotCreateOriginalPrintAudit(string change)
    {
        await using var ports = new Ports(); var facts = await ports.OpenAsync(await ports.CaptureAsync(OutputTransport.Print));
        await using var print = ports.Print(facts); var request = ports.PrintRequest(print);
        var item = request.Selection.Items[0];
        request = change switch
        {
            "actor" => request with { ActorId = 99 },
            "page" => request with { Selection = request.Selection with { Items = [item with { Editing = item.Editing! with { Pages = [item.Editing!.Pages[0] with { Id = Guid.NewGuid() }] } }] } },
            "artifact" => request with { Selection = request.Selection with { Items = [item with { Artifacts = [new(Guid.NewGuid(), 1)] }] } },
            _ => request with { Selection = request.Selection with { Items = [item with { Editing = item.Editing! with { Revision = item.Editing!.Revision + 1 } }] } }
        };
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await print.PrepareAsync(request, default)); Assert.Equal(0, ports.Audits);
    }

    [Fact]
    public async Task MailMarksCapturedBytesWithOriginalImageAndLastRecipientLogIdAndDrainsBorrowFirst()
    {
        await using var ports = new Ports { Mask = 1 }; var facts = await ports.OpenAsync(await ports.CaptureAsync(OutputTransport.Email));
        var mail = ports.Mail(facts); var request = await ports.MailRequest(mail); var prepared = await mail.PrepareAsync(request, default);
        Assert.Equal(2, ports.Rows.Length); Assert.Equal(1, ports.Audits);
        Assert.Equal(new NativeArchiveReleaseMark(101, ports.Edit.Image.ImageId, 1, "E"), ports.Mark);
        Assert.Same(facts.Artifact, Assert.Single(ports.MarkSources));
        Assert.Equal(facts.Selection.Items[0].Editing!.Pages.ToArray(), ports.MarkGraph!.Pages.ToArray());
        Assert.True(Assert.Single(prepared.Attachments).Content.CanRead); Assert.Equal(0, ports.ArchiveByteReads);
        ports.Hold!.FailRelease = true;
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await mail.DisposeAsync());
        Assert.False(ports.Marked!.Disposed); Assert.False(ports.Edit.Leases[1].Disposed);
        ports.Hold.FailRelease = false; await prepared.ReleaseAsync(default); await mail.DisposeAsync(); await mail.DisposeAsync();
        Assert.True(ports.Marked.Disposed); Assert.Equal(1, ports.Marked.Disposals);
        Assert.Equal(1, ports.Edit.Leases[1].Disposals); Assert.False(ports.Edit.Leases[0].Disposed);
        Assert.Equal(0, ports.DownloadAudits);
    }

    [Theory]
    [InlineData("rights")]
    [InlineData("mutation")]
    [InlineData("seal")]
    [InlineData("stamp")]
    public async Task MailChangedAuthorityStopsBeforeAuditOrMark(string change)
    {
        await using var ports = new Ports { Mask = 1 }; var facts = await ports.OpenAsync(await ports.CaptureAsync(OutputTransport.Email));
        await using var mail = ports.Mail(facts); var request = await ports.MailRequest(mail);
        if (change == "rights") ports.Mask = 6;
        else if (change == "seal") ports.Sealed = false;
        else if (change == "stamp") ports.Edit.Properties.Current = ports.Edit.Properties.Current! with
            { Signatures = [DocumentPropertyRulesTests.Signature(101) with { ImageId = ports.Edit.Image.ImageId }] };
        else await ports.Owner!.ExecuteAsync(new RotateEditingPages([facts.Selection.Items[0].Editing!.Pages[0].Id], 1), default);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await mail.PrepareAsync(request, default));
        Assert.Equal(0, ports.Audits); Assert.Null(ports.Mark); Assert.Equal(0, ports.DownloadAudits);
    }

    private sealed class Ports : IArchiveMailArtifactAccess, IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector,
        IArchiveDownloadAuditWriter, IPrintBusinessAudit, IMailBusinessAudit, IPrinterCatalog, IAsyncDisposable
    {
        internal readonly EditingFixture Edit = new();
        private readonly LoggingTests.TemporaryLogs temporary = new();
        internal readonly DocumentEditingOwnerRegistry Owners;
        internal DocumentEditingOwner? Owner;
        internal DocumentEditingOwnerKey Key => new(Edit.Origin, Edit.Image);
        internal int Mask = 4, Audits, DownloadAudits, ArchiveByteReads;
        internal bool Sealed = true, LoseAudit;
        internal (int Image, string Machine, string Printer, string Reason) LastPrint;
        internal ImmutableArray<MailAuditRow> Rows = [];
        internal NativeArchiveReleaseMark? Mark;
        internal DocumentEditingSnapshot? MarkGraph;
        internal ImmutableArray<IEditingArtifactLease> MarkSources;
        internal EditingFixture.Lease? Marked;
        internal FinishedHold? Hold;
        internal Ports() => Owners = new(Edit.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        internal async Task<EditorTransportOutputCapture> CaptureAsync(OutputTransport transport)
        {
            Owner = (await Owners.GetOrOpenAsync(Key, default)).Owner!;
            var initial = (await Owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            var rotated = (await Owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id], 1), default)).State!.Graph;
            var cropped = (await Owner.ExecuteAsync(new CropEditingPage(rotated.Pages[0].Id, rotated.Revision, new(10, 10, 100, 200)), default)).State!.Graph;
            var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(Edit.Properties), Edit.Content, NullLogger<DocumentEditingAccessService>.Instance);
            var baseline = (await access.ReadAsync(Edit.Origin, Edit.Image, default)).Access!;
            return new(new(Owner.DraftId, cropped.Revision, baseline), new(cropped.Format, [cropped.Pages[0].Id], []), transport);
        }
        internal Task<EditorOutputFactsOwner> OpenAsync(EditorTransportOutputCapture capture) => EditorOutputFactsOwner.OpenAsync(capture,
            Owners, this, Edit.Content, DocumentPropertyServiceTests.Service(Edit.Properties),
            new(this, this, this, NullLogger<DocumentReleaseAdmission>.Instance), default);
        internal EditorPrintPreparation Print(EditorOutputFactsOwner facts) => new(facts, Edit, this, this, "fixture-machine", true);
        internal PrintRequest PrintRequest(EditorPrintPreparation source) => new(Guid.NewGuid(), 1, "fixture-printer", 1, PrintOrientation.Auto,
            PrintScale.Fit, new(0, 0, 0, 0), true, [], source.Selection);
        internal EditorMailPreparation Mail(EditorOutputFactsOwner facts) => new(facts, this, new(temporary.Path, this));
        internal async Task<MailPreparationRequest> MailRequest(EditorMailPreparation source)
        {
            var draft = new MailDraft(Guid.NewGuid(), 1, new("sender@example.invalid", "Sender"),
                [new("first@example.invalid", "First"), new("second@example.invalid", "Second")], "Synthetic", "<p>private</p>", source.Selection);
            return new(draft, OutputPlanReview.Review(draft.Attachments, await source.ReadFactsAsync(draft, default), default).Plan!);
        }
        public Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token)
        { ArchiveByteReads++; throw new InvalidOperationException("Edited output cannot reacquire archive bytes."); }
        public Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token) => Task.FromResult(Sealed);
        public Task<IEditingArtifactLease> PrepareMarkedNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources,
            NativeArchiveReleaseMark mark, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Mark = mark; MarkGraph = graph; MarkSources = sources;
            Marked = new() { NativePages = [.. graph.Pages.Select(page => page.Geometry)], PreferredOutput = graph.Format };
            return Task.FromResult<IEditingArtifactLease>(Marked);
        }
        public ValueTask<IArchiveMailFinishedHold> AcquireMailFinishedAsync(ImmutableArray<(Guid Item, DocumentSaveArtifact Artifact)> bindings, CancellationToken token)
        {
            Hold = new([.. bindings.Select(binding => new FinishedLocalDeliveryArtifact(binding.Item, new MemoryStream(new byte[1000], false), 1000, "application/pdf"))]);
            return ValueTask.FromResult<IArchiveMailFinishedHold>(Hold);
        }
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? id, CancellationToken token) =>
            Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(Mask)));
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string raw, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { DownloadAudits++; throw new InvalidOperationException("Email/Print cannot call Download."); }
        public ValueTask<int> CreateAsync(int image, string machine, string printer, string reason, CancellationToken token)
        { Audits++; LastPrint = (image, machine, printer, reason); if (LoseAudit) throw new IOException("Synthetic lost reply."); return ValueTask.FromResult(77); }
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        {
            Audits++; if (LoseAudit) throw new IOException("Synthetic lost reply.");
            Rows = [.. request.Plan.Items.SelectMany(item => request.Draft.Recipients.Select((_, index) => new MailAuditRow(request.Draft.IntentId,
                item.ReviewedFacts.ItemId, request.Draft.ActorId, index, 100 + index)))]; return ValueTask.FromResult(Rows);
        }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversation, string item, CancellationToken token) => ValueTask.CompletedTask;
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => ValueTask.FromResult<ImmutableArray<string>>(["fixture-printer"]);
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token) => ValueTask.FromResult(new PrintSurface(794, 1122, 0, 0, 794, 1122, 96, 96));
        public async ValueTask DisposeAsync()
        {
            if (Owner is not null)
            {
                var state = (await Owner.ExecuteAsync(new ReadEditingState(), default)).State;
                if (state is not null) await Owners.CloseAsync(Key, state.Graph.Revision, true, default);
            }
            await Owners.DisposeAsync(); temporary.Dispose();
        }
    }
    private sealed class FinishedHold(ImmutableArray<FinishedLocalDeliveryArtifact> artifacts) : IArchiveMailFinishedHold
    {
        internal bool FailRelease;
        public DeliveryIssue Issue => DeliveryIssue.None;
        public ImmutableArray<FinishedLocalDeliveryArtifact> Artifacts => artifacts;
        public ValueTask ReleaseAsync(CancellationToken token)
        { if (FailRelease) throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); foreach (var item in artifacts) item.Content.Dispose(); return ValueTask.CompletedTask; }
    }
}
