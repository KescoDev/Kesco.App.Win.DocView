using System.Collections.Immutable;
using System.Text;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.Mail;

/// <summary>Actual Windows DPAPI metadata; fake EWS/mark boundary verifies original outcome and restart without sending.</summary>
public sealed class NativeFaxMailTransportTests
{
    [Fact]
    public async Task UnknownNeverMarksAndAcceptedRestartUsesOnlyOriginalCaptureWithoutArchiveAuditOrSendReplay()
    {
        using var files = new LoggingTests.TemporaryLogs(); var audit = new Audit();
        var store = new FileMailAuditIntentStore(files.Path, audit); var request = Request();
        var capture = new FaxMailResendCapture(request.Draft.IntentId, 7, 101, Guid.NewGuid());
        await store.CaptureFaxAsync(request, capture, default);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureFaxAsync(request, capture, default));
        var mail = new Mail(); var marker = new Marker(); var transport = new NativeFaxMailTransport(mail, store, marker, 7, NullLogger<NativeFaxMailTransport>.Instance);
        var unknown = await transport.SendAsync(new Prepared(request), default);
        Assert.Equal(DeliveryState.Unknown, unknown.State); Assert.Equal(0, marker.Calls);
        var restarted = new FileMailAuditIntentStore(files.Path, audit);
        Assert.Equal(capture, await restarted.ReadFaxAsync(capture.MailIntentId, 7, default));
        Assert.Null(await restarted.ReadFaxAsync(capture.MailIntentId, 8, default));
        mail.Accepted = true;
        await restarted.CorrelateAsync(capture.MailIntentId, 7, "original-conversation", "original-item", default);
        transport = new(mail, restarted, marker, 7, NullLogger<NativeFaxMailTransport>.Instance);
        var accepted = await transport.ReconcileAsync(capture.MailIntentId, 7, default);
        Assert.Equal(DeliveryState.Accepted, accepted.State); Assert.Equal(capture, marker.Last);
        Assert.Equal(1, mail.Sends); Assert.Equal(1, mail.Queries); Assert.Equal(1, marker.Calls);
        Assert.Equal(0, audit.Creates); Assert.Equal(1, audit.EmptyCorrelations);
        Assert.Equal(DeliveryState.NotStarted, (await transport.ReconcileAsync(capture.MailIntentId, 8, default)).State);
        Assert.Equal(1, mail.Queries); Assert.Equal(1, marker.Calls);
        string cipher = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(files.Path, capture.MailIntentId.ToString("N") + ".audit")));
        Assert.DoesNotContain("original-conversation", cipher); Assert.DoesNotContain(request.Draft.HtmlBody, cipher);
        Assert.DoesNotContain(request.Draft.Sender.Address, cipher);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarkFailureOrMissingBindingPreservesAcceptedReceiptAndNeverResends(bool missing)
    {
        using var files = new LoggingTests.TemporaryLogs(); var store = new FileMailAuditIntentStore(files.Path, new Audit());
        var request = Request(); var capture = new FaxMailResendCapture(request.Draft.IntentId, 7, 101, Guid.NewGuid());
        if (!missing) await store.CaptureFaxAsync(request, capture, default);
        var mail = new Mail { Accepted = true }; var marker = new Marker { Fail = true };
        var transport = new NativeFaxMailTransport(mail, store, marker, 7, NullLogger<NativeFaxMailTransport>.Instance);
        var result = missing ? await transport.ReconcileAsync(capture.MailIntentId, 7, default) : await transport.SendAsync(new Prepared(request), default);
        Assert.True(result.IsValidFor(capture.MailIntentId)); Assert.Equal(DeliveryState.Accepted, result.State);
        Assert.Equal(missing ? 0 : 1, mail.Sends); Assert.Equal(missing ? 0 : 1, marker.Calls);
        marker.Fail = false;
        await transport.ReconcileAsync(capture.MailIntentId, 7, default);
        Assert.Equal(missing ? 0 : 1, mail.Sends); Assert.Equal(missing ? 2 : 1, mail.Queries); Assert.Equal(missing ? 0 : 2, marker.Calls);
        if (missing)
        {
            Assert.Equal(DeliveryState.NotStarted, (await transport.SendAsync(new Prepared(request), default)).State);
            Assert.Equal(0, mail.Sends);
        }
    }

    [Fact]
    public async Task ForeignCaptureAndArchiveSourceCannotUseLocalFaxNoAuditBinding()
    {
        using var files = new LoggingTests.TemporaryLogs(); var audit = new Audit(); var store = new FileMailAuditIntentStore(files.Path, audit);
        var request = Request(); var capture = new FaxMailResendCapture(request.Draft.IntentId, 7, 101, Guid.NewGuid());
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureFaxAsync(request, capture with { ActorId = 8 }, default));
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureFaxAsync(request, capture with { MailIntentId = Guid.NewGuid() }, default));
        var archiveFacts = request.Draft.Attachments.Items[0].CapturedFacts with { Source = new ArchiveOutputSource(42, 99) };
        var archiveSelection = request.Draft.Attachments with { Items = [request.Draft.Attachments.Items[0] with { CapturedFacts = archiveFacts }] };
        var archive = new MailPreparationRequest(request.Draft with { Attachments = archiveSelection },
            OutputPlanReview.Review(archiveSelection, OutputFactsReadResult.Completed([archiveFacts]), default).Plan!);
        await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureFaxAsync(archive, capture, default));
        Assert.Null(await store.ReadFaxAsync(capture.MailIntentId, 7, default)); Assert.Equal(0, audit.Creates);
    }

    private static MailPreparationRequest Request()
    {
        var artifact = Guid.NewGuid(); var page = new EditingPage(Guid.NewGuid(), artifact, 0, new(96, 192, 96, 96, EditingCoordinateSpace.Pixels), new(0), new(0, 0, 96, 192));
        var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FaxFolder), Guid.NewGuid(), 0,
            true, new(false, true, false), new(false, true, false));
        var selection = new OutputSelection(OutputTransport.Email, "", [new(facts, true, new("fax", null, true, "fax", true, 0, ""),
            OutputContentKind.Paged, new(0, [page], EditingOutputFormat.Tiff, false, false, false, false), [new(artifact, 1)], OutputPageChoice.All, [])]);
        var draft = new MailDraft(Guid.NewGuid(), 7, new("sender@example.invalid", ""), [new("recipient@example.invalid", "")], "Synthetic", "<p>private</p>", selection);
        return new(draft, OutputPlanReview.Review(selection, OutputFactsReadResult.Completed([facts]), default).Plan!);
    }
    private sealed class Prepared(MailPreparationRequest request) : IPreparedMail
    {
        public MailPreparationRequest Preparation => request;
        public ImmutableArray<MailAttachmentRead> Attachments => [];
        public DeliveryIssue PreparationIssue => DeliveryIssue.None;
        public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask;
    }
    private sealed class Audit : IMailBusinessAudit
    {
        internal int Creates, EmptyCorrelations;
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        { Creates++; throw new InvalidOperationException("Local fax cannot create archive audit."); }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversation, string item, CancellationToken token)
        { Assert.Empty(rows); EmptyCorrelations++; return ValueTask.CompletedTask; }
    }
    private sealed class Marker : IFaxMailResendMarker
    {
        internal int Calls; internal bool Fail; internal FaxMailResendCapture? Last;
        public ValueTask<FaxMailMarkState> MarkAsync(FaxMailResendCapture capture, DeliveryReceipt receipt, CancellationToken token)
        { Calls++; Last = capture; if (Fail) throw new IOException("Synthetic mark failure."); return ValueTask.FromResult(FaxMailMarkState.Marked); }
    }
    private sealed class Mail : IMailTransport
    {
        internal int Sends, Queries; internal bool Accepted;
        public ValueTask<DeliveryReceipt> SendAsync(IPreparedMail source, CancellationToken token)
        { Sends++; return ValueTask.FromResult(Result(source.Preparation.Draft.IntentId)); }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intent, int actor, CancellationToken token)
        { Queries++; return ValueTask.FromResult(Result(intent)); }
        private DeliveryReceipt Result(Guid intent) => Accepted ? new(intent, DeliveryState.Accepted, DeliveryIssue.None, "original-item") : new(intent, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
    }
}
