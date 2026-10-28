using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

/// <summary>Actual private editing owners with deterministic ports; no UI/native/archive publication is asserted.</summary>
public sealed class ImageOutputInteractionTests
{
    [Fact]
    public Task RenameIsSingleAndPreventsReleaseUntilItsOwnedSessionEnds() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var row = fixture.Model.Selected!;
        using (var rename = Assert.IsType<ImageOutputViewModel.ImageOutputRenameSession>(fixture.Model.BeginRename(row)))
        {
            Assert.False(fixture.Model.CanEdit); Assert.True(fixture.Model.IsRenaming);
            Assert.Null(fixture.Model.BeginRename(row));
            await fixture.Model.ExecuteAsync();
            Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
            Assert.True(rename.TryCommit("accepted")); Assert.False(rename.TryCommit("stale second acceptance"));
            Assert.Equal("accepted", row.Name);
        }
        Assert.True(fixture.Model.CanEdit); Assert.False(fixture.Model.IsRenaming);
        await fixture.Model.ExecuteAsync();
        Assert.Equal(1, fixture.Workspace.Preparations); Assert.Equal(1, fixture.Workspace.Seals); Assert.Equal(1, fixture.Workspace.Saves);
        Assert.Equal("accepted", fixture.Workspace.Capture!.Items[0].Name.RawRequestedName);
    });

    [Fact]
    public Task ChangingSelectionAndBackPermanentlyInvalidatesTheOldRename() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var row = fixture.Model.Selected!;
        using var rename = fixture.Model.BeginRename(row)!;
        fixture.Model.Selected = fixture.Model.Items[1]; fixture.Model.Selected = row;
        Assert.True(rename.Cancellation.IsCancellationRequested); Assert.False(rename.TryCommit("foreign"));
        Assert.Empty(row.Name); Assert.Empty(fixture.Model.Items[1].Name);
        await fixture.Model.ExecuteAsync(); Assert.Equal(0, fixture.Workspace.Preparations);
    });

    [Fact]
    public Task ExternalNameChangeAndBackCannotBeOverwrittenByAnOldDialog() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var row = fixture.Model.Selected!;
        using var rename = fixture.Model.BeginRename(row)!;
        row.Name = "newer"; row.Name = "";
        Assert.True(rename.Cancellation.IsCancellationRequested); Assert.False(rename.TryCommit("old dialog"));
        Assert.Empty(row.Name);
    });

    [Fact]
    public Task CancellationAndResetKeepIdentityAndDoNotAlterOtherRows() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var row = fixture.Model.Selected!;
        row.Name = "custom"; var identity = row.DocumentIdentity;
        using (fixture.Model.BeginRename(row)) { }
        Assert.Equal("custom", row.Name);
        using (var reset = fixture.Model.BeginRename(row)) Assert.True(reset!.TryCommit(""));
        Assert.Empty(row.Name); Assert.Equal(identity, row.DocumentIdentity);
        Assert.All(fixture.Model.Items.Skip(1), other => Assert.Empty(other.Name));
    });

    [Fact]
    public Task CancelledSessionCannotOutliveAndOverwriteANewerAcceptedRename() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var row = fixture.Model.Selected!;
        using var old = fixture.Model.BeginRename(row)!;
        fixture.Model.Cancel(); Assert.True(old.Cancellation.IsCancellationRequested);
        Assert.False(old.TryCommit("cancelled")); old.Dispose();
        using (var current = fixture.Model.BeginRename(row)) Assert.True(current!.TryCommit("new accepted name"));
        Assert.False(old.TryCommit("stale old name")); Assert.Equal("new accepted name", row.Name);
    });

    [Fact]
    public Task RemovedRowAndOwnerDisposalInvalidateOutstandingRename() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var row = fixture.Model.Selected!;
        using var removed = fixture.Model.BeginRename(row)!;
        fixture.Model.Items.Remove(row);
        Assert.True(removed.Cancellation.IsCancellationRequested); Assert.False(removed.TryCommit("removed"));
        removed.Dispose(); fixture.Model.Items.Add(row); fixture.Model.Selected = row;
        using var closed = fixture.Model.BeginRename(row)!;
        await fixture.Model.DisposeAsync(); fixture.ModelDisposed = true;
        Assert.True(closed.Cancellation.IsCancellationRequested); Assert.False(closed.TryCommit("closed"));
        Assert.False(fixture.Model.CanEdit); Assert.Empty(row.Name);
    });

    [Fact]
    public Task RealLoadedRowsCaptureOwnRangeAndListAndApplyOnlyCapturedCheckedImages() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var first = fixture.Model.Items[0]; var second = fixture.Model.Items[1]; var otherDocument = fixture.Model.Items[2];
        Assert.Equal(first.DocumentIdentity, second.DocumentIdentity); Assert.NotEqual(first.DocumentIdentity, otherDocument.DocumentIdentity);
        first.PageMode = ImageOutputPageMode.Span; first.Pages = "2-2";
        second.PageMode = ImageOutputPageMode.List; second.Pages = "1,2";
        Assert.Equal(first.Editor!.Pages[1].Id, Assert.Single(first.Capture().SelectedPageIds));
        Assert.Equal(second.Editor!.Pages.Select(page => page.Id), second.Capture().SelectedPageIds);
        Assert.Equal(ImageOutputPageMode.All, otherDocument.PageMode); Assert.Empty(otherDocument.Pages);
        otherDocument.Included = false;
        var capture = fixture.Model.CaptureParameters(false);
        Assert.Same(first.Editor, capture.TemplateEditor); Assert.Equal(2, capture.Targets.Length);
        await fixture.Model.ApplyParametersAsync(capture, new(Color: EditingColorMode.Grayscale));
        Assert.All(first.Editor.Pages, page => Assert.Equal(EditingColorMode.Grayscale, page.Color));
        Assert.All(second.Editor.Pages, page => Assert.Equal(EditingColorMode.Grayscale, page.Color));
        Assert.All(otherDocument.Editor!.Pages, page => Assert.Equal(EditingColorMode.Preserve, page.Color));
        Assert.Equal("2-2", first.Pages); Assert.Equal("1,2", second.Pages); Assert.Empty(otherDocument.Pages);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task StaleCapturedApplyNeverRetargetsTheNewSelectedImage() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); var capture = fixture.Model.CaptureParameters(false);
        fixture.Model.Selected = fixture.Model.Items[2];
        await fixture.Model.Items[0].Editor!.RotateClockwiseCommand.ExecuteAsync();
        await fixture.Model.ApplyParametersAsync(capture, new(Color: EditingColorMode.Grayscale));
        Assert.All(fixture.Model.Items, row => Assert.All(row.Editor!.Pages, page => Assert.Equal(EditingColorMode.Preserve, page.Color)));
        Assert.Contains("изменилось", fixture.Model.Status);
    });

    private static async Task Serialized(Func<Task> action)
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try { await Task.Factory.StartNew(action, default, TaskCreationOptions.None, scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(15)); }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }
    private static async Task Ready(DocumentEditorViewModel editor)
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args) { if (editor.CanEdit) signal.TrySetResult(); }
        editor.PropertyChanged += Changed;
        try { if (!editor.CanEdit) await signal.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { editor.PropertyChanged -= Changed; }
    }
    private sealed class Fixture : IAsyncDisposable
    {
        internal readonly List<OutputEditingOwner> Owners = [];
        internal readonly List<EditingFixture.Lease> Leases = [];
        internal ImageOutputViewModel Model = null!; internal Workspace Workspace = null!;
        internal bool ModelDisposed;
        internal static async Task<Fixture> OpenAsync()
        {
            var fixture = new Fixture(); var items = new List<ImageOutputWorkspaceItem>();
            for (int index = 0; index < 3; index++)
            {
                var ports = new EditingFixture(); var lease = new EditingFixture.Lease(); fixture.Leases.Add(lease);
                var owner = await OutputEditingOwner.OpenAsync(lease, null, Guid.NewGuid(), () => true, ports, ports, ports, ports,
                    NullLogger<DocumentEditingSession>.Instance, default); fixture.Owners.Add(owner);
                var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
                var facts = new OutputItemFacts(Guid.NewGuid(), new ArchiveOutputSource(index < 2 ? 101 : 202, 300 + index),
                    Guid.NewGuid(), graph.Revision, true, new(true, true, false), new(true, true, false));
                string name = "controlled-image-" + index;
                items.Add(new(new(facts, true, new(name, null, true, name, true, index, "pdf"), OutputContentKind.Paged,
                    graph, [new(lease.Id, 2)], OutputPageChoice.All, []), owner, "controlled-document", ""));
            }
            fixture.Workspace = new(items); fixture.Model = new(OutputTransport.Download, fixture.Workspace, NullLoggerFactory.Instance)
            { Directory = "opaque controlled destination", Reason = "controlled interaction test" };
            await fixture.Model.InitializeAsync(); foreach (var row in fixture.Model.Items) await Ready(row.Editor!);
            return fixture;
        }
        public async ValueTask DisposeAsync()
        {
            if (!ModelDisposed) await Model.DisposeAsync();
            foreach (var owner in Owners) await owner.DisposeAsync(); foreach (var lease in Leases) await lease.DisposeAsync();
        }
    }
    // Counts real VM dispatch boundaries only; it does not publish any native/filesystem result.
    private sealed class Workspace(IReadOnlyList<ImageOutputWorkspaceItem> items) : IImageOutputWorkspace
    {
        internal int Preparations, Seals, Saves; internal OutputSelection? Capture;
        public IReadOnlyList<ImageOutputWorkspaceItem> Items => items; public IReadOnlyList<string> Refusals => [];
        public Task AddArchiveAsync(DocumentReadContext origin, ImmutableArray<int> documents, int? selectedImage, OutputTransport mode, CancellationToken token) => throw new NotSupportedException();
        public Task AddLocalAsync(EditingImportSelection source, string name, OutputLocalProvenance provenance, CancellationToken token) => throw new NotSupportedException();
        public Task PrepareDestinationAsync(string directory, OutputSelection selection, DiskOutputCollisionIntent collision, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Preparations++; Capture = selection; return Task.CompletedTask; }
        public Task SealAsync(OutputSelection selection, CancellationToken token, bool confirmedWithoutAttachments = false)
        { token.ThrowIfCancellationRequested(); Seals++; Assert.Same(Capture, selection); return Task.CompletedTask; }
        public Task<DiskOutputBatchResult> SaveAsync(string directory, DiskOutputCollisionIntent collision, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Saves++; return Task.FromResult(new DiskOutputBatchResult(Guid.NewGuid(), [])); }
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token) => throw new NotSupportedException();
        public async ValueTask DisposeAsync() { foreach (var item in items) await item.Editor!.DisposeAsync(); }
    }
}
