using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Mail/print/download authority waits must not silently replace the original editor intent.</summary>
public sealed class EditorOutputCaptureTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Native_selection_capture_retains_fragment_or_remainder_and_rejects_a_new_revision(bool fragment, bool stale)
    {
        await SerializedAsync(async () =>
        {
            var data = new EditingFixture();
            await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
            await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await ReadyAsync(editor, () => editor.CanEdit);
            try
            {
                var expected = editor.CaptureArchiveCopy(false);
                var first = editor.Pages[0].Id;
                var chosen = new DocumentSaveSelection(editor.State!.Graph.Format, [first], [], Fragment: fragment ? new(0, 0, 1, 1) : null)
                { RetainPageRemainder = !fragment };
                var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(data.Properties), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
                var baseline = (await access.ReadAsync(data.Origin, data.Image, default)).Access!;
                if (stale)
                {
                    await editor.RotateClockwiseCommand.ExecuteAsync();
                    await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > expected.Revision);
                    var error = Assert.Throws<DocumentSaveOperationException>(() => editor.CaptureArchiveSelection(baseline, expected, chosen));
                    Assert.Equal(DocumentSaveIssue.Conflict, error.Issue);
                }
                else
                {
                    var capture = editor.CaptureArchiveSelection(baseline, expected, chosen);
                    Assert.Equal(expected.Revision, capture.Source.GraphRevision);
                    Assert.Equal(first, Assert.Single(capture.Selection.EditingPages));
                    Assert.Equal(chosen.Fragment, capture.Selection.Fragment);
                    Assert.Equal(!fragment, capture.Selection.RetainPageRemainder);
                    Assert.False(editor.IsDirty);
                }
                Assert.Equal(0, data.RenderCalls); Assert.Equal(0, data.Properties.Saves);
            }
            finally { Assert.True((await host.PrepareShutdownAsync(default)).Allowed); }
        });
    }
    [Theory]
    [InlineData(false, "revision")]
    [InlineData(true, "revision")]
    [InlineData(false, "selection")]
    [InlineData(true, "selection")]
    [InlineData(false, "unchanged")]
    [InlineData(true, "unchanged")]
    [InlineData(false, "cancel")]
    [InlineData(true, "cancel")]
    [InlineData(false, "denied")]
    [InlineData(true, "denied")]
    public async Task Fresh_read_preserves_the_original_revision_selection_and_cancellation(bool selectedOnly, string change)
    {
        await SerializedAsync(async () =>
        {
            var data = new EditingFixture();
            await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
            await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await using var peer = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await ReadyAsync(editor, () => editor.CanEdit); await ReadyAsync(peer, () => peer.CanEdit);
            try
            {
                var first = editor.Pages[0].Id; var second = editor.Pages[1].Id;
                editor.SetSelection([first]); long original = editor.State!.Graph.Revision;
                var store = new GateProperties(data.Properties.Current!);
                var access = new DocumentEditingAccessService(new(store, NullLogger<DocumentPropertyService>.Instance), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
                using var cancel = new CancellationTokenSource();
                var pending = editor.CaptureArchiveOutputAsync(access, selectedOnly, cancel.Token);
                await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                if (change == "revision")
                {
                    await peer.RotateClockwiseCommand.ExecuteAsync();
                    await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > original);
                }
                else if (change == "selection") editor.SetSelection([second]);
                else if (change == "cancel") cancel.Cancel();
                else if (change == "denied") store.Denied = true;
                store.Release.TrySetResult();
                if (change is "revision" or "selection" or "denied")
                {
                    var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(async () => await pending);
                    Assert.Equal(change == "denied" ? DocumentSaveIssue.Denied : DocumentSaveIssue.Conflict, error.Issue);
                }
                else if (change == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
                else
                {
                    var captured = await pending;
                    Assert.Equal(original, captured.Source.GraphRevision);
                    Assert.Equal(selectedOnly ? new[] { first } : [], captured.Selection.EditingPages);
                    Assert.Equal(data.Image, captured.Source.Baseline.Image);
                }
                // The native access contract reads properties before AND after its content read.
                // Denial/cancellation at the first read ends that contract early.
                Assert.Equal(change is "cancel" or "denied" ? 1 : 2, store.Reads);
                Assert.Equal(0, data.RenderCalls); Assert.Equal(0, data.Properties.Saves);
            }
            finally
            {
                Assert.True((await host.PrepareShutdownAsync(default)).Allowed);
            }
        });
    }

    [Fact]
    public async Task Empty_selected_output_refuses_before_authority_read()
    {
        await SerializedAsync(async () =>
        {
            var data = new EditingFixture();
            await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
            await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await ReadyAsync(editor, () => editor.CanEdit); editor.SetSelection([]);
            var store = new GateProperties(data.Properties.Current!);
            var access = new DocumentEditingAccessService(new(store, NullLogger<DocumentPropertyService>.Instance), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
            var error = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => editor.CaptureArchiveOutputAsync(access, true, default));
            Assert.Equal(DocumentSaveIssue.CapabilityUnavailable, error.Issue);
            Assert.Equal(0, store.Reads); Assert.Equal(0, data.RenderCalls);
            Assert.True((await host.PrepareShutdownAsync(default)).Allowed);
        });
    }

    [Fact]
    public async Task Fit_selection_is_window_local_and_rejects_a_shared_revision_change_without_render_or_mutation()
    {
        await SerializedAsync(async () =>
        {
            var data = new EditingFixture();
            await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            await using var host = new DocumentEditingHostService(registry, new Discard(), NullLogger<DocumentEditingHostService>.Instance);
            await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await using var peer = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
            await ReadyAsync(editor, () => editor.CanEdit); await ReadyAsync(peer, () => peer.CanEdit);
            try
            {
                editor.SetDisplayMetrics(new(180, 120)); peer.SetDisplayMetrics(new(180, 120));
                long revision = editor.State!.Graph.Revision;
                var selection = new EditorCropIntent(editor.ActivePage!.Id, revision, new(0, 0, 1, 1));
                await editor.FitSelectionCommand.ExecuteAsync(selection);
                Assert.Equal(EditorDisplayMode.PixelPercent, editor.DisplayMode);
                Assert.Equal(EditorDisplayMode.FitWidth, peer.DisplayMode);
                Assert.Equal(revision, editor.State.Graph.Revision); Assert.False(editor.IsDirty);
                Assert.Equal(0, data.RenderCalls);
                await editor.DisplayModeCommand.ExecuteAsync(EditorDisplayMode.FitWidth);
                await peer.RotateClockwiseCommand.ExecuteAsync();
                await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > revision);
                Assert.False(editor.FitSelectionCommand.CanExecute(selection));
                await editor.FitSelectionCommand.ExecuteAsync(selection);
                Assert.Equal(EditorDisplayMode.FitWidth, editor.DisplayMode);
                Assert.Equal(0, data.RenderCalls); Assert.Equal(0, data.Properties.Saves);
            }
            finally { Assert.True((await host.PrepareShutdownAsync(default)).Allowed); }
        });
    }

    private static async Task SerializedAsync(Func<Task> action)
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try { await Task.Factory.StartNew(action, default, TaskCreationOptions.None, scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(10)); }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }
    private static async Task ReadyAsync(DocumentEditorViewModel editor, Func<bool> condition)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args) { if (condition()) ready.TrySetResult(); }
        editor.PropertyChanged += Changed;
        try { if (!condition()) await ready.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
        finally { editor.PropertyChanged -= Changed; }
    }
    private sealed class Discard : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }
    private sealed class GateProperties(DocumentPropertySnapshot current) : IDocumentPropertyStore
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads;
        internal bool Denied;
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token)
        { Reads++; Entered.TrySetResult(); await Release.Task.WaitAsync(token); return Denied ? null : current; }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new InvalidOperationException("No property mutation");
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("No database write");
    }
}
