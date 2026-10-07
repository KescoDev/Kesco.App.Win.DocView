using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DocView.Tests.DocumentOutput;

/// <summary>Actual B13 native finished handles consumed by the integrated A workflows, without external sends or print jobs.</summary>
public sealed class FinishedLocalDeliveryTests
{
    [Fact]
    public async Task MailReadsExactNativeBytesWithEmailOnlyRightsAndNeverReplaysUnknown()
    {
        await using var scope = await Scope.OpenAsync(); var selection = scope.Selection(OutputTransport.Email);
        var draft = Draft(selection); var producer = new FinishedLocalMailPreparation(scope.Provider, draft, scope.Bindings,
            _ => ValueTask.FromResult(OutputFactsReadResult.Completed([selection.Items[0].CapturedFacts])));
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var endpoint = new ReadingMail(scope.Output.Sha256); var workflow = new MailWorkflow(delivery, producer, endpoint);
        var receipt = await workflow.SendAsync(draft, scope.Token); Assert.Equal(DeliveryState.Unknown, receipt.State);
        Assert.Equal(1, endpoint.Calls); Assert.True(endpoint.BytesVerified); Assert.NotNull(endpoint.Handle); Assert.True(endpoint.Handle.IsClosed);
        Assert.Equal(receipt, await workflow.SendAsync(draft, scope.Token)); Assert.Equal(1, endpoint.Calls);
        Assert.Equal(DeliveryState.Accepted, (await workflow.ReconcileAsync(draft.IntentId, draft.ActorId, scope.Token)).State);
        Assert.Equal(1, endpoint.Calls);
    }
    [Fact]
    public async Task EmailRevokedAfterBorrowRefusesTransportAndReleasesNativeHold()
    {
        await using var scope = await Scope.OpenAsync(); var selection = scope.Selection(OutputTransport.Email); var draft = Draft(selection);
        int reads = 0;
        var producer = new FinishedLocalMailPreparation(scope.Provider, draft, scope.Bindings, _ =>
        {
            var facts = selection.Items[0].CapturedFacts;
            if (++reads >= 3) facts = facts with { Rights = new(true, false, true) };
            return ValueTask.FromResult(OutputFactsReadResult.Completed([facts]));
        });
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var endpoint = new ReadingMail(scope.Output.Sha256);
        var receipt = await new MailWorkflow(delivery, producer, endpoint).SendAsync(draft, scope.Token);
        Assert.Equal(DeliveryState.NotStarted, receipt.State); Assert.Equal(DeliveryIssue.Denied, receipt.Issue); Assert.Equal(0, endpoint.Calls);
        await using var proof = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Bindings.Values.Single(), scope.Token);
    }
    [Fact]
    public async Task PlanWithSameIdentityButDifferentPagesCannotBorrowDraftOutput()
    {
        await using var scope = await Scope.OpenAsync(); var selection = scope.Selection(OutputTransport.Email); var draft = Draft(selection);
        var producer = new FinishedLocalMailPreparation(scope.Provider, draft, scope.Bindings,
            _ => ValueTask.FromResult(OutputFactsReadResult.Completed([selection.Items[0].CapturedFacts])));
        var changed = selection with { Items = [selection.Items[0] with { PageChoice = OutputPageChoice.Selected, SelectedPageIds = [scope.Graph.Pages[0].Id] }] };
        var plan = OutputPlanBuilder.Build(changed, [selection.Items[0].CapturedFacts]).Plan!;
        Assert.Equal(DeliveryIssue.Invalid, (await Assert.ThrowsAsync<DeliveryRefusalException>(() => producer.PrepareAsync(new(draft, plan), scope.Token).AsTask())).Issue);
    }
    [Fact]
    public async Task PrintUsesSeparateRightsActualNativePreviewAndFinishedReadHandle()
    {
        await using var scope = await Scope.OpenAsync(); var selection = scope.Selection(OutputTransport.Print);
        var request = new PrintRequest(Guid.NewGuid(), 1, "FIXTURE", 1, PrintOrientation.Portrait, PrintScale.Original, new(0, 0, 0, 0), true, [], selection);
        bool denied = false;
        var producer = new FinishedLocalPrintPreparation(scope.Provider, request, scope.Bindings,
            _ => ValueTask.FromResult(OutputFactsReadResult.Completed([selection.Items[0].CapturedFacts with { Rights = new(true, true, !denied) }])),
            (id, token) => new(scope.Provider.RenderAsync(scope.Source, scope.Graph.Pages.Single(page => page.Id == id), null, new(), 128, 128, token)));
        var preview = await producer.PreviewAsync(request, scope.Graph.Pages[0].Id, scope.Token);
        Assert.InRange(preview.Width, 1, 128); Assert.InRange(preview.Pixels.Length, 1, 128 * 128 * 4);
        var prepared = Assert.IsType<FinishedLocalPrint>(await producer.PrepareAsync(request, scope.Token));
        try
        {
            var artifact = Assert.Single(prepared.Artifacts); Assert.Equal(scope.Output.Sha256, Convert.ToHexString(await SHA256.HashDataAsync(artifact.Content, scope.Token)), ignoreCase: true);
        }
        finally { await prepared.ReleaseAsync(scope.Token); }
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var endpoint = new ReadingPrint(scope.Output.Sha256); var workflow = new PrintWorkflow(delivery, producer, endpoint);
        var submitted = await workflow.SubmitAsync(request, scope.Token);
        Assert.Equal(DeliveryState.Accepted, submitted.State); Assert.True(endpoint.BytesVerified); Assert.Equal(1, endpoint.Calls);
        Assert.Equal(submitted, await workflow.SubmitAsync(request, scope.Token)); Assert.Equal(1, endpoint.Calls);
        denied = true;
        Assert.Equal(DeliveryIssue.Denied, (await Assert.ThrowsAsync<DeliveryRefusalException>(() => producer.PrepareAsync(request, scope.Token).AsTask())).Issue);
    }
    [Fact]
    public async Task PartialBorrowFailureTransfersRefusedOwnerAndReleasesEarlierExactHandle()
    {
        await using var scope = await Scope.OpenAsync(); var selection = scope.Selection(OutputTransport.Email);
        var first = selection.Items[0]; var otherSource = Guid.NewGuid();
        var second = first with
        {
            CapturedFacts = first.CapturedFacts with { ItemId = Guid.NewGuid(), Source = new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.ImageFolder) },
            Editing = scope.Graph with { Pages = scope.Graph.Pages.Select(page => page with { Id = Guid.NewGuid(), ArtifactId = otherSource }).ToImmutableArray() },
            Artifacts = [new(otherSource, scope.Graph.Pages.Length)]
        };
        selection = selection with { Items = [first, second] }; var draft = Draft(selection);
        var bindings = scope.Bindings.ToDictionary();
        bindings.Add(second.CapturedFacts.ItemId, bindings[first.CapturedFacts.ItemId] with { Token = Guid.NewGuid() });
        var facts = selection.Items.Select(item => item.CapturedFacts).ToImmutableArray();
        var producer = new FinishedLocalMailPreparation(scope.Provider, draft, bindings, _ => ValueTask.FromResult(OutputFactsReadResult.Completed(facts)));
        var prepared = await producer.PrepareAsync(new(draft, OutputPlanBuilder.Build(selection, facts).Plan!), scope.Token);
        Assert.Equal(DeliveryIssue.PreparationFailed, prepared.PreparationIssue);
        var stream = Assert.IsAssignableFrom<FileStream>(Assert.Single(prepared.Attachments).Content);
        var handle = stream.SafeFileHandle; Assert.False(handle.IsClosed);
        await prepared.ReleaseAsync(scope.Token); Assert.True(handle.IsClosed);
        await prepared.ReleaseAsync(scope.Token);
        await using var proof = await scope.Provider.BorrowFinishedSaveArtifactAsync(scope.Bindings.Values.Single(), scope.Token);
    }
    private static MailDraft Draft(OutputSelection selection) => new(Guid.NewGuid(), 1, new("sender@example.invalid", "Fixture"),
        [new("recipient@example.invalid", "Fixture")], "Fixture", "Fixture", selection);
    private sealed class ReadingMail(string expected) : IMailTransport
    {
        internal int Calls;
        internal bool BytesVerified;
        internal Microsoft.Win32.SafeHandles.SafeFileHandle? Handle;
        public async ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token)
        {
            Calls++; var attachment = Assert.Single(preparation.Attachments); Handle = Assert.IsAssignableFrom<FileStream>(attachment.Content).SafeFileHandle;
            Assert.False(attachment.Content.CanWrite); Assert.Equal(0, attachment.Content.Position);
            Assert.Equal(expected, Convert.ToHexString(await SHA256.HashDataAsync(attachment.Content, token)), ignoreCase: true);
            BytesVerified = true;
            return new(preparation.Preparation.Draft.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actor, CancellationToken token) => ValueTask.FromResult(new DeliveryReceipt(id, DeliveryState.Accepted, DeliveryIssue.None, "FIXTURE"));
    }
    private sealed class ReadingPrint(string expected) : IPrintAdapter
    {
        internal int Calls;
        internal bool BytesVerified;
        public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
        {
            Calls++; var item = Assert.Single(Assert.IsType<FinishedLocalPrint>(preparation).Artifacts);
            Assert.Equal(expected, Convert.ToHexString(await SHA256.HashDataAsync(item.Content, token)), ignoreCase: true); BytesVerified = true;
            return new(preparation.Request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "FIXTURE");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actor, CancellationToken token) => ValueTask.FromResult(new DeliveryReceipt(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
        public ValueTask<bool> CancelAsync(string jobId, CancellationToken token) => ValueTask.FromResult(false);
    }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "DocView-DeliveryBridge-" + Guid.NewGuid().ToString("N"));
        private readonly CancellationTokenSource deadline = new(TimeSpan.FromMinutes(2));
        private readonly Guid itemId = Guid.NewGuid(), contentVersion = Guid.NewGuid(), registration = Guid.NewGuid();
        internal ProcessEditingArtifactProvider Provider { get; }
        internal IEditingArtifactLease Source { get; private set; } = null!;
        internal IEditingArtifactLease Output { get; private set; } = null!;
        internal DocumentEditingSnapshot Graph { get; private set; } = null!;
        internal CancellationToken Token => deadline.Token;
        internal IReadOnlyDictionary<Guid, DocumentSaveArtifact> Bindings => new Dictionary<Guid, DocumentSaveArtifact>
        { [itemId] = new(Output.Id, Output.PreferredOutput, Output.NativePages.Length, Output.Bytes, Output.Sha256) };
        private Scope()
        {
            Directory.CreateDirectory(root);
            Provider = new(Path.Combine(root, "work"), Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                new NoArchiveReads(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        }
        internal static async Task<Scope> OpenAsync()
        {
            var scope = new Scope();
            try
            {
                string path = Path.Combine(scope.root, "source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
                using var registration = scope.Provider.RegisterImport(path);
                scope.Source = await scope.Provider.OpenImportAsync(registration.Selection, scope.Token);
                var pages = scope.Source.NativePages.Select((geometry, index) => new EditingPage(Guid.NewGuid(), scope.Source.Id, index, geometry, new(0), geometry.Bounds));
                scope.Graph = new DocumentEditingState(pages, EditingOutputFormat.Tiff).Snapshot();
                scope.Output = await scope.Provider.PrepareNativeOutputAsync(scope.Graph, [scope.Source], scope.Token); return scope;
            }
            catch { await scope.DisposeAsync(); throw; }
        }
        internal OutputSelection Selection(OutputTransport transport)
        {
            var rights = new OutputRights(false, transport == OutputTransport.Email, transport == OutputTransport.Print);
            var facts = new OutputItemFacts(itemId, new LocalOutputSource(registration, OutputLocalProvenance.ImageFolder), contentVersion, Graph.Revision, true, rights, rights);
            return new(transport, "fixture", [new(facts, true, new("fixture", null, true, "fixture", true, 0, ""), OutputContentKind.Paged,
                Graph, [new(Source.Id, Source.NativePages.Length)], OutputPageChoice.All, [])]);
        }
        public async ValueTask DisposeAsync()
        {
            if (Output is not null) await Output.DisposeAsync(); if (Source is not null) await Source.DisposeAsync(); await Provider.DisposeAsync(); deadline.Dispose();
            string full = Path.GetFullPath(root);
            if (!string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(full).StartsWith("DocView-DeliveryBridge-", StringComparison.Ordinal)) throw new InvalidOperationException("Invalid private cleanup root.");
            Directory.Delete(full, true);
        }
    }
    private sealed class NoArchiveReads : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
            => throw new InvalidOperationException("Local finished bridge must not discover archive paths.");
    }
}
