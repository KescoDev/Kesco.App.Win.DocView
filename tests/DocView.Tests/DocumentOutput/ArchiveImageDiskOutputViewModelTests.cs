using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

/// <summary>Native selection ownership and no-replay UI contracts with explicit fake output receipts.</summary>
public sealed class ArchiveImageDiskOutputViewModelTests
{
    [Fact]
    public async Task NetworkApprovalDoesNotReuseLocalApprovalAndDestinationChangeRevokesBoth()
    {
        var port = new Port(); await using var model = Model(port, null); await model.Load.ExecuteAsync();
        model.Directory = @"\\synthetic\share"; model.Reason = "fixture reason"; model.ConfirmedLocal = true;
        Assert.False(model.Save.CanExecute(null)); model.ConfirmedNetwork = true; Assert.True(model.Save.CanExecute(null));
        model.Directory = @"\\synthetic\other"; Assert.False(model.ConfirmedLocal); Assert.False(model.ConfirmedNetwork);
        Assert.False(model.Save.CanExecute(null)); model.ConfirmedNetwork = true; await model.Save.ExecuteAsync();
        Assert.True(port.Input!.ConfirmedNetwork); Assert.False(port.Input.ConfirmedLocal); Assert.Equal(1, port.Submits);
    }
    [Fact]
    public async Task RelatedImagesRequireExplicitSelectionAndCannotExpandAfterSubmission()
    {
        var port = new Port(); await using var model = Model(port, null);
        await model.Load.ExecuteAsync();
        await model.Related.ExecuteAsync();
        Assert.Equal(new[] { 71 }, port.RelatedRoots.ToArray());
        Assert.Equal(3, model.Items.Count); Assert.False(model.Items[2].Selected);
        Assert.Equal(0, port.Submits);
        model.Items[2].Selected = true;
        model.Directory = "fixture-destination"; model.ConfirmedLocal = true; model.Reason = "fixture reason";
        await model.Save.ExecuteAsync();
        Assert.Equal(2, port.Input!.Selected.Length);
        Assert.Contains(model.Items[2].Choice.Id, port.Input.Selected);
        Assert.False(model.Related.CanExecute(null));
        await model.Related.ExecuteAsync(); Assert.Equal(1, port.RelatedReads);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("C:\\outside")]
    [InlineData("..")]
    public async Task UnsafeNameDoesNotSubmitAndCorrectedNameRemainsUsable(string name)
    {
        var port = new Port(); await using var model = Model(port, 12);
        await model.Load.ExecuteAsync();
        model.Directory = "fixture-destination"; model.ConfirmedLocal = true; model.Reason = "fixture reason";
        model.Items[1].RequestedName = name;
        await model.Save.ExecuteAsync();
        Assert.Equal(0, port.Submits); Assert.True(model.CanEdit);
        model.Items[1].RequestedName = "reviewed copy";
        await model.Save.ExecuteAsync();
        Assert.Equal(1, port.Submits);
        Assert.Equal("reviewed copy", port.Input!.Names[port.Choices[1].Id]);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("x", "")]
    [InlineData("fixture reason", "1,1")]
    [InlineData("fixture reason", "4")]
    public async Task InvalidInputCanBeCorrectedBeforeSingleSubmission(string reason, string pages)
    {
        var port = new Port(); await using var model = Model(port, 12);
        await model.Load.ExecuteAsync();
        model.Directory = "fixture-destination"; model.ConfirmedLocal = true;
        model.Reason = reason; model.Pages = pages;
        await model.Save.ExecuteAsync();
        Assert.Equal(0, port.Submits); Assert.True(model.CanEdit); Assert.True(model.Save.CanExecute(null));
        model.Reason = "fixture reason"; model.Pages = "3,1";
        await model.Save.ExecuteAsync();
        Assert.Equal(1, port.Submits); Assert.False(model.CanEdit);
    }

    [Fact]
    public async Task SelectedVariantAndOrderedPagesRemainCapturedAfterUnknownAndCleanupRecovery()
    {
        var port = new Port(); await using var model = Model(port, selectedImage: 12);
        await model.Load.ExecuteAsync(); Assert.Equal(2, model.Items.Count);
        Assert.False(model.Items[0].Selected); Assert.True(model.Items[1].Selected);
        model.Directory = "fixture-destination"; model.Reason = "fixture reason"; model.Pages = "3,1"; model.ConfirmedLocal = true;
        model.KeepFormat = false; model.Pdf = true;
        model.Items[1].RequestedName = "reviewed copy";
        await model.Save.ExecuteAsync();
        Assert.Equal(new[] { 3, 1 }, port.Input!.Pages.ToArray()); Assert.Equal(EditingOutputFormat.Pdf, port.Input.Format);
        Assert.Equal(port.Choices[1].Id, Assert.Single(port.Input.Selected));
        model.Items[1].RequestedName = "later edit";
        Assert.Equal("reviewed copy", port.Input.Names[port.Choices[1].Id]);
        Assert.Single(port.Input.Names);
        Assert.False(model.CanEdit); Assert.False(model.Save.CanExecute(null));
        await model.Save.ExecuteAsync(); await model.Recover.ExecuteAsync();
        Assert.Equal(1, port.Submits); Assert.Equal(1, port.Recoveries); Assert.Equal(2, model.Receipts.Count);
        Assert.Contains("Unknown", model.Receipts[0]);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsActualSubmissionBeforeDisposingOwner()
    {
        var port = new Port { Hold = true }; var model = Model(port, null);
        await model.Load.ExecuteAsync(); model.Directory = "fixture-destination"; model.Reason = "fixture reason"; model.ConfirmedLocal = true;
        var saving = model.Save.ExecuteAsync(); await port.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await model.DisposeAsync(); await saving;
        Assert.True(port.CancelObserved); Assert.True(port.Disposed); Assert.Equal(1, port.Submits);
    }

    [Fact]
    public async Task ForeignReceiptCannotFabricateOutputAndCannotCauseResubmission()
    {
        var port = new Port { ForeignReceipt = true }; await using var model = Model(port, null);
        await model.Load.ExecuteAsync(); model.Directory = "fixture-destination"; model.Reason = "fixture reason"; model.ConfirmedLocal = true;
        await model.Save.ExecuteAsync(); Assert.Empty(model.Receipts);
        Assert.False(model.Save.CanExecute(null)); Assert.Equal(1, port.Submits);
    }

    private static ArchiveImageDiskOutputViewModel Model(Port port, int? selectedImage) =>
        new(port, new DocumentNodeContext(71), [71], selectedImage, NullLogger.Instance);
    private sealed class Port : IArchiveImageDiskOutput
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Hold, ForeignReceipt, CancelObserved, Disposed;
        internal int Submits, Recoveries;
        internal int RelatedReads;
        internal ImmutableArray<int> RelatedRoots;
        internal ArchiveDiskOutputInput? Input;
        internal ImmutableArray<ArchiveDiskOutputChoice> Choices { get; }
        internal Port()
        {
            DateTime time = new(2026, 10, 8);
            var property = new DocumentPropertySnapshot(71, 1, new(1, "fixture", "", new(2026, 10, 8), false, ""), time, 1, 1, time, time, [], [], false, true, 0, DocumentPropertyFields.All);
            Choices = [new(Guid.NewGuid(), new DocumentNodeContext(71), Image(11), 11, property), new(Guid.NewGuid(), new DocumentNodeContext(71), Image(12), 11, property)];
            DocumentImageMetadata Image(int id) => new(id, 71, time, 1, time, 1, 0, time, 1, "PDF", 3, 100, null, "");
        }
        public Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadChoicesAsync(DocumentReadContext origin, ImmutableArray<int> documentIds, CancellationToken token)
            => Task.FromResult(Choices);
        public Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadRelatedChoicesAsync(ImmutableArray<int> documentIds, CancellationToken token)
        {
            RelatedReads++; RelatedRoots = documentIds;
            var original = Choices[0];
            return Task.FromResult<ImmutableArray<ArchiveDiskOutputChoice>>([original with
            {
                Id = Guid.NewGuid(), Origin = new DocumentNodeContext(71, CatalogLinkDirection.Bases),
                Image = original.Image with { DocumentId = 72, ImageId = 21 }, MainImageId = 21,
                Properties = original.Properties with { DocumentId = 72 }
            }]);
        }
        public async Task<DiskOutputBatchResult> ExecuteAsync(ArchiveDiskOutputInput input, CancellationToken token)
        {
            Input = input; Submits++; Entered.TrySetResult();
            if (Hold)
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
                catch (OperationCanceledException) { CancelObserved = true; throw; }
            }
            return new(Guid.NewGuid(), input.Selected.Select(id => new DiskOutputItemResult(ForeignReceipt ? Guid.NewGuid() : id,
                DiskPublicationOutcome.WithoutPublication(DiskOutputStatus.Unknown, DiskOutputIssue.PublicationUnconfirmed), DiskOutputCleanupStatus.Released)).ToImmutableArray());
        }
        public Task<bool> RecoverCleanupAsync(CancellationToken token) { Recoveries++; return Task.FromResult(true); }
        public ValueTask DisposeAsync() { Assert.True(!Hold || CancelObserved); Disposed = true; return ValueTask.CompletedTask; }
    }
}
