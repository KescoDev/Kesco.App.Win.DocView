using System.Collections.Immutable;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.DocumentOutput;

public sealed class ImageOutputMetadataPreparationTests
{
    [Fact]
    public Task PendingMetadataPreventsCaptureDestinationSealAndSaveThenUsesHydratedRevision() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        Assert.Null(fixture.Editor.Frame); Assert.Null(fixture.Editor.ActiveAnnotations);
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
        Assert.False(fixture.Model.CanEdit); Assert.False(fixture.Model.IsSealed);
        fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(1, fixture.Reader.Calls); Assert.Equal(1, fixture.Workspace.Preparations); Assert.Equal(1, fixture.Workspace.Seals); Assert.Equal(1, fixture.Workspace.Saves);
        var captured = Assert.Single(fixture.Workspace.Capture!.Items);
        Assert.Equal(1, captured.CapturedFacts.EditingRevision); Assert.Equal(1, captured.Editing!.Revision);
        Assert.NotNull(captured.Editing.Annotations); Assert.Single(captured.Editing.Annotations!);
        Assert.Null(fixture.Editor.Frame); // A hidden/no-viewport editor can release; frame readiness is not metadata authority.
        Assert.Null(fixture.Model.MetadataPreparationFailure);
    });

    [Fact]
    public Task CancellingLastPreparationWaiterDrainsReadAndNeverDispatches() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Model.Cancel(); await send;
        Assert.True(fixture.Reader.Cancelled); Assert.Equal(0, fixture.Reader.Active);
        Assert.Equal(EditorMetadataPreparationStatus.Cancelled, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
        Assert.False(fixture.Model.IsSealed);
    });

    [Fact]
    public Task ReaderFailureIsTypedAndCannotReachRelease() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); fixture.Reader.Fail = true;
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Failed, fixture.Model.MetadataPreparationFailure);
        Assert.DoesNotContain("Права", fixture.Model.Status);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task ActivePageChangeDuringMetadataCannotRetargetTheCapture() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = fixture.Editor.Pages[1].Id; fixture.Editor.SetSelection([second], second);
        fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(second, fixture.Editor.ActivePage!.Id);
        Assert.Equal(EditorMetadataPreparationStatus.Changed, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task ActualSourceRevocationDuringMetadataNeverCapturesOrDispatches() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Current = false; fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Unavailable, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task OwnerClosingDuringMetadataNeverCapturesOrDispatches() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await fixture.Owner.DisposeAsync(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Unavailable, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task UserOutputChoiceChangeDuringPreparationDoesNotSilentlyRetargetCapture() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        var send = fixture.Model.ExecuteAsync(); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Model.Items[0].Name = "changed while preparing";
        fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Changed, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task LaterImagePageChangeWhileFirstImageWaitsCannotBecomeANewBaseline() => Serialized(async () =>
    {
        await using var fixture = await PairFixture.OpenAsync(dirtySecond: false);
        var send = fixture.Model.ExecuteAsync(); await fixture.Readers[0].Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var secondEditor = fixture.Model.Items[1].Editor!; var changedPage = secondEditor.Pages[1].Id;
        secondEditor.SetSelection([changedPage], changedPage);
        fixture.Readers[0].Release.TrySetResult(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Changed, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Readers[1].Calls); Assert.Null(fixture.Workspace.Capture);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task LaterAlreadyDirtyImageGraphChangeWhileFirstWaitsCannotBecomeANewBaseline() => Serialized(async () =>
    {
        await using var fixture = await PairFixture.OpenAsync(dirtySecond: true);
        var secondEditor = fixture.Model.Items[1].Editor!; long originalRevision = secondEditor.State!.Graph.Revision;
        Assert.True(secondEditor.IsDirty); Assert.True(secondEditor.State.Graph.CanUndo);
        var send = fixture.Model.ExecuteAsync(); await fixture.Readers[0].Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await fixture.Owners[1].ExecuteAsync(new RotateEditingPages([secondEditor.Pages[0].Id], 1), default);
        await Until(secondEditor, () => secondEditor.State?.Graph.Revision == originalRevision + 1 && secondEditor.CanEdit);
        Assert.True(secondEditor.IsDirty); Assert.True(secondEditor.State!.Graph.CanUndo);
        fixture.Readers[0].Release.TrySetResult(); await send;
        Assert.Equal(EditorMetadataPreparationStatus.Changed, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Readers[1].Calls); Assert.Null(fixture.Workspace.Capture);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task TwoWaitersShareOneReadAndOneCancellationCannotCancelTheOther() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); using var firstLifetime = new CancellationTokenSource();
        var first = fixture.Editor.EnsureActiveMetadataReadyAsync(firstLifetime.Token);
        await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = fixture.Editor.EnsureActiveMetadataReadyAsync(default);
        firstLifetime.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(fixture.Reader.Cancelled); Assert.Equal(1, fixture.Reader.Calls); Assert.Equal(1, fixture.Reader.Active);
        fixture.Reader.Release.TrySetResult(); var ready = await second;
        Assert.True(ready.IsReady); Assert.Equal(1, ready.Revision); Assert.True(fixture.Editor.IsMetadataPreparationCurrent(ready));
        var cached = await fixture.Editor.EnsureActiveMetadataReadyAsync(default);
        Assert.True(cached.IsReady); Assert.Null(cached.ReadOutcome); Assert.Equal(1, fixture.Reader.Calls);
    });

    [Fact]
    public Task JoiningExplicitInspectionFailureDoesNotStartASecondRead() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync(); fixture.Reader.Fail = true;
        var inspection = fixture.Editor.InspectAnnotationsCommand.ExecuteAsync();
        await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var send = fixture.Model.ExecuteAsync(); fixture.Reader.Release.TrySetResult();
        await Task.WhenAll(inspection, send);
        Assert.Equal(1, fixture.Reader.Calls); Assert.Equal(EditorMetadataPreparationStatus.Failed, fixture.Model.MetadataPreparationFailure);
        Assert.Equal(0, fixture.Workspace.Preparations); Assert.Equal(0, fixture.Workspace.Seals); Assert.Equal(0, fixture.Workspace.Saves);
    });

    [Fact]
    public Task TrueUserGraphChangeIsNotMistakenForThePreparationsOwnHydration() => Serialized(async () =>
    {
        var data = new EditingFixture(); var lease = new EditingFixture.Lease(); var reader = new MetadataReader();
        await using var owner = await OutputEditingOwner.OpenAsync(lease, null, Guid.NewGuid(), () => true, data, data, reader, reader,
            NullLogger<DocumentEditingSession>.Instance, default);
        var changedOwner = new ChangeAfterReadOwner(owner);
        var editor = new DocumentEditorViewModel(new BorrowedLifetime(changedOwner), NullLogger<DocumentEditorViewModel>.Instance);
        await Until(editor, () => editor.CanEdit);
        var preparing = editor.EnsureActiveMetadataReadyAsync(default);
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); reader.Release.TrySetResult();
        var result = await preparing;
        Assert.Equal(EditorMetadataPreparationStatus.Changed, result.Status); Assert.False(result.IsReady);
        await Until(editor, () => editor.IsDirty);
        Assert.True(editor.IsDirty); Assert.Equal(1, reader.Calls);
        await editor.DisposeAsync(); await owner.DisposeAsync(); await lease.DisposeAsync();
    });

    [Fact]
    public Task ViewportDetachDoesNotCancelJoinedReleasePreparation() => Serialized(async () =>
    {
        await using var fixture = await Fixture.OpenAsync();
        await using var viewport = new EditorViewportLoadCoordinator(fixture.Editor, NullLogger<EditorViewportLoadCoordinator>.Instance);
        viewport.SetViewport(600, 800, []); await fixture.Reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var send = fixture.Model.ExecuteAsync();
        await viewport.DisposeAsync();
        Assert.False(fixture.Reader.Cancelled); Assert.Equal(1, fixture.Reader.Active); Assert.Equal(1, fixture.Reader.Calls);
        Assert.Equal(0, fixture.Workspace.Preparations);
        fixture.Reader.Release.TrySetResult(); await send;
        Assert.Equal(1, fixture.Workspace.Saves); Assert.Equal(1, fixture.Workspace.Capture!.Items[0].CapturedFacts.EditingRevision);
    });

    [Fact]
    public Task CloseDrainsOwnedReadBeforeReleasingBorrowedView() => Serialized(async () =>
    {
        var data = new EditingFixture(); var lease = new EditingFixture.Lease(); var reader = new MetadataReader();
        await using var owner = await OutputEditingOwner.OpenAsync(lease, null, Guid.NewGuid(), () => true, data, data, reader, reader,
            NullLogger<DocumentEditingSession>.Instance, default);
        var lifetime = new TrackingLifetime(owner, reader);
        var editor = new DocumentEditorViewModel(lifetime, NullLogger<DocumentEditorViewModel>.Instance);
        await Until(editor, () => editor.CanEdit);
        var pending = editor.EnsureActiveMetadataReadyAsync(default); await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await editor.DisposeAsync(); await pending;
        Assert.True(reader.Cancelled); Assert.Equal(0, reader.Active); Assert.True(lifetime.ReleasedAfterReadEnded);
        await owner.DisposeAsync(); await lease.DisposeAsync();
    });

    private static async Task Serialized(Func<Task> action)
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try { await Task.Factory.StartNew(action, default, TaskCreationOptions.None, scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(15)); }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }
    private static async Task Until(INotifyPropertyChanged source, Func<bool> ready)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args) { if (ready()) completion.TrySetResult(); }
        source.PropertyChanged += Changed;
        try { if (!ready()) await completion.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { source.PropertyChanged -= Changed; }
    }
    private sealed class MetadataReader : IEditingArtifactAnnotationReader, IEditingAnnotationAuthorReader
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Calls, Active; internal bool Cancelled, Fail;
        public async Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token)
        {
            Interlocked.Increment(ref Calls); Interlocked.Increment(ref Active); Entered.TrySetResult();
            try { await Release.Task.WaitAsync(token); if (Fail) throw new InvalidDataException("synthetic metadata failure"); return new([]); }
            catch (OperationCanceledException) { Cancelled = true; throw; }
            finally { Interlocked.Decrement(ref Active); }
        }
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => throw new InvalidOperationException("Metadata read must not query an author.");
    }
    private sealed class Fixture : IAsyncDisposable
    {
        internal readonly EditingFixture Data = new(); internal readonly EditingFixture.Lease Lease = new();
        internal readonly MetadataReader Reader = new(); internal bool Current = true;
        internal OutputEditingOwner Owner = null!; internal Workspace Workspace = null!; internal ImageOutputViewModel Model = null!;
        internal DocumentEditorViewModel Editor => Model.Items[0].Editor!;
        internal static async Task<Fixture> OpenAsync()
        {
            var fixture = new Fixture(); var registration = Guid.NewGuid();
            fixture.Owner = await OutputEditingOwner.OpenAsync(fixture.Lease, null, registration, () => fixture.Current,
                fixture.Data, fixture.Data, fixture.Reader, fixture.Reader, NullLogger<DocumentEditingSession>.Instance, default);
            var graph = (await fixture.Owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(registration, OutputLocalProvenance.FreeFile), Guid.NewGuid(), graph.Revision,
                true, new(true, true, false), new(true, true, false));
            var item = new ImageOutputWorkspaceItem(new(facts, true, new("synthetic", null, true, "synthetic", true, 0, "pdf"),
                OutputContentKind.Paged, graph, [new(fixture.Lease.Id, 2)], OutputPageChoice.All, []), fixture.Owner, "synthetic", "");
            fixture.Workspace = new Workspace([item]);
            fixture.Model = new ImageOutputViewModel(OutputTransport.Download, fixture.Workspace, NullLoggerFactory.Instance)
            { Directory = "opaque unit-test destination", Reason = "unit metadata preparation" };
            await fixture.Model.InitializeAsync(); await Until(fixture.Editor, () => fixture.Editor.CanEdit);
            return fixture;
        }
        public async ValueTask DisposeAsync()
        { Model.Cancel(); await Model.DisposeAsync(); await Owner.DisposeAsync(); await Lease.DisposeAsync(); }
    }
    /// <summary>Unit-only release observation port; no native/SQL/filesystem success is substituted.</summary>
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
    private sealed class PairFixture : IAsyncDisposable
    {
        internal readonly EditingFixture.Lease[] Leases = [new(), new()];
        internal readonly MetadataReader[] Readers = [new(), new()];
        internal readonly List<OutputEditingOwner> Owners = [];
        internal Workspace Workspace = null!; internal ImageOutputViewModel Model = null!;
        internal static async Task<PairFixture> OpenAsync(bool dirtySecond)
        {
            var fixture = new PairFixture(); var items = new List<ImageOutputWorkspaceItem>();
            // An unintended later-row read must complete and fail assertions, rather than hang the regression test.
            fixture.Readers[1].Release.TrySetResult();
            for (int index = 0; index < 2; index++)
            {
                var data = new EditingFixture(); var registration = Guid.NewGuid(); var lease = fixture.Leases[index]; var reader = fixture.Readers[index];
                var owner = await OutputEditingOwner.OpenAsync(lease, null, registration, () => true, data, data, reader, reader,
                    NullLogger<DocumentEditingSession>.Instance, default); fixture.Owners.Add(owner);
                var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
                if (index == 1 && dirtySecond)
                {
                    await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default);
                    graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
                }
                var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(registration, OutputLocalProvenance.FreeFile), Guid.NewGuid(), graph.Revision,
                    true, new(true, true, false), new(true, true, false));
                string name = index == 0 ? "synthetic-a" : "synthetic-b";
                items.Add(new(new(facts, true, new(name, null, true, name, true, 0, "pdf"), OutputContentKind.Paged,
                    graph, [new(lease.Id, 2)], OutputPageChoice.All, []), owner, name, ""));
            }
            fixture.Workspace = new(items); fixture.Model = new(OutputTransport.Download, fixture.Workspace, NullLoggerFactory.Instance)
            { Directory = "opaque unit-test destination", Reason = "unit two-row original guards" };
            await fixture.Model.InitializeAsync();
            foreach (var row in fixture.Model.Items) await Until(row.Editor!, () => row.Editor!.CanEdit);
            return fixture;
        }
        public async ValueTask DisposeAsync()
        { Model.Cancel(); await Model.DisposeAsync(); foreach (var owner in Owners) await owner.DisposeAsync(); foreach (var lease in Leases) await lease.DisposeAsync(); }
    }
    private sealed class TrackingLifetime(OutputEditingOwner owner, MetadataReader reader) : IEditorViewLifetime
    {
        private readonly OutputEditorViewLifetime inner = new(owner);
        internal bool ReleasedAfterReadEnded;
        public IDocumentEditingDraftOwner DraftOwner => inner.DraftOwner;
        public DocumentEditingSubscription Subscription => inner.Subscription;
        public DocumentEditingOwnerKey? ArchiveKey => null; public AcquiredFaxDocumentSaveSource? Acquisition => null;
        public bool IsReleased => inner.IsReleased;
        public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token) => inner.PrepareLeaveAsync(reason, token);
        public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => inner.PrepareSignatureAsync(token);
        public async ValueTask DisposeAsync() { ReleasedAfterReadEnded = reader.Active == 0; await inner.DisposeAsync(); }
    }
    private sealed class ChangeAfterReadOwner(OutputEditingOwner actual) : IDocumentEditingDraftOwner
    {
        public Guid DraftId => actual.DraftId; public CancellationToken Lifetime => actual.Lifetime;
        public DocumentEditingSubscription Subscribe() => actual.Subscribe();
        public async Task<EditingRequestResult> ExecuteAsync(EditingRequest request, CancellationToken token)
        {
            var result = await actual.ExecuteAsync(request, token);
            if (request is ReadEditingAnnotations read && result.Outcome == EditingRequestOutcome.Unchanged)
                await actual.ExecuteAsync(new RotateEditingPages([read.Page], 1), token);
            return result;
        }
    }
    private sealed class BorrowedLifetime(IDocumentEditingDraftOwner owner) : IEditorViewLifetime
    {
        public IDocumentEditingDraftOwner DraftOwner => owner;
        public DocumentEditingSubscription Subscription { get; } = owner.Subscribe();
        public DocumentEditingOwnerKey? ArchiveKey => null; public AcquiredFaxDocumentSaveSource? Acquisition => null;
        public bool IsReleased { get; private set; }
        public Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token) => Task.FromResult(new EditingHostDecision(true));
        public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(false));
        public ValueTask DisposeAsync() { IsReleased = true; return ValueTask.CompletedTask; }
    }
}
