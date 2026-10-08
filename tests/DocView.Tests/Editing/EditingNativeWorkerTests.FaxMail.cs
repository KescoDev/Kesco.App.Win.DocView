using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task ActualFaxMailUsesHeldSnapshotAndFinishedStreamsWithoutArchiveAuditOrOriginalCleanup()
    {
        string path = Path.Combine(directory, "fax-mail.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        var row = MailFaxRow(Path.GetFileName(path)); var workspace = new MailFaxWorkspace(row); var audit = new MailFaxAudit();
        var intents = new FileMailAuditIntentStore(directory, audit);
        await using var provider = Provider();
        await using var source = new NativeFaxMailPreparation(provider, workspace, intents, 1, row, NullLogger<NativeFaxMailPreparation>.Instance);
        var read = new FaxRead(path); await source.InitializeAsync(read, default); await read.DisposeAsync();
        File.Move(path, path + ".original"); await File.WriteAllBytesAsync(path, [1, 2, 3]);
        byte[] originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path + ".original"));
        var draft = MailFaxDraft(source.Selection); var review = OutputPlanReview.Review(draft.Attachments, await source.ReadFactsAsync(draft, default), default);
        Assert.NotNull(review.Plan); Assert.IsType<LocalOutputSource>(review.Plan.Items.Single().ReviewedFacts.Source);
        var prepared = await source.PrepareAsync(new(draft, review.Plan), default);
        Assert.Single(prepared.Attachments); var attachment = prepared.Attachments.Single();
        Assert.True(attachment.Content.CanRead); Assert.False(attachment.Content.CanWrite); Assert.Equal(0, attachment.Content.Position);
        Assert.Equal("image/tiff", attachment.ContentType); Assert.True(attachment.Length > 100);
        using var bytes = new MemoryStream(); await attachment.Content.CopyToAsync(bytes); Assert.Equal(attachment.Length, bytes.Length);
        Assert.Equal(new byte[] { (byte)'I', (byte)'I' }, bytes.ToArray().Take(2).ToArray());
        attachment.Content.Position = 0;
        using (var registration = provider.RegisterHeldImport(Assert.IsAssignableFrom<FileStream>(attachment.Content), "TIF"))
        {
            await using var inspection = await provider.OpenImportAsync(registration.Selection, default);
            Assert.Equal(2, inspection.NativePages.Length);
            Assert.All(inspection.NativePages, geometry => { Assert.Equal(64, geometry.Width); Assert.Equal(96, geometry.Height); });
        }
        Assert.Equal(new(draft.IntentId, 1, row.Id, row.Version), await new FileMailAuditIntentStore(directory, audit).ReadFaxAsync(draft.IntentId, 1, default));
        Assert.Equal(0, audit.Creates); Assert.Equal(0, workspace.Mutations);
        await prepared.ReleaseAsync(default); await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
        Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path + ".original")));
    }

    [Theory]
    [InlineData("rights")]
    [InlineData("version")]
    [InlineData("actor")]
    public async Task FaxMailRefusesRevokedUnsavedAuthorityChangedFaxOrForeignActorBeforeBindingAndPreparation(string change)
    {
        string path = Path.Combine(directory, "fax-mail-denial.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        var row = MailFaxRow(Path.GetFileName(path)); var workspace = new MailFaxWorkspace(row); var audit = new MailFaxAudit();
        var intents = new FileMailAuditIntentStore(directory, audit);
        await using var provider = Provider();
        await using var source = new NativeFaxMailPreparation(provider, workspace, intents, 1, row, NullLogger<NativeFaxMailPreparation>.Instance);
        await using var read = new FaxRead(path); await source.InitializeAsync(read, default);
        var draft = MailFaxDraft(source.Selection);
        if (change == "rights") workspace.Current = row with { Rights = row.Rights with { MailResend = false } };
        if (change == "version") workspace.Current = row with { Version = Guid.NewGuid() };
        if (change == "actor") draft = draft with { ActorId = 2 };
        Assert.Equal(OutputFactsReadStatus.Unavailable, (await source.ReadFactsAsync(draft, default)).Status);
        Assert.Null(await intents.ReadFaxAsync(draft.IntentId, 1, default)); Assert.Equal(0, audit.Creates); Assert.Equal(0, workspace.Mutations);
        Assert.True(read.Content.CanRead);
    }

    private static FaxSummary MailFaxRow(string name) => new(101, 3, FaxDirection.Outgoing, -1, false, false, false,
        DateTimeOffset.UtcNow, "Synthetic", name, "", "", Guid.NewGuid(), new(true, false, true, true, false));
    private static MailDraft MailFaxDraft(OutputSelection selection) => new(Guid.NewGuid(), 1, new("sender@example.invalid", ""),
        [new("recipient@example.invalid", "")], "Synthetic", "<p>private</p>", selection);
    private sealed class MailFaxWorkspace(FaxSummary row) : IFaxWorkspaceStore
    {
        internal FaxSummary Current = row; internal int Mutations;
        public ValueTask<FaxSummary?> ReadAsync(int actor, int id, CancellationToken token) => ValueTask.FromResult<FaxSummary?>(Current);
        public ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token) => ValueTask.FromResult(new FaxPage([Current], false));
        public ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token)
        { Mutations++; throw new InvalidOperationException("Mail preparation cannot mutate fax."); }
    }
    private sealed class MailFaxAudit : IMailBusinessAudit
    {
        internal int Creates;
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        { Creates++; throw new InvalidOperationException("Fax folder is not an archive source."); }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversation, string item, CancellationToken token) => ValueTask.CompletedTask;
    }
}
