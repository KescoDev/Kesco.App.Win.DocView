using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>Visible-only B11 reads, latest-input ownership and deterministic drainage without WPF or timers.</summary>
public sealed class DocumentLazyPanelTests
{
    [Fact]
    public async Task CollapsedSignaturePanelDoesNotReadAndPageZoomDoNotReloadSignatures()
    {
        var content = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(content.Catalog);
        await using var f = new DocumentActionViewModelTests.Fixture(); int created = 0;
        await using var panel = new DocumentSignaturePanelViewModel(preview, () => 1, (scope, employee) =>
        { created++; f.SignatureStore.Current = f.SignatureStore.Current with { Scope = scope }; return f.Signatures(); }, NullLogger<DocumentSignaturePanelViewModel>.Instance);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        Assert.Null(panel.Active); Assert.Equal(0, created); Assert.Equal(0, f.SignatureStore.Reads);
        panel.SetVisible(true); Assert.NotNull(panel.Active); Assert.Equal(DocumentSignatureEditorState.Viewing, panel.Active.State);
        Assert.Equal(1, created); int reads = f.SignatureStore.Reads;
        await preview.ChangePageAsync(1); await preview.ZoomAsync(1); preview.CaptureScroll(new(0.5, 0.5));
        Assert.Equal(reads, f.SignatureStore.Reads); Assert.Equal(1, created); Assert.Equal(10, panel.Active.Scope.ImageId);
        await panel.DisposeAsync(); Assert.Null(panel.Active);
    }
    [Fact]
    public async Task ChangingImageRevokesOldCommandScopeAndInstallsExactNewImage()
    {
        var content = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(content.Catalog);
        await using var f = new DocumentActionViewModelTests.Fixture(); var owners = new List<DocumentSignaturesViewModel>();
        await using var panel = new DocumentSignaturePanelViewModel(preview, () => 1, (scope, employee) =>
        { f.SignatureStore.Current = f.SignatureStore.Current with { Scope = scope }; var owner = f.Signatures(); owners.Add(owner); return owner; }, NullLogger<DocumentSignaturePanelViewModel>.Instance);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details()); panel.SetVisible(true); var old = panel.Active!;
        var replacement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        panel.PropertyChanged += (_, _) => { if (panel.Active?.Scope.ImageId == 11) replacement.TrySetResult(); };
        await preview.SelectVariantAsync(DocumentViewerContentTests.Image(11).Key);
        Assert.False(old.AddCommand.CanExecute(DocumentSignatureKind.Primary));
        // Viewer selection and lazy signature ownership use independent queues: await the observable new owner,
        // whose publication guarantees the previous owner's accepted commands have drained, without polling/sleeps.
        await replacement.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(DocumentSignatureEditorState.Closed, old.State);
        Assert.NotNull(panel.Active); Assert.Equal(11, panel.Active.Scope.ImageId); Assert.NotSame(old, panel.Active); Assert.Equal(2, owners.Count);
    }
    [Fact]
    public async Task LatestPersonViewportCancelsOldReadAndNeverPublishesItsLateNames()
    {
        var reader = new PeopleReader(); await using var model = new DocumentPropertyPersonsViewModel(
            new(reader, NullLogger<DocumentPropertyPersonsService>.Instance), DocumentPropertyServiceTests.Scope, 1, NullLogger.Instance);
        Assert.Equal(0, reader.Reads);
        var original = Snapshot(); var first = model.ShowAsync(original, Draft(original), new(0, 100));
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var latest = model.ShowAsync(original, Draft(original) with { Values = original.Values with { Date = Today.AddDays(-1) } }, new(0, 100));
        reader.Release.TrySetResult(); await Task.WhenAll(first, latest).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(2, reader.Reads); Assert.True(reader.FirstCancelled); Assert.False(model.IsBusy);
        Assert.Equal("Current date", Assert.Single(model.Page!.Items).Caption);
        model.Invalidate(); Assert.Null(model.Page); Assert.Equal(2, reader.Reads);
    }
    [Fact]
    public async Task ClosingPersonViewportJoinsPendingReadAndRejectsFurtherProducers()
    {
        var reader = new PeopleReader(); var model = new DocumentPropertyPersonsViewModel(
            new(reader, NullLogger<DocumentPropertyPersonsService>.Instance), DocumentPropertyServiceTests.Scope, 1, NullLogger.Instance);
        var original = Snapshot(); var read = model.ShowAsync(original, Draft(original), new(0, 100)); await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var close = model.DisposeAsync().AsTask(); Assert.False(close.IsCompleted); reader.Release.TrySetResult();
        await Task.WhenAll(close, read).WaitAsync(TimeSpan.FromSeconds(2)); Assert.True(reader.FirstCancelled); Assert.Null(model.Page);
        await model.ShowAsync(original, Draft(original), new(0, 100)); Assert.Equal(1, reader.Reads);
    }
    private sealed class PeopleReader : IDocumentPropertyPersonsReader
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads; internal bool FirstCancelled;
        public async Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int documentId, DateOnly? date,
            ImmutableArray<DocumentPropertyPersonIdentity> persons, PageRequest page, CancellationToken token)
        {
            Reads++; if (Reads == 1) { Entered.TrySetResult(); await Release.Task; FirstCancelled = token.IsCancellationRequested; }
            return new([new(11, 0, false, Reads == 1 ? "Obsolete date" : "Current date", true)], false);
        }
    }
}
