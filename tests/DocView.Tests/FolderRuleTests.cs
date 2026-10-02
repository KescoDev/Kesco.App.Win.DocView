using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Whole B05 rule workflows: immutable revisions, manual matching, history and deterministic simulator faults.</summary>
public sealed class FolderRuleTests
{
    private static readonly WorkFolderKey Destination = new(1, 11);
    private static FolderRuleService Service(SimulatedArchiveReader store) => new(store, store, store, NullLogger<FolderRuleService>.Instance);
    private static FolderRuleDefinition TextRule(string name = "Правило", string text = "Проверьте документ") => new(name, MessageText: text);
    private static async Task<FolderRuleSnapshot> Create(SimulatedArchiveReader store, FolderRuleDefinition definition) =>
        (await Service(store).SaveAsync(Destination, definition, null, default)).Rule!;

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidConditionIdentityFailsBeforePersistence(int id) =>
        Assert.Throws<ArgumentException>(() => new FolderRuleDefinition("test", SenderId: id).Validate());
    [Fact]
    public void EmptyRuleUnsupportedFlagsAndBoundedTextAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new FolderRuleDefinition("test").Validate());
        Assert.Throws<ArgumentException>(() => TextRule("").Validate());
        Assert.Throws<ArgumentException>(() => TextRule(text: "").Validate());
        Assert.Throws<ArgumentException>(() => (TextRule() with { TypeExpansion = (FolderRuleTypeExpansion)4 }).Validate());
        Assert.Throws<ArgumentException>(() => TextRule(text: new string('a', 301)).Validate());
        Assert.Throws<ArgumentException>(() => TextRule(text: "a\0b").Validate());
    }
    [Fact]
    public void ConditionsUseIndependentMessagesAndEffectiveSigners()
    {
        var facts = new FolderRuleMatchFacts(1001, 1, [new(2, [1], "other"), new(3, [1], "literal [%]_"), new(1, [2], "sent")], new HashSet<int> { 2 }, new HashSet<int> { 3 });
        var definition = new FolderRuleDefinition("test", SenderId: 2, SignerId: 2, PersonId: 3, MessageText: "[%]_", NotSignerId: 1);
        Assert.True(FolderRuleMatcher.Matches(definition, 1, facts, new HashSet<int>(), new HashSet<int>(), new HashSet<int>()));
        Assert.False(FolderRuleMatcher.Matches(definition with { MessageText = "[_%]" }, 1, facts, new HashSet<int>(), new HashSet<int>(), new HashSet<int>()));
        Assert.Equal("a  b c d", FolderRuleMatcher.SearchCopy("a\r\nb\tc\u00a0d"));
    }
    [Fact]
    public void DirectionSwitchPreservesUnfinishedOtherConditionsAndDisablesOppositeParticipant()
    {
        var draft = new FolderRuleEditDraft(null);
        var sender = draft.Conditions.Single(x => x.Key == "SenderId"); sender.Enabled = true; sender.Value = "2";
        var signer = draft.Conditions.Single(x => x.Key == "SignerId"); signer.Enabled = true; signer.Value = "unfinished";
        draft.SetMode(FolderRuleMode.Sent);
        Assert.Same(signer, draft.Conditions.Single(x => x.Key == "SignerId"));
        signer.Value = "1";
        Assert.Null(draft.Capture(false).SenderId);
        draft.SetMode(FolderRuleMode.Received);
        Assert.False(draft.Conditions.Single(x => x.Key == "SenderId").Enabled);
    }
    [Fact]
    public async Task CrudRetainsRawTextExcludesOwnIdAndRejectsLossyEncoding()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        var original = await Create(store, TextRule("  Имя  ", "a\t[%]_ b"));
        Assert.Equal("Имя", original.Definition.Name); Assert.Equal("a\t[%]_ b", original.Definition.MessageText);
        var unchanged = await service.SaveAsync(Destination, original.Definition, original, default);
        Assert.Equal(FolderRuleOutcome.Unchanged, unchanged.Outcome); Assert.Equal(original, unchanged.Rule);
        Assert.Equal(FolderRuleOutcome.DuplicateName, (await service.SaveAsync(Destination, TextRule("имя", "different"), null, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.DuplicateConditions, (await service.SaveAsync(Destination, TextRule("other", "A\t[%]_ B"), null, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.InvalidEncoding, (await service.SaveAsync(Destination, TextRule("Emoji", "😀"), null, default)).Outcome);
        var changed = await service.SaveAsync(Destination, original.Definition with { Name = "Новое" }, original, default);
        Assert.Equal(FolderRuleOutcome.Completed, changed.Outcome); Assert.NotEqual(original.ModifiedUtc, changed.Rule!.ModifiedUtc);
        Assert.Equal(FolderRuleOutcome.Stale, (await service.SaveAsync(Destination, original.Definition, original, default)).Outcome);
        Assert.Equal(FolderRuleOutcome.Stale, (await service.DeleteAsync([original], default)).Outcome);
        Assert.Equal(FolderRuleOutcome.Completed, (await service.DeleteAsync([changed.Rule], default)).Outcome);
        Assert.Empty((await service.ReadAsync(Destination, new(), default))!.Items);
    }
    [Fact]
    public async Task PositiveClosureKeepsDirectionsSeparateAndNegativeClosureTerminatesCycles()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        var positive = await Create(store, new("positive", RelatedDocumentId: 1002));
        var preview = await service.PreviewAsync(new(positive, new(1), false), default);
        Assert.Equal(new[] { 1001, 1002, 1003 }, preview.Sample); Assert.Equal(3, preview.Matched);
        var negative = await Create(store, new("negative", UnrelatedDocumentId: 1001));
        store.AddFolderRuleLink(1003, 1001);
        var request = new FolderRuleApplyRequest(negative, new(1), false);
        var before = await service.PreviewAsync(request, default); Assert.Equal(121, before.Matched);
        Assert.DoesNotContain(1001, before.Sample!); Assert.DoesNotContain(1006, before.Sample!);
        var result = await service.ApplyAsync(request, default);
        Assert.Equal(121, result.Receipt!.Added); Assert.Equal(121, result.Receipt.Removed);
        Assert.Equal(4, (await store.GetDocumentsAsync(new(1), new(0, 200), default)).Items.Count);
        Assert.Equal(125, (await store.GetDocumentsAsync(new(1, 10), new(0, 200), default)).Items.Count);
        var history = new WorkHistory(new(store, NullLogger<WorkBatchService>.Instance)); history.RecordBatch(result.Receipt);
        Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        Assert.Equal(125, (await store.GetDocumentsAsync(new(1), new(0, 200), default)).Items.Count);
        Assert.Empty((await store.GetDocumentsAsync(Destination, new(0, 200), default)).Items);
    }
    [Fact]
    public async Task ApplyCopiesNonRootAndDuplicateMembershipDoesNotBecomeHistory()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        var rule = await Create(store, new("only anchor", RelatedDocumentId: 1005));
        var request = new FolderRuleApplyRequest(rule, new(1, 10), false);
        var applied = await service.ApplyAsync(request, default); Assert.Equal(1, applied.Receipt!.Added); Assert.Equal(0, applied.Receipt.Removed);
        Assert.Equal(125, (await store.GetDocumentsAsync(new(1, 10), new(0, 200), default)).Items.Count);
        var duplicate = await service.ApplyAsync(request, default); Assert.Empty(duplicate.Receipt!.Changes);
        Assert.Equal(0, (await service.PreviewAsync(new(rule, Destination, false), default)).Matched);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(new(rule, new(2), false), default));
    }
    [Fact]
    public async Task SimulatorPrecommitFaultAndCancellationPublishNothing()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        var rule = await Create(store, new("anchor", RelatedDocumentId: 1005));
        store.BeforeFolderRuleCommit = () => throw new IOException("fault");
        await Assert.ThrowsAsync<IOException>(() => service.ApplyAsync(new(rule, new(1), false), default));
        Assert.Empty((await store.GetDocumentsAsync(Destination, new(), default)).Items);
        Assert.Equal(125, (await store.GetDocumentsAsync(new(1), new(0, 200), default)).Items.Count);
        using var cancel = new CancellationTokenSource(); store.BeforeFolderRuleCommit = cancel.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ApplyAsync(new(rule, new(1), false), cancel.Token));
        store.BeforeFolderRuleCommit = null; store.SetFolderRuleAccess(false);
        Assert.Equal(FolderRuleOutcome.Unavailable, (await service.ApplyAsync(new(rule, new(1), false), default)).Outcome);
    }
    [Fact]
    public async Task SubstitutionRulesAndMembershipsRemainSeparateAndRevocationIsRechecked()
    {
        var owner = new SimulatedArchiveReader(); var store = new SimulatedSubstitutionArchive(owner);
        var service = new FolderRuleService(store, store, store, NullLogger<FolderRuleService>.Instance);
        var destination = new WorkFolderKey(2, 1011);
        var rule = (await service.SaveAsync(destination, new("sub", SenderId: 1, RelatedDocumentId: 1005), null, default)).Rule!;
        Assert.Equal(1, rule.Definition.SenderId);
        var applied = await service.ApplyAsync(new(rule, new(2), false), default); Assert.Equal(1, applied.Receipt!.Added);
        Assert.All(applied.Receipt.Changes, x => Assert.Equal(2, x.Folder.EmployeeId));
        Assert.Equal(125, (await owner.GetDocumentsAsync(new(1), new(0, 200), default)).Items.Count);
        store.Granted = false;
        Assert.Null(await service.ReadAsync(destination, new(), default));
        Assert.Equal(FolderRuleOutcome.Unavailable, (await service.DeleteAsync([rule], default)).Outcome);
    }
    [Fact]
    public async Task AutomaticSenderIgnoresTextButReceiverUsesCurrentMessageAndRootFallback()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        await Create(store, new("sent", FolderRuleMode.Sent, RecipientId: 2, MessageText: "does not occur"));
        var sender = new SimulatedMessageSendStore(store, store);
        var queued = await sender.PrepareAsync(new(1005, "ordinary text", [2], false), default);
        Assert.True(await sender.DispatchAsync(queued!, default));
        Assert.Single((await store.GetDocumentsAsync(Destination, new(), default)).Items);
        var receiver = new SimulatedArchiveReader(); await Create(receiver, new("received", SenderId: 2, MessageText: "[%]"));
        receiver.ReceiveFolderRuleMessage(2001, 3, "[%]");
        Assert.Contains((await receiver.GetDocumentsAsync(new(1), new(0, 200), default)).Items, x => x.DocumentId == 2001);
        receiver.ReceiveFolderRuleMessage(1005, 2, "[%]");
        Assert.Single((await receiver.GetDocumentsAsync(Destination, new(), default)).Items);
    }
    [Fact]
    public async Task ControllerRecordsOneWholeActionAndRequiresFreshPreviewAfterScopeChange()
    {
        var store = new SimulatedArchiveReader(); var service = Service(store);
        var rule = await Create(store, new("anchor", RelatedDocumentId: 1005));
        await using var history = new WorkHistoryViewModel(new(new(store, NullLogger<WorkBatchService>.Instance)));
        await using var controller = new FolderRulesViewModel(Destination, "Пустая папка", service,
            new(store, NullLogger<ArchiveBrowser>.Instance), history);
        await controller.LoadAsync(); await controller.BeginApplyAsync(controller.Items.Single());
        Assert.DoesNotContain(controller.Sources, x => x.Key == Destination);
        await controller.PreviewAsync(new(1), false); Assert.True(controller.CanApply(new(1), false));
        controller.InvalidatePreview(); Assert.False(controller.CanApply(new(1), false));
        await controller.PreviewAsync(new(1), false); await controller.ApplyAsync(new(1), false);
        Assert.Equal(1, controller.AppliedVersion); Assert.Single(history.Undo);
        Assert.Equal(2, Assert.IsType<WorkHistoryEntry>(history.Undo[0]).Changes.Count);
    }
    [Fact]
    public async Task ControllerPreservesDraftOnConflictAndBlocksUnknownWriteUntilExplicitRead()
    {
        var store = new SimulatedArchiveReader(); await Create(store, TextRule());
        await using var controller = new FolderRulesViewModel(Destination, "test", Service(store), new(store, NullLogger<ArchiveBrowser>.Instance));
        await controller.LoadAsync(); var draft = controller.BeginEdit(controller.Items.Single()); draft.Name = "changed";
        store.BeforeFolderRuleCommit = () => throw new IOException("fault"); await controller.SaveAsync(draft);
        Assert.True(controller.IsUncertain); Assert.Same(draft, controller.Editor); Assert.Equal(0, controller.SavedVersion);
        store.BeforeFolderRuleCommit = null; await controller.LoadAsync(); Assert.False(controller.IsUncertain);
        await controller.SaveAsync(draft); Assert.Equal(1, controller.SavedVersion); Assert.Null(controller.Editor);
    }
}
