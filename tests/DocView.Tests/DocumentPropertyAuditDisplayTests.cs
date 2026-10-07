using System.Collections.Immutable;
using System.Globalization;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Format-only audit dates and captured owned card lifetime; no external profile or additional property reads/writes.</summary>
public sealed class DocumentPropertyAuditDisplayTests
{
    [Theory]
    [InlineData("ru-RU", 3, "02.10.2026 01:02:03")]
    [InlineData("en-US", -4, "01.10.2026 18:02:03")]
    [InlineData("ar-SA", 0, "01.10.2026 22:02:03")]
    public void ExplicitDateFormatRetainsSecondsAcrossCulturesWithoutMutatingRawUtc(string culture, int hours, string expected)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new(culture); var raw = new DateTime(2026, 10, 1, 22, 2, 3, DateTimeKind.Unspecified);
            var zone = TimeZoneInfo.CreateCustomTimeZone("Synthetic", TimeSpan.FromHours(hours), "Synthetic", "Synthetic");
            Assert.Equal(expected, DocumentPropertyAuditDisplay.Format(raw, zone)); Assert.Equal(DateTimeKind.Unspecified, raw.Kind);
            Assert.Equal(22, raw.Hour); Assert.Equal("Недоступно", DocumentPropertyAuditDisplay.Format(null, zone));
            Assert.Equal("Недоступно", DocumentPropertyAuditDisplay.Format(DateTime.MinValue, zone));
        }
        finally { CultureInfo.CurrentCulture = originalCulture; }
    }

    private sealed class Selection : IDocumentPropertySelectionInteraction
    {
        internal int LabelReads, Cards; internal bool Displayed = true, Hold;
        internal DocumentPropertyAuditCard? Captured;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource CancellationObserved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<LookupEntry?> ChooseTypeAsync(int typeId, CancellationToken token) => throw new NotSupportedException();
        public Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> ids, CancellationToken token) => throw new NotSupportedException();
        public Task ShowRightsAsync(DocumentReadContext context, int id, CancellationToken token) => throw new NotSupportedException();
        public Task OpenDocumentAsync(DocumentReadContext context, int id, CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token)
        { LabelReads++; return Task.FromResult(new DocumentPropertyLabels("Synthetic type", "Synthetic creator", "Synthetic editor")); }
        public async Task<bool> ShowAuditAsync(DocumentPropertyAuditCard card, CancellationToken token)
        {
            Cards++; Captured = card; Entered.TrySetResult();
            if (Hold)
            {
                using var registration = token.Register(() => CancellationObserved.TrySetResult());
                await Release.Task; token.ThrowIfCancellationRequested();
            }
            return Displayed;
        }
    }
    private static DocumentPropertiesViewModel Model(DocumentActionViewModelTests.Fixture f, Selection selection) =>
        new(f.PropertyService, f.PropertyPrompt, DocumentPropertyServiceTests.Scope, 1, NullLogger<DocumentPropertiesViewModel>.Instance,
            f.History, new(f.Similar, NullLogger<SimilarDocumentService>.Instance), f.Similar,
            new(f.People, NullLogger<DocumentPropertyPersonsService>.Instance), selection);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LocalCardCapturesOriginalAndExistingLabelWithoutPropertyWriteOrProfileLookup(bool creator)
    {
        await using var f = new DocumentActionViewModelTests.Fixture(); var port = new Selection(); await using var model = Model(f, port);
        await model.LoadCommand.ExecuteAsync(); await model.LoadLabelsCommand.ExecuteAsync(); var original = model.Original!;
        await model.EditCommand.ExecuteAsync(); model.Description = "Detached draft";
        var command = creator ? model.CreatorCardCommand : model.EditorCardCommand;
        await command.ExecuteAsync(); var card = Assert.IsType<DocumentPropertyAuditCard>(port.Captured);
        Assert.Equal(creator ? original.SavedBy : original.ModifiedBy, card.EmployeeId);
        Assert.Equal(creator ? original.SavedAt : original.ModifiedAt, card.TimestampUtc);
        Assert.Equal(creator ? "Synthetic creator" : "Synthetic editor", card.EmployeeCaption);
        Assert.Same(original, model.Original); Assert.Equal("Detached draft", model.Description);
        Assert.Equal(1, port.LabelReads); Assert.Equal(0, f.PropertyStore.Saves); Assert.DoesNotContain("Synthetic", card.ToString());
    }

    [Fact]
    public async Task OwnerCloseCancelsButWaitsActualCardClosureBeforeCompletingDisposal()
    {
        await using var f = new DocumentActionViewModelTests.Fixture(); var port = new Selection { Hold = true }; var model = Model(f, port);
        await model.LoadCommand.ExecuteAsync(); var card = model.CreatorCardCommand.ExecuteAsync(); await port.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(model.IsBusy); Assert.False(model.LoadCommand.CanExecute(null)); Assert.False(model.EditorCardCommand.CanExecute(null));
        var close = model.DisposeAsync().AsTask(); await port.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(close.IsCompleted); port.Release.SetResult(); await Task.WhenAll(card, close).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(DocumentPropertyEditorState.Closed, model.State); Assert.Equal(0, f.PropertyStore.Saves);
    }

    [Fact]
    public async Task MissingIdentityAndUnavailableHostRemainExplicitWithoutFallbackToOtherEmployee()
    {
        await using var f = new DocumentActionViewModelTests.Fixture(); f.PropertyStore.Current = f.PropertyStore.Current! with { SavedBy = 0 };
        var port = new Selection { Displayed = false }; await using var model = Model(f, port); await model.LoadCommand.ExecuteAsync();
        Assert.False(model.CreatorCardCommand.CanExecute(null)); await model.CreatorCardCommand.ExecuteAsync(); Assert.Equal(0, port.Cards);
        await model.EditorCardCommand.ExecuteAsync(); Assert.Equal(1, port.Cards); Assert.Contains("недоступна", model.Status);
        Assert.Equal(0, port.LabelReads); Assert.Equal(0, f.PropertyStore.Saves);
    }
}
