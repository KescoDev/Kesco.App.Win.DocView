using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Exact view identity and immutable local selection at the portable Copy bridge.</summary>
public sealed class EditorArchiveCopyCaptureTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopySnapshotCannotTransferToAnotherViewOrRecaptureLaterSelection(bool selectedOnly)
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try
        {
            await Task.Factory.StartNew(async () =>
            {
                var data = new EditingFixture();
                await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
                await using var host = new DocumentEditingHostService(registry, new DiscardFixture(), NullLogger<DocumentEditingHostService>.Instance);
                await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
                await using var other = new DocumentEditorViewModel(await host.AcquireAsync(new(data.Origin, data.Image), default), NullLogger<DocumentEditorViewModel>.Instance);
                await ReadyAsync(editor); await ReadyAsync(other);
                var first = editor.Pages[0].Id; var second = editor.Pages[1].Id;
                editor.SetSelection([first]); other.SetSelection([first]);
                var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(data.Properties), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
                var baseline = (await access.ReadAsync(data.Origin, data.Image, default)).Access!;
                var snapshot = editor.CaptureArchiveCopy(selectedOnly);
                var capture = editor.CaptureArchiveSave(baseline, snapshot);
                Assert.Equal(snapshot.DraftId, capture.Source.DraftId); Assert.Equal(snapshot.Revision, capture.Source.GraphRevision);
                Assert.Equal(selectedOnly ? new[] { first } : [], capture.Selection.EditingPages);
                Assert.Equal(DocumentSaveIssue.Conflict, Assert.Throws<DocumentSaveOperationException>(() => other.CaptureArchiveSave(baseline, snapshot)).Issue);
                editor.SetSelection([second]);
                Assert.Equal(new[] { first }, snapshot.SelectedPageIds);
                Assert.Equal(DocumentSaveIssue.Conflict, Assert.Throws<DocumentSaveOperationException>(() => editor.CaptureArchiveSave(baseline, snapshot)).Issue);
                Assert.False(editor.IsDirty); Assert.Equal(0, data.RenderCalls); Assert.Single(data.Leases);
                Assert.True((await host.PrepareShutdownAsync(default)).Allowed);
            }, CancellationToken.None, TaskCreationOptions.None, scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }
    private static async Task ReadyAsync(DocumentEditorViewModel editor)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args) { if (editor.CanEdit) done.TrySetResult(); }
        editor.PropertyChanged += Changed;
        try { if (!editor.CanEdit) await done.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
        finally { editor.PropertyChanged -= Changed; }
    }
    private sealed class DiscardFixture : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }
}
