using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Exact target acceptance and cross-operation C1 admission for the connected stand workflow.</summary>
public sealed class DocumentImageWorkflowTests
{
    [Fact]
    public async Task SelectorLoadsOnlyOneBoundedPageAndSelectedDocumentImages()
    {
        var catalog = new Catalog(); await using var model = Target(catalog);
        await model.LoadCommand.ExecuteAsync();
        Assert.Equal(32, model.Documents.Count); Assert.Empty(model.Images); Assert.Equal(0, catalog.TargetReads);
        model.SelectedDocument = model.Documents[0]; await model.ReadDocumentCommand.ExecuteAsync();
        Assert.Equal(1, catalog.TargetReads); Assert.Equal(2, model.Images.Count);
        Assert.Throws<ArgumentException>(() => model.SelectedImage = catalog.Facts.Images[0] with { ImageId = 500 });
        await model.NextCommand.ExecuteAsync(); Assert.Equal(32, catalog.LastOffset);
        Assert.Single(model.Documents); Assert.Empty(model.Images); Assert.Null(model.SelectedDocument);
        Assert.False(model.NextCommand.CanExecute(null));
        await model.PreviousCommand.ExecuteAsync(); Assert.Equal(0, catalog.LastOffset);
        Assert.Throws<ArgumentException>(() => model.SelectedDocument = catalog.Facts.Properties with { DocumentId = 500 });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task SelectorRejectsChangedPropertyImageOrMainRevision(int field)
    {
        var catalog = new Catalog(); await using var model = Target(catalog);
        await model.LoadCommand.ExecuteAsync(); model.SelectedDocument = model.Documents[0];
        await model.ReadDocumentCommand.ExecuteAsync();
        catalog.Facts = field switch
        {
            0 => catalog.Facts with { Properties = catalog.Facts.Properties with { Values = catalog.Facts.Properties.Values with { Number = "changed" } } },
            1 => catalog.Facts with { Images = [catalog.Facts.Images[0] with { Bytes = 999 }, catalog.Facts.Images[1]] },
            _ => catalog.Facts with { MainImageId = 13 }
        };
        await model.AcceptCommand.ExecuteAsync(); Assert.Null(model.Accepted);
        Assert.Contains("изменилось", model.Status);
    }

    [Fact]
    public async Task SelectorCloseJoinsLateCancellationIgnoringReadWithoutPublishingAcceptance()
    {
        var catalog = new Catalog(); var model = Target(catalog);
        await model.LoadCommand.ExecuteAsync(); model.SelectedDocument = model.Documents[0];
        await model.ReadDocumentCommand.ExecuteAsync(); catalog.Hold = true;
        var accept = model.AcceptCommand.ExecuteAsync(); await catalog.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(model.LoadCommand.CanExecute(null));
        var close = model.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
        catalog.Release.TrySetResult(); await close.WaitAsync(TimeSpan.FromSeconds(3)); await accept;
        Assert.Null(model.Accepted); Assert.False(model.CanChoose);
    }

    [Fact]
    public async Task CancellationCallbackReentersTheSameInstalledTargetShutdownObservation()
    {
        var catalog = new Catalog(); var model = Target(catalog); Task? reentered = null;
        await model.LoadCommand.ExecuteAsync(); model.SelectedDocument = model.Documents[0]; await model.ReadDocumentCommand.ExecuteAsync();
        catalog.Hold = true; catalog.OnCancelled = () => reentered = model.DisposeAsync().AsTask();
        var accept = model.AcceptCommand.ExecuteAsync(); await catalog.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var outer = model.DisposeAsync().AsTask(); Assert.Same(outer, reentered); Assert.False(outer.IsCompleted);
        catalog.Release.TrySetResult(); await outer.WaitAsync(TimeSpan.FromSeconds(3)); await accept; Assert.Null(model.Accepted);
    }

    [Fact]
    public async Task AcceptedTargetHasFreshDetachedFactsAndCannotInjectAnImageId()
    {
        var catalog = new Catalog(); await using var model = Target(catalog);
        await model.LoadCommand.ExecuteAsync(); model.SelectedDocument = model.Documents[0];
        await model.ReadDocumentCommand.ExecuteAsync(); model.SelectedImage = model.Images[1];
        await model.AcceptCommand.ExecuteAsync();
        Assert.Equal(13, model.Accepted!.ImageId); Assert.Equal(2, catalog.TargetReads);
        model.Accepted.Validate(); Assert.Throws<ArgumentException>(() => (model.Accepted with { ImageId = 999 }).Validate());
    }

    [Fact]
    public async Task FaultyViewCannotOrphanTargetReadOrEraseFreshAcceptance()
    {
        var catalog = new Catalog(); await using var model = Target(catalog);
        model.PropertyChanged += (_, _) => throw new InvalidOperationException();
        await model.LoadCommand.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(3));
        model.SelectedDocument = model.Documents[0]; await model.ReadDocumentCommand.ExecuteAsync();
        await model.AcceptCommand.ExecuteAsync(); Assert.NotNull(model.Accepted); Assert.False(model.IsBusy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownDeletionIncludingFailedCleanupHoldsAllSaveVariantsUntilExactRecovery(bool cleanupFails)
    {
        var desktop = new Desktop { FailCleanup = cleanupFails }; await using var root = Root(desktop);
        await root.InitializeCommand.ExecuteAsync(); await root.DeleteImageCommand.ExecuteAsync();
        var original = root.LastDeletionResult; Assert.Same(desktop.DeletionObservation, original); Assert.False(original!.IsComplete);
        await AllWrites(root); Assert.Equal(0, desktop.Writes); Assert.Same(original, root.LastDeletionResult); Assert.Equal(1, desktop.Deletes);
        await root.ReopenCommand.ExecuteAsync(); Assert.Same(original, root.LastDeletionResult);
        desktop.FailCleanup = false; desktop.RecoveredDeletion = CompletedDeletion(original.OperationId, desktop.Facts);
        await root.RecoverDeletionCommand.ExecuteAsync(); Assert.Equal(original.OperationId, desktop.RecoveredId);
        Assert.True(root.LastDeletionResult!.IsComplete);
        await root.SaveAllCommand.ExecuteAsync(); Assert.Equal(1, desktop.Writes);
        desktop.RecoveredDeletion = original;
        await root.RecoverDeletionCommand.ExecuteAsync(); Assert.True(root.LastDeletionResult.IsComplete);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownSaveOrPendingRemainderBlocksDeletionBeforeAnyConfirmation(bool remainder)
    {
        var desktop = new Desktop { PendingRemainder = remainder }; await using var root = Root(desktop);
        await root.InitializeCommand.ExecuteAsync();
        if (!remainder) { desktop.NextSave = CompleteSave() with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.ServerReturned, Completed = 0 }; await root.SaveAllCommand.ExecuteAsync(); }
        var original = root.LastSaveResult;
        await root.DeleteImageCommand.ExecuteAsync(); Assert.Equal(0, desktop.Deletes); Assert.Null(root.LastDeletionResult); Assert.Same(original, root.LastSaveResult);
        if (remainder) { desktop.PendingRemainder = false; }
        else { desktop.NextSave = CompleteSave(original!.OperationId); await root.RecoverCommand.ExecuteAsync(); }
        await root.DeleteImageCommand.ExecuteAsync(); Assert.Equal(1, desktop.Deletes);
    }

    [Fact]
    public async Task CancelledDeletePreservesCompletedHistoryWithoutClaimingANewSuccess()
    {
        var desktop = new Desktop(); await using var root = Root(desktop);
        await root.InitializeCommand.ExecuteAsync(); desktop.NextDeletion = CompletedDeletion(Guid.NewGuid(), desktop.Facts);
        await root.DeleteImageCommand.ExecuteAsync(); var original = root.LastDeletionResult;
        desktop.CancelDelete = true; await root.DeleteImageCommand.ExecuteAsync();
        Assert.Same(original, root.LastDeletionResult); Assert.Contains("без новой", root.Status); Assert.Equal(2, desktop.Deletes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherDeletionCannotDisplaceOriginalDuringRecoveryIncludingCompletedHistory(bool completed)
    {
        var desktop = new Desktop(); await using var root = Root(desktop);
        if (completed) desktop.NextDeletion = CompletedDeletion(Guid.NewGuid(), desktop.Facts);
        await root.InitializeCommand.ExecuteAsync(); await root.DeleteImageCommand.ExecuteAsync(); var original = root.LastDeletionResult;
        desktop.RecoveredDeletion = original! with { OperationId = Guid.NewGuid() };
        await root.RecoverDeletionCommand.ExecuteAsync(); Assert.Same(original, root.LastDeletionResult);
        if (!completed) { await AllWrites(root); Assert.Equal(0, desktop.Writes); }
    }

    private static async Task AllWrites(DocumentSaveStandViewModel root)
    {
        foreach (var command in new[] { root.SaveLocalCommand, root.SaveFaxCommand, root.SavePartCommand, root.SaveRenditionCommand,
            root.SavePrintedFormCommand, root.SaveAllCommand, root.ReplaceImageCommand, root.DeleteImageCommand }) await command.ExecuteAsync();
    }
    private static DocumentSaveTargetViewModel Target(Catalog catalog) => new(catalog, (SimulatorDocumentContext)catalog.Facts.Origin, NullLogger<DocumentSaveTargetViewModel>.Instance);
    private static DocumentSaveStandViewModel Root(Desktop desktop) => new(desktop, NullLogger<DocumentSaveStandViewModel>.Instance);
    internal static DocumentMergeFacts Facts()
    {
        var now = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
        var properties = new DocumentPropertySnapshot(11, 1, new(1, "", "", null, false, ""), null, 1, 1, now, now,
            [new(1, 1, 0, 1, now, false)], [], false, true, 0, DocumentPropertyFields.All);
        var images = new[] { 12, 13 }.Select(id => new DocumentImageMetadata(id, 11, now, 1, now, 1, 0, now, 1, "PDF", 3, 128, null, "")).ToImmutableArray();
        return new(new SimulatorDocumentContext(Guid.NewGuid(), 1), properties, images, 12);
    }
    internal static DocumentImageDeletionResult CompletedDeletion(Guid operation, DocumentMergeFacts before)
    {
        var now = before.Properties.ModifiedAt.AddSeconds(1);
        var after = before with { Properties = before.Properties with { ModifiedAt = now, ModifiedBy = 1 }, Images = [before.Images[0]] };
        var receipt = new DocumentImageDeletionReceipt(operation, before, 13, after, now); receipt.Validate();
        return new(operation, DocumentSaveBackend.SimulatorArchive, DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, receipt);
    }
    private static DocumentSaveResult CompleteSave(Guid? operation = null) => new(operation ?? Guid.NewGuid(), DocumentSaveOutcome.Committed,
        DocumentSavePhase.Completed, new(11, 12), DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveIssue.None, [])
    { Backend = DocumentSaveBackend.SimulatorArchive };

    private sealed class Catalog : IDocumentSaveTargetCatalog
    {
        internal DocumentMergeFacts Facts = DocumentImageWorkflowTests.Facts(); internal int TargetReads, LastOffset; internal bool Hold; internal Action? OnCancelled;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DocumentSaveTargetPage> ReadPageAsync(DocumentReadContext origin, int offset, CancellationToken token)
        {
            LastOffset = offset;
            var rows = offset == 0 ? Enumerable.Range(0, 32).Select(index => Facts.Properties with { DocumentId = 11 + index }).ToImmutableArray() : [Facts.Properties with { DocumentId = 43 }];
            return Task.FromResult(new DocumentSaveTargetPage(rows, offset, offset == 0));
        }
        public async Task<DocumentMergeFacts?> ReadTargetAsync(DocumentReadContext origin, int documentId, CancellationToken token)
        { TargetReads++; if (Hold) { using var callback = token.Register(() => OnCancelled?.Invoke()); Entered.TrySetResult(); await Release.Task; } return Facts; }
    }
    private sealed class Desktop : IDocumentSaveStandInteraction
    {
        internal readonly DocumentMergeFacts Facts = DocumentImageWorkflowTests.Facts(); internal int Writes, Deletes; internal bool FailCleanup, PendingRemainder, CancelDelete;
        internal DocumentSaveResult NextSave = CompleteSave(); internal DocumentImageDeletionResult? NextDeletion, RecoveredDeletion; internal Guid RecoveredId;
        public DocumentSaveTargetSelection? SelectedTarget => new(Facts, 13);
        public bool CanSaveAll => true; public bool CanReplaceImage => true; public bool CanSaveFax => true; public bool CanSavePart => true;
        public bool HasPendingRemainder => PendingRemainder; public bool IsAvailable => true;
        public DocumentSaveResult? SaveObservation { get; private set; }
        public DocumentImageDeletionResult? DeletionObservation { get; private set; }
        public event EventHandler? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        private Task<DocumentSaveResult?> Write() { Writes++; SaveObservation = NextSave; return Task.FromResult<DocumentSaveResult?>(NextSave); }
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) => Write();
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) => Write();
        public Task<DocumentSaveResult?> SavePartAsync(CancellationToken token) => Write();
        public Task<DocumentSaveResult?> SaveAllAsync(bool replace, CancellationToken token) => Write();
        public Task<DocumentSaveResult?> SaveSelectedRenditionAsync(bool printed, CancellationToken token) => Write();
        public Task<bool> OpenFaxAsync(CancellationToken token) => Task.FromResult(false);
        public Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token) { SaveObservation = NextSave; return Task.FromResult<DocumentSaveResult?>(NextSave); }
        public Task<DocumentImageDeletionResult?> DeleteTargetAsync(CancellationToken token)
        {
            Deletes++; if (CancelDelete) return Task.FromResult<DocumentImageDeletionResult?>(null);
            DeletionObservation = NextDeletion ?? new(Guid.NewGuid(), DocumentSaveBackend.SimulatorArchive, DocumentImageDeletionOutcome.OutcomeUnknown, DocumentSaveIssue.DependencyFailed);
            if (FailCleanup) throw new IOException(); return Task.FromResult<DocumentImageDeletionResult?>(DeletionObservation);
        }
        public Task<DocumentImageDeletionResult?> RecoverDeletionAsync(DocumentImageDeletionResult original, CancellationToken token)
        { RecoveredId = original.OperationId; DeletionObservation = RecoveredDeletion ?? original; return Task.FromResult<DocumentImageDeletionResult?>(DeletionObservation); }
        public Task<bool> ReopenAsync(CancellationToken token) => Task.FromResult(true);
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(true));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
