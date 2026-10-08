using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Source checkbox transitions and immutable capture; no optional action or SQL write during review.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveUiChoiceTests
{
    [Fact]
    public async Task ReviewedUiChoicesCaptureOnceWithoutRestoringOldPreferencesOrDispatchingSave()
    {
        await using var scope = await Scope.OpenAsync();
        using var source = scope.Runtime.Artifacts.RegisterImport(scope.Source);
        Guid intent = Guid.NewGuid();
        var services = new DocumentSaveDialogServices(scope.Runtime.CreationTypes, StandChoices: new(true, true, false, true))
        { CaptureSource = new(intent, new LocalDocumentSaveSource(source.Selection), EditingOutputFormat.Tiff) };
        await using var model = scope.Model(services);
        Assert.False(model.CanChooseOpenInNewWindow); Assert.False(model.CanChooseRememberTemplate);
        await model.LoadDefaultsCommand.ExecuteAsync(); await model.RefreshTypeCommand.ExecuteAsync();
        await model.ReviewRequisitesCommand.ExecuteAsync(); Assert.True(model.RequisitesAccepted, model.Status);
        Assert.True(model.CanChooseOpenInNewWindow); Assert.True(model.CanChooseRememberTemplate);
        model.ChooseAddToWork(false);
        Assert.False(model.PostSave!.Choices.AddToWork); Assert.False(model.PostSave.Choices.OpenSaved);
        Assert.True(model.PostSave.Choices.SendMessage); Assert.False(model.CanChooseSendMessage); Assert.False(model.CanChooseOpenSaved);
        model.ChooseOpenSaved(true); model.ChooseSendMessage(false);
        Assert.False(model.PostSave.Choices.OpenSaved); Assert.True(model.PostSave.Choices.SendMessage);
        model.ChooseAddToWork(true);
        Assert.False(model.PostSave.Choices.OpenSaved); Assert.True(model.PostSave.Choices.SendMessage);
        Assert.True(model.CanChooseOpenSaved); Assert.True(model.CanChooseSendMessage);
        model.ChooseOpenSaved(true); model.ChooseSendMessage(false);
        model.ChooseOpenInNewWindow(true); model.ChooseRememberTemplate(true);
        var approved = model.PostSave;
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(DocumentSaveDialogState.Captured, model.State);
        Assert.Null(model.Result); Assert.NotNull(model.CapturedRequest); Assert.Equal(approved, model.CapturedRequest.PostSave);
        Assert.Equal(intent, model.CapturedRequest.OperationId); Assert.Equal(0, scope.Publications);
        Assert.True(model.CapturedRequest.PostSave!.OpenInNewWindow); Assert.True(model.CapturedRequest.PostSave.RememberTemplate);
        Assert.True(model.CapturedRequest.PostSave.Choices.OpenSaved); Assert.False(model.CapturedRequest.PostSave.Choices.SendMessage);
        Assert.False(model.CanChooseOpenInNewWindow); Assert.False(model.CanChooseRememberTemplate);
        model.ChooseOpenInNewWindow(false); model.ChooseRememberTemplate(false); model.ChooseAddToWork(false);
        Assert.Equal(approved, model.PostSave); Assert.Equal(approved, model.CapturedRequest.PostSave);
    }

    [Fact]
    public async Task AcquisitionMessageRequirementSurvivesWorkToggleAndDisabledInput()
    {
        await using var scope = await Scope.OpenAsync();
        await using var model = scope.Model(new(scope.Runtime.CreationTypes, MessageRequired: true, StandChoices: new(true, false, true, false)));
        await model.LoadDefaultsCommand.ExecuteAsync();
        foreach (bool work in new[] { false, true })
        {
            model.ChooseAddToWork(work); model.ChooseSendMessage(false);
            Assert.True(model.PostSave!.Choices.SendMessage); Assert.False(model.CanChooseSendMessage);
            Assert.False(model.PostSave.Choices.CanChooseMessage);
        }
        Assert.Equal(0, scope.Publications);
    }

    [Fact]
    public async Task SourceOnlyReturnAndDisposedReviewCannotIntroduceNewWindowActions()
    {
        await using var scope = await Scope.OpenAsync();
        await using var model = scope.Model(new(scope.Runtime.CreationTypes, StandChoices: new(true, false, false, true)));
        await model.LoadDefaultsCommand.ExecuteAsync();
        model.UpdatePostSave(model.PostSave! with { ReturnToSource = true });
        Assert.False(model.CanChooseOpenInNewWindow); model.ChooseOpenInNewWindow(true);
        Assert.False(model.PostSave!.OpenInNewWindow); Assert.False(model.PostSave.ContinueOnDesktop);
        model.ChooseRememberTemplate(true); Assert.True(model.PostSave.RememberTemplate);
        await model.DisposeAsync(); model.ChooseRememberTemplate(false);
        Assert.True(model.PostSave.RememberTemplate); Assert.False(model.CanChooseRememberTemplate);
        Assert.Equal(0, scope.Publications);
    }

    private sealed class Interaction : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Captured source only.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
    }
    private sealed class Scope : IAsyncDisposable
    {
        private readonly string nonce = Guid.NewGuid().ToString("N");
        internal string Source => Path.Combine(Path.GetTempPath(), "docview-save-choice-" + nonce + ".tif");
        internal StandDocumentSaveRuntime Runtime { get; private set; } = null!;
        internal int Publications;
        internal static async Task<Scope> OpenAsync()
        {
            var scope = new Scope(); string root = Path.GetTempPath(); FixtureCorpus.WriteTiff(scope.Source, 64, 96, 2);
            var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                Path.Combine(root, "docview-editing-" + scope.nonce), Path.Combine(root, "docview-save-archive-" + scope.nonce), 1, 1,
                new(true, [new(1, true, false, [])], [1], [1]), Path.Combine(root, "docview-save-simulator-" + scope.nonce),
                Path.Combine(root, "docview-save-journal-" + scope.nonce), Path.Combine(root, "docview-save-artifacts-" + scope.nonce))
            { Fault = (point, _, _) => { if (point == StandSaveFaultPoint.CatalogPublished) scope.Publications++; return Task.CompletedTask; } };
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            scope.Runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, limit.Token); return scope;
        }
        internal DocumentSaveViewModel Model(DocumentSaveDialogServices services) => new(Runtime.CreationReview, Runtime.Saves, new Interaction(),
            1, 1, Runtime.Context, DocumentSaveBackend.SimulatorArchive,
            new(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1]), services, NullLogger<DocumentSaveViewModel>.Instance);
        public async ValueTask DisposeAsync()
        {
            if (Runtime is not null) await Runtime.DisposeAsync();
            File.Delete(Source); // Only this exact generated fixture file; private recovery roots are retained.
        }
    }
}
