using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentRenditionLocalSourceTests
{
    [Theory]
    [InlineData("before")]
    [InlineData("review")]
    [InlineData("last-check")]
    public async Task ChangedLocalCallerCannotSubmitItsOldImportOrRecaptureLatestState(string when)
    {
        await using var ports = new Ports(); await using var model = ports.Model();
        if (when == "before") ports.Current = false;
        if (when == "review") ports.DuringReview = () => ports.Current = false;
        if (when == "last-check") ports.OnAdmission = count => { if (count == 2) ports.Current = false; };
        await model.SaveCommand.ExecuteAsync();
        Assert.Null(model.Result); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches);
        Assert.Equal(DocumentSaveDialogState.Editing, model.State); Assert.Contains("Редакция изображения изменилась", model.Status);
        Assert.Equal(ports.Request.Source, model.Captured.Source); Assert.Equal(ports.Request.Selection, model.Captured.Selection);
        Assert.Equal(0, ports.Registration.Disposals);
        await model.DisposeAsync(); Assert.Equal(1, ports.Registration.Disposals);
    }

    [Fact]
    public async Task CapturedExistingDocumentAndSourceStayFixedWhenAnotherDocumentIsSelectedDuringReview()
    {
        await using var ports = new Ports(); int currentSelection = 11;
        ports.DuringReview = () => currentSelection = 99;
        await using var model = ports.Model(); await model.SaveCommand.ExecuteAsync();
        Assert.Equal(99, currentSelection); Assert.Equal(1, ports.Dispatches);
        Assert.Equal(11, ports.Dispatched!.Intent.DocumentId); Assert.Equal(DocumentSaveMode.NewImage, ports.Dispatched.Intent.Mode);
        Assert.Null(ports.Dispatched.Intent.ImageId); Assert.Null(ports.Dispatched.Intent.PrintedFormId);
        Assert.Same(ports.Request.DestinationBaseline, ports.Dispatched.DestinationBaseline);
        Assert.Same(ports.Request.Source, ports.Dispatched.Source); Assert.Equal(ports.Request.Selection, ports.Dispatched.Selection);
        Assert.Equal(1, ports.Registration.Disposals);
    }

    [Fact]
    public async Task CancelWhileReviewIsPendingDrainsWithoutDispatchAndDisposesOnlyItsRegistration()
    {
        await using var ports = new Ports { HoldReview = true }; var model = ports.Model();
        var saving = model.SaveCommand.ExecuteAsync(); await ports.EnteredReview.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await model.DisposeAsync(); await saving;
        Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches); Assert.Equal(1, ports.Registration.Disposals);
        Assert.True(ports.Current); Assert.Equal(ports.Request.Source, model.Captured.Source);
        await model.DisposeAsync(); Assert.Equal(1, ports.Registration.Disposals);
    }

    [Fact]
    public async Task LaterCallerEditsCannotRetargetAnAlreadySubmittedSnapshotAndUnknownCannotBeResent()
    {
        await using var ports = new Ports { LoseDispatchResponse = true };
        ports.OnPreparation = () => ports.Current = false;
        await using var model = ports.Model(); await model.SaveCommand.ExecuteAsync();
        Assert.False(ports.Current); Assert.Equal(1, ports.Preparations); Assert.Equal(1, ports.Dispatches);
        Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, model.Result!.Outcome);
        Assert.Equal(DocumentSaveDialogState.ReconciliationRequired, model.State);
        Assert.Same(ports.Request.Source, ports.Dispatched!.Source); Assert.Equal(ports.Request.Selection, ports.Dispatched.Selection);
        Assert.Equal(0, ports.Releases); Assert.Equal(1, ports.Registration.Disposals);
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, ports.Dispatches);
    }

    private sealed class Registration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; } = new(Guid.NewGuid());
        internal int Disposals;
        public void Dispose() => Disposals++;
    }
    // In-memory ports expose the immutable request; no file/SQL/native RPC is performed by these unit tests.
    private sealed class Ports : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveJournal,
        IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps, IDocumentRenditionSaveInteraction, IAsyncDisposable
    {
        internal readonly Registration Registration = new();
        internal readonly DocumentSaveRequest Request;
        internal readonly DocumentSaveCoordinator Saves;
        internal readonly TaskCompletionSource EnteredReview = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Current = true, HoldReview, LoseDispatchResponse;
        internal Action? DuringReview, OnPreparation;
        internal Action<int>? OnAdmission;
        internal int Admissions, Preparations, Dispatches, Releases;
        internal DocumentSaveRequest? Dispatched;
        private DocumentSaveJournalEntry? entry;
        private readonly DocumentSaveArtifact artifact = new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 128, new string('A', 64));
        internal Ports()
        {
            DateTime now = new(2026, 10, 25, 0, 0, 0, DateTimeKind.Utc);
            var baseline = new DocumentPropertySnapshot(11, 1, new(1, "", "", null, false, ""), null, 1, 1, now, now,
                [new(1, 1, 0, 1, now, false)], [], false, false, 0, DocumentPropertyFields.All);
            Request = new(Guid.NewGuid(), 1, new WorkDocumentContext(new(1)), baseline, new LocalDocumentSaveSource(Registration.Selection),
                new(DocumentSaveMode.NewImage, 1, 11, null, null, false, null, new(baseline.Values, false, true, [1])),
                new(EditingOutputFormat.Pdf, [], []), [], null, []);
            Saves = new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        }
        internal DocumentRenditionSaveViewModel Model() => new(Request, DocumentSaveBackend.NativeArchive, this, Saves, this,
            NullLogger<DocumentRenditionSaveViewModel>.Instance, Registration) { IsLocalSourceCurrent = () => Current };
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        { OnAdmission?.Invoke(++Admissions); return Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.NativeArchive)); }
        public async Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token)
        { EnteredReview.TrySetResult(); if (HoldReview) await Task.Delay(Timeout.Infinite, token); await Task.Yield(); DuringReview?.Invoke(); return true; }
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Exact initial import cannot be replaced.");
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token)
        { Preparations++; OnPreparation?.Invoke(); return Task.FromResult(artifact); }
        public Task ReleaseAsync(Guid operationId, CancellationToken token) { Releases++; return Task.CompletedTask; }
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact value, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, value));
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(entry);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult(entry is null ? ImmutableArray<DocumentSaveJournalEntry>.Empty : [entry]);
        public Task WriteAsync(DocumentSaveJournalEntry value, long? expectedRevision, CancellationToken token)
        { Assert.Equal(entry?.Revision, expectedRevision); DocumentSaveJournalRules.ValidateTransition(entry, value); entry = value; return Task.CompletedTask; }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatches++; Dispatched = request; if (LoseDispatchResponse) throw new IOException("Injected lost reply."); return Task.FromResult(new DocumentSaveDispatchResult(null, true)); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) => throw new InvalidOperationException();
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => throw new InvalidOperationException();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new InvalidOperationException();
        public ValueTask DisposeAsync() => Saves.DisposeAsync();
    }
}
