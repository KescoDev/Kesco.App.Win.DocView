using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Mail;

public sealed class LocalOnlyMailIntentTests
{
    [Theory]
    [InlineData("archive")]
    [InlineData("fax")]
    [InlineData("mixed")]
    [InlineData("mismatch")]
    public async Task NoAuditIntentRejectsSubstitutedArchiveFaxOrUnmatchedSelectedPayload(string kind)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-LocalMailIntent-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var audit = new Audit(); var store = new FileMailAuditIntentStore(root, audit);
            var draft = MailWorkflowTests.Draft() with { ConfirmedWithoutAttachments = true };
            var original = draft.Attachments.Items[0];
            var archive = original with { CapturedFacts = original.CapturedFacts with { Source = new ArchiveOutputSource(11, 22) } };
            var fax = original with { CapturedFacts = original.CapturedFacts with { Source = new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FaxFolder) } };
            var localSelection = draft.Attachments;
            var localPlan = OutputPlanBuilder.Build(localSelection, [original.CapturedFacts]).Plan!;
            draft = kind switch
            {
                "archive" => draft with { Attachments = localSelection with { Items = [archive] } },
                "fax" => draft with { Attachments = localSelection with { Items = [fax] } },
                "mixed" => draft with { Attachments = localSelection with { Items = [original, archive with { CapturedFacts = archive.CapturedFacts with { ItemId = Guid.NewGuid() } }] } },
                _ => draft with { Attachments = localSelection with { Items = [original with { CapturedFacts = original.CapturedFacts with { ItemId = Guid.NewGuid() } }] } }
            };
            var refusal = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureLocalOnlyAsync(new(draft, localPlan), default));
            Assert.Equal(DeliveryIssue.Invalid, refusal.Issue); Assert.Equal(0, audit.Creates); Assert.Empty(Directory.GetFiles(root, "*.audit"));
        }
        finally { Directory.Delete(root, true); }
    }
    [Fact]
    public async Task ConfirmedEmptyIntentCorrelatesSameUidWithoutAnyArchiveAuditOrCorrelationWrite()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-LocalMailIntent-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var audit = new Audit(); var store = new FileMailAuditIntentStore(root, audit);
            var draft = MailWorkflowTests.Draft() with { Attachments = new(OutputTransport.Email, "", []), ConfirmedWithoutAttachments = true };
            var plan = OutputPlanBuilder.BuildConfirmedBodyOnlyEmail(draft.Attachments).Plan!;
            await store.CaptureLocalOnlyAsync(new(draft, plan), default);
            await store.CorrelateAsync(draft.IntentId, draft.ActorId, "conversation", "item", default);
            Assert.Equal(0, audit.Creates); Assert.Equal(0, audit.Correlations);
            await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await store.CaptureLocalOnlyAsync(new(draft, plan), default));
        }
        finally { Directory.Delete(root, true); }
    }
    private sealed class Audit : IMailBusinessAudit
    {
        internal int Creates, Correlations;
        public ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
        { Creates++; return ValueTask.FromResult(ImmutableArray<MailAuditRow>.Empty); }
        public ValueTask CorrelateAsync(ImmutableArray<MailAuditRow> rows, string conversationId, string itemId, CancellationToken token)
        { Correlations++; return ValueTask.CompletedTask; }
    }
}
