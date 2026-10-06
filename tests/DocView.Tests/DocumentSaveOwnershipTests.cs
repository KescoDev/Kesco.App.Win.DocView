using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveOwnershipTests
{
    [Fact]
    public async Task StartupRestorationReadsNamespaceWithoutInventingAnOperationOrDispatch()
    {
        var persistence = new EmptyRemainders();
        await using var owner = new DocumentSaveRemainders(new NoJournal(), NullLogger<DocumentSaveRemainders>.Instance,
            persistence: persistence);
        await owner.RestoreAsync(CancellationToken.None);
        await owner.TransferForShutdownAsync(CancellationToken.None);
        Assert.Equal(1, persistence.Reads);
        Assert.Empty(owner.PendingOperationIds);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsActiveCommandBeforeDisposingPlatformOwner()
    {
        var interaction = new StandInteraction();
        var model = new DocumentSaveStandViewModel(interaction, NullLogger<DocumentSaveStandViewModel>.Instance);
        await model.InitializeCommand.ExecuteAsync();
        var save = model.SaveLocalCommand.ExecuteAsync();
        await interaction.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var duplicate = model.SaveLocalCommand.ExecuteAsync();
        var close = model.PrepareCloseAsync();
        Assert.True(await close.WaitAsync(TimeSpan.FromSeconds(2)));
        await Task.WhenAll(save, duplicate);
        Assert.Equal(1, interaction.Saves);
        Assert.Equal(new[] { "cancelled", "review", "dispose" }, interaction.Events);
        Assert.True(await model.PrepareCloseAsync());
        Assert.Equal(1, interaction.Disposals);
    }

    [Fact]
    public async Task RefusedDraftCloseKeepsOwnerAliveAndAllowsExplicitRetry()
    {
        var interaction = new StandInteraction { AllowClose = false };
        var model = new DocumentSaveStandViewModel(interaction, NullLogger<DocumentSaveStandViewModel>.Instance);
        await model.InitializeCommand.ExecuteAsync();
        Assert.False(await model.PrepareCloseAsync());
        Assert.Equal(0, interaction.Disposals);
        Assert.True(model.SaveLocalCommand.CanExecute(null));
        interaction.AllowClose = true;
        Assert.True(await model.PrepareCloseAsync());
        Assert.Equal(1, interaction.Disposals);
    }

    private sealed class StandInteraction : IDocumentSaveStandInteraction
    {
        public bool CanSaveFax => false;
        public bool IsAvailable => true;
        public event EventHandler? Changed { add { } remove { } }
        public bool AllowClose = true;
        public int Saves, Disposals;
        public List<string> Events = [];
        public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        public async Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token)
        {
            Saves++; Started.TrySetResult();
            try { await Task.Delay(Timeout.Infinite, token); return null; }
            finally { Events.Add("cancelled"); }
        }
        public Task<bool> OpenFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token)
        { Events.Add("review"); return Task.FromResult(new EditingHostDecision(AllowClose)); }
        public ValueTask DisposeAsync() { Disposals++; Events.Add("dispose"); return ValueTask.CompletedTask; }
    }

    private sealed class EmptyRemainders : IDocumentSaveRemainderPersistence
    {
        public int Reads;
        public Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token)
        { Reads++; return Task.FromResult(ImmutableArray<DocumentSaveRemainderPersistenceRecord>.Empty); }
        public Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => throw new NotSupportedException();
        public Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => throw new NotSupportedException();
        public Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token) => throw new NotSupportedException();
        public Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, DocumentSaveResult rejection, CancellationToken token) => throw new NotSupportedException();
        public Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class NoJournal : IDocumentSaveJournal
    {
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int limit, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => throw new NotSupportedException();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => throw new NotSupportedException();
    }
}
