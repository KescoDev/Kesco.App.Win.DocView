using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable partial-rule deletion state; no SQL/WPF or fake whole-action rollback.</summary>
public sealed class FolderRulePartialDeletionTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task SimulatorReportsOnlyIndependentlyVerifiedPrefix(bool loseFirstResponse, int verified)
    {
        var store = new SimulatedArchiveReader(); var destination = new WorkFolderKey(1, 11);
        var first = (await store.SaveAsync(destination, new("first", MessageText: "one"), null, default)).Rule!;
        var second = (await store.SaveAsync(destination, new("second", MessageText: "two"), null, default)).Rule!;
        if (loseFirstResponse) store.AfterFolderRuleDelete = _ => throw new IOException("unobserved stand failure");
        else store.BeforeFolderRuleDelete = id => { if (id == second.Id) throw new IOException("unobserved stand failure"); };
        var error = await Assert.ThrowsAsync<FolderRuleException>(() => store.DeleteRulesAsync([first, second], default));
        Assert.True(error.MayHaveChangedRules); Assert.Equal(verified, error.VerifiedDeleted);
        Assert.Equal(second.Id, Assert.Single((await store.ReadAsync(destination, new(), default))!.Items).Id);
        Assert.DoesNotContain("unobserved stand failure", error.Message);
    }

    [Fact]
    public async Task ViewModelPreservesOldListAndBlocksReplayUntilExplicitRefresh()
    {
        var store = new SimulatedArchiveReader(); var destination = new WorkFolderKey(1, 11);
        await store.SaveAsync(destination, new("first", MessageText: "one"), null, default);
        await store.SaveAsync(destination, new("second", MessageText: "two"), null, default);
        var service = new FolderRuleService(store, store, store, NullLogger<FolderRuleService>.Instance);
        await using var model = new FolderRulesViewModel(destination, "stand", service, new(store, NullLogger<ArchiveBrowser>.Instance));
        await model.LoadAsync(); var original = model.Items.ToArray(); int calls = 0;
        store.BeforeFolderRuleDelete = id => { calls++; if (id == original[1].Id) throw new IOException("unobserved stand failure"); };
        await model.DeleteAsync(original); Assert.True(model.IsUncertain); Assert.Equal(original, model.Items); Assert.Equal(2, calls);
        Assert.Contains("Проверено удалений: 1", model.Status); Assert.DoesNotContain("unobserved stand failure", model.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => model.DeleteAsync(original)); Assert.Equal(2, calls);
        store.BeforeFolderRuleDelete = null; await model.LoadAsync(); Assert.False(model.IsUncertain); Assert.Single(model.Items);
        await model.DeleteAsync(model.Items); Assert.Empty(model.Items);
    }

    [Fact]
    public async Task SimulatorNormalFinalAcknowledgementSurvivesLateCancellation()
    {
        var store = new SimulatedArchiveReader(); var destination = new WorkFolderKey(1, 11);
        var original = (await store.SaveAsync(destination, new("first", MessageText: "one"), null, default)).Rule!;
        using var cancellation = new CancellationTokenSource(); store.AfterFolderRuleDelete = _ => cancellation.Cancel();
        var result = await store.DeleteRulesAsync([original], cancellation.Token);
        Assert.True(cancellation.IsCancellationRequested); Assert.Equal(FolderRuleOutcome.Completed, result.Outcome); Assert.Equal(1, result.Deleted);
    }
}
