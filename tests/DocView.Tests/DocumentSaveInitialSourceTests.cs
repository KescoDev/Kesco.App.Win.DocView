using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveInitialSourceTests
{
    [Fact]
    public async Task InitialPdfIsAvailableBeforeInitializationCannotBeRepickedAndOnlyRegistrationIsDisposed()
    {
        await using var ports = new Ports(); var model = ports.Model(initial: true);
        Assert.True(model.HasSource); Assert.Equal(EditingOutputFormat.Pdf, model.Format);
        await model.LoadDefaultsCommand.ExecuteAsync(); Assert.False(model.PickSourceCommand.CanExecute(null));
        await model.PickSourceCommand.ExecuteAsync(); Assert.Equal(0, ports.Picks);
        await model.DisposeAsync(); await model.DisposeAsync();
        Assert.Equal(1, ports.Registration.Disposals); Assert.Equal(0, ports.Admissions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StaleInitialRevisionBeforeOrDuringAsyncReviewCannotSubmitOrReplaceCapturedSource(bool changeDuringReview)
    {
        await using var ports = new Ports(); await using var model = ports.Model(initial: true);
        await ports.ReadyAsync(model);
        if (changeDuringReview) ports.OnNextFacts = async () => { await Task.Yield(); ports.Current = false; };
        else ports.Current = false;
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(0, ports.Admissions); Assert.Null(ports.Submitted);
        Assert.Null(model.Result); Assert.Equal(DocumentSaveDialogState.Editing, model.State);
        Assert.Contains("Редакция изображения изменилась", model.Status);
        Assert.True(model.HasSource); Assert.Equal(0, ports.Registration.Disposals); Assert.Equal(0, ports.Picks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CurrentInitialOrOrdinaryPickedPdfSubmitsExactRegistrationAndSuggestedFormat(bool initial)
    {
        await using var ports = new Ports(); await using var model = ports.Model(initial);
        await ports.ReadyAsync(model);
        if (!initial) { Assert.True(model.PickSourceCommand.CanExecute(null)); await model.PickSourceCommand.ExecuteAsync(); }
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(1, ports.Admissions); Assert.NotNull(ports.Submitted);
        Assert.Equal(ports.Registration.Selection, Assert.IsType<LocalDocumentSaveSource>(ports.Submitted.Source).Selection);
        Assert.Equal(EditingOutputFormat.Pdf, ports.Submitted.Selection.Format);
        Assert.Equal(initial ? 0 : 1, ports.Picks); Assert.Equal(1, ports.Registration.Disposals);
        Assert.False(model.HasSource);
    }

    [Fact]
    public async Task InitialSourceValidationRejectsGuardWithoutSourceAndCaptureOnlyMix()
    {
        await using var ports = new Ports();
        Assert.Throws<ArgumentException>(() => (ports.Services() with { IsInitialSourceCurrent = () => true }).Validate(DocumentSaveBackend.NativeArchive));
        Assert.Throws<ArgumentException>(() => (ports.Services() with
        {
            InitialSource = new(ports.Registration, EditingOutputFormat.Pdf),
            CaptureSource = new(Guid.NewGuid(), new(ports.Registration.Selection), EditingOutputFormat.Pdf)
        }).Validate(DocumentSaveBackend.NativeArchive));
        Assert.Equal(0, ports.Registration.Disposals);
    }

    private sealed class Registration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; } = new(Guid.NewGuid());
        internal int Disposals;
        public void Dispose() => Disposals++;
    }
    // Admission deliberately refuses before effects; tests inspect the actual immutable coordinator request.
    private sealed class Ports : IDocumentCreationTypeReader, IDocumentCreationFactsReader, IDocumentSaveInteraction,
        IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveJournal,
        IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps, IAsyncDisposable
    {
        internal readonly Registration Registration = new();
        internal bool Current = true;
        internal int Picks, Admissions;
        internal Func<Task>? OnNextFacts;
        internal DocumentSaveRequest? Submitted;
        private readonly DocumentSaveCoordinator coordinator;
        internal Ports() => coordinator = new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        internal DocumentSaveDialogServices Services() => new(new(this, NullLogger<DocumentCreationTypeService>.Instance));
        internal DocumentSaveViewModel Model(bool initial)
        {
            var services = initial ? Services() with { InitialSource = new(Registration, EditingOutputFormat.Pdf), IsInitialSourceCurrent = () => Current } : Services();
            return new(new(this, NullLogger<DocumentCreationReviewService>.Instance), coordinator, this, 1, 1,
                new WorkDocumentContext(new(1)), DocumentSaveBackend.NativeArchive,
                new(new(10, "", "", new(2026, 1, 1), false, ""), false, true, [1, 2]), services, NullLogger<DocumentSaveViewModel>.Instance);
        }
        internal async Task ReadyAsync(DocumentSaveViewModel model)
        { await model.LoadDefaultsCommand.ExecuteAsync(); await model.ReviewRequisitesCommand.ExecuteAsync(); Assert.True(model.RequisitesAccepted, model.Status); }
        public Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token) => Task.FromResult<DocumentCreationTypeOptions?>(new(10, false, false, false));
        public async Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token)
        { if (OnNextFacts is { } action) { OnNextFacts = null; await action(); } return new(10, false, true, false); }
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) { Picks++; return Task.FromResult<DocumentSavePickedSource?>(new(Registration, EditingOutputFormat.Pdf)); }
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        { Admissions++; Submitted = request; return Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.CapabilityUnavailable, false, false, [], DocumentSaveBackend.NativeArchive)); }
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult<DocumentSaveJournalEntry?>(null);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => throw new InvalidOperationException();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => throw new InvalidOperationException("No writes allowed.");
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => throw new InvalidOperationException("No file effects allowed.");
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => throw new InvalidOperationException();
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) => throw new InvalidOperationException();
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) => throw new InvalidOperationException("No dispatch allowed.");
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) => throw new InvalidOperationException();
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => throw new InvalidOperationException();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new InvalidOperationException();
        public ValueTask DisposeAsync() => coordinator.DisposeAsync();
    }
}
