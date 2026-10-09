using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable rendition admission, exact-result ownership and root close regressions; no WPF or real SQL.</summary>
[Collection("Decoder processes")]
public sealed class DocumentRenditionDesktopTests
{
    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task ActualWorkerPrintedMainSecondaryAndSoleReplacementPreserveCanonicalHistory()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5)); var token = deadline.Token;
        var original = await SourceHashAsync(token);
        foreach (var choice in new[] { (false, false, false), (true, false, false), (false, true, false),
            (true, true, false), (true, false, true), (true, true, true) })
        {
            var options = Options(); var files = new Dictionary<string, byte[]>();
            await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
            var seed = await SeedAsync(runtime, token); Assert.True(seed.IsComplete);
            await RememberCanonicalAsync(options, files, token);
            var first = await RenditionAsync(runtime, seed, 7, choice.Item1, new Review(), token); Assert.True(first.IsComplete);
            await RememberCanonicalAsync(options, files, token);
            if (choice.Item3)
            {
                var facts = await runtime.ImageDeletion.ReadAsync(runtime.Context, seed.Identities!.DocumentId, token);
                var removed = await runtime.ImageDeletion.DeleteAsync(new(Guid.NewGuid(), facts!, seed.Identities.ImageId), token);
                Assert.True(removed.IsComplete); // Existing fixture API only; the desktop exposes no deletion command.
            }
            var replaced = await RenditionAsync(runtime, first, 7, choice.Item2, new Review(), token); Assert.True(replaced.IsComplete);
            Assert.NotEqual(first.Identities!.ImageId, replaced.Identities!.ImageId);
            var current = await runtime.ImageDeletion.ReadAsync(runtime.Context, replaced.Identities.DocumentId, token);
            Assert.NotNull(current); Assert.Single(current.Images.Where(image => image.PrintedFormId == 7));
            Assert.Equal(choice.Item2 || choice.Item3 ? replaced.Identities.ImageId : seed.Identities!.ImageId, current.MainImageId);
            Assert.DoesNotContain(current.Images, image => image.ImageId == first.Identities.ImageId);
            using var catalog = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(options.CatalogRoot!, "catalog.bin"), token));
            Assert.Single(catalog.RootElement.GetProperty("PrintedReplacements").EnumerateArray());
            await RememberCanonicalAsync(options, files, token);
            foreach (var file in files)
            {
                var currentHash = await HashAsync(file.Key, token);
                Assert.True(file.Value.SequenceEqual(currentHash), "Previously sealed canonical content changed.");
            }
            var recovered = await runtime.Saves.RecoverAsync(replaced.OperationId, token);
            Assert.True(recovered.IsComplete); Assert.Equal(replaced.Identities, recovered.Identities); Assert.False(recovered.CanCheckpointNativeSource);
        }
        var finalHash = await SourceHashAsync(token);
        Assert.True(original.SequenceEqual(finalHash), "User source changed.");
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task ActualWorkerRenditionLostResponseRequiresExactReadonlyRecoveryAndExplicitCompletion()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        bool armed = false; int publications = 0;
        var options = Options() with
        {
            Fault = (point, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            if (point == StandSaveFaultPoint.CatalogPublished) { publications++; if (armed) { armed = false; throw new IOException(); } }
            return Task.CompletedTask;
        }
        };
        var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var seed = await SeedAsync(runtime, token); armed = true;
        var pending = await RenditionAsync(runtime, seed, null, false, new Review(), token);
        Assert.False(pending.IsComplete); Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, pending.Outcome); Assert.NotNull(pending.Identities);
        await runtime.DisposeAsync();
        await using var reopened = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var observed = await reopened.Saves.RecoverAsync(pending.OperationId, token);
        Assert.False(observed.IsComplete); Assert.Equal(pending.Identities, observed.Identities); Assert.Equal(2, publications);
        await using var completion = new DocumentSaveCompletionViewModel(pending.OperationId, reopened.Saves, new Completion(),
            NullLogger<DocumentSaveCompletionViewModel>.Instance, pending);
        await completion.ReviewCommand.ExecuteAsync(); await completion.ContinueCommand.ExecuteAsync();
        Assert.True(completion.Result!.IsComplete); Assert.Equal(pending.Identities, completion.Result.Identities); Assert.Equal(2, publications);
        using var catalog = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(options.CatalogRoot!, "catalog.bin"), token));
        Assert.Equal(2, catalog.RootElement.GetProperty("Operations").GetArrayLength());
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task ActualWorkerStaleRightsTypeAndOccupiedPrintedDraftDenyPublication()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        int publications = 0;
        var options = Options() with { Fault = (point, _, ct) => { ct.ThrowIfCancellationRequested(); if (point == StandSaveFaultPoint.CatalogPublished) publications++; return Task.CompletedTask; } };
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var seed = await SeedAsync(runtime, token); var printed = await RenditionAsync(runtime, seed, 7, true, new Review(), token);
        Assert.True(printed.IsComplete); Assert.Equal(2, publications);
        var stale = new Review
        {
            OnReviewAsync = async () =>
        { Assert.True((await RenditionAsync(runtime, printed, null, false, new Review(), token)).IsComplete); }
        };
        var denied = await RenditionAsync(runtime, printed, 7, false, stale, token);
        Assert.Equal(DocumentSaveOutcome.NotStarted, denied.Outcome); Assert.Equal(3, publications);
        // Capture before revocation, then test the current admission rather than manufacture a missing property baseline.
        var revoked = new Review { OnReview = () => runtime.Boundary.ConfigureDirectory(options.Directory with { ActorEnabled = false }) };
        denied = await RenditionAsync(runtime, printed, 7, false, revoked, token);
        Assert.Equal(DocumentSaveOutcome.NotStarted, denied.Outcome); Assert.Equal(3, publications);
        runtime.Boundary.ConfigureDirectory(options.Directory);
        denied = await RenditionAsync(runtime, printed, 999, false, new Review(), token);
        Assert.Equal(DocumentSaveOutcome.NotStarted, denied.Outcome); Assert.Equal(3, publications);
        var facts = await runtime.ImageDeletion.ReadAsync(runtime.Context, printed.Identities!.DocumentId, token);
        var image = facts!.Images.Single(value => value.ImageId == printed.Identities.ImageId);
        var opened = await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, image), token);
        var owner = Assert.IsType<DocumentEditingOwner>(opened.Owner);
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
        var dirty = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), token)).State!.Graph;
        denied = await RenditionAsync(runtime, printed, 7, false, new Review(), token);
        Assert.False(denied.IsComplete); Assert.Equal(3, publications);
        Assert.True((await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph.IsDirty);
        Assert.Equal(EditingRequestOutcome.Closed, (await runtime.EditingOwners.CloseAsync(owner.Key, dirty.Revision, true, token)).Outcome);
    }

    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    [InlineData((byte)100)]
    [InlineData((byte)101)]
    public void EveryMatchingRenditionSignatureIncludingDspPreventsWholeFormReplacement(byte kind)
    {
        var properties = Request(new Registration()).DestinationBaseline!; var now = properties.ModifiedAt;
        var images = Enumerable.Range(1, 3).Select(id => new DocumentImageMetadata(id, 11, now, 1, now, 1, 0, now, 1, "PDF", 3, 128, id == 1 ? null : 7, "")).ToImmutableArray();
        var facts = new DocumentMergeFacts(new SimulatorDocumentContext(Guid.NewGuid(), 1), properties with
        { Signatures = [new(1, 3, 1, 1, now, kind, null, null, null, null, null, null)] }, images, 2);
        Assert.Equal(DocumentArchiveMutationIssue.ImageSigned, DocumentPrintedFormReplacementRules.Review(facts, 7));
        Assert.Equal(DocumentArchiveMutationIssue.None, DocumentPrintedFormReplacementRules.Review(facts with
        { Properties = properties with { Signatures = [new(1, 1, 1, 1, now, kind, null, null, null, null, null, null)] } }, 7));
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task ActualRegisteredFaxHistoryOnPrintedImagePreventsItsReplacement()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        int publications = 0;
        var options = Options() with { Fault = (point, _, ct) => { ct.ThrowIfCancellationRequested(); if (point == StandSaveFaultPoint.CatalogPublished) publications++; return Task.CompletedTask; } };
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var seed = await SeedAsync(runtime, token);
        var fax = new DocumentFaxSaveFacts(runtime.Context, 1, new(4101, true), 1, new DateTime(2026, 10, 6, 12, 0, 0), null,
            "fixture@example.test", 1, "Тестовый отправитель", 2, "Тестовый получатель");
        var source = await runtime.FaxFixtures.RegisterAsync(Guid.NewGuid(), fax, Fixture, token);
        var properties = await runtime.Boundary.ReadPropertiesAsync(runtime.Context, seed.Identities!.DocumentId, token);
        var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, properties, source,
            new(DocumentSaveMode.PrintedForm, 1, properties!.DocumentId, null, 7, true, null, new(properties.Values, false, true, [1, 2])),
            new(EditingOutputFormat.Pdf, [], []), [], fax.Fax, []);
        var admission = await runtime.Boundary.CheckAsync(request, token);
        var printed = await runtime.Saves.SubmitAsync(request with { Confirmations = admission.RequiredConfirmations }, token);
        Assert.True(printed.IsComplete); Assert.Equal(2, publications);
        var denied = await RenditionAsync(runtime, printed, 7, false, new Review(), token);
        Assert.Equal(DocumentSaveOutcome.NotStarted, denied.Outcome); Assert.Equal(2, publications);
        var current = await runtime.ImageDeletion.ReadAsync(runtime.Context, printed.Identities!.DocumentId, token);
        Assert.Contains(current!.Images, image => image.ImageId == printed.Identities.ImageId);
    }

    private const string Fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
    [Fact]
    public void MultipleMatchingProofRequiresAllOldFormImagesRemovedAndOtherImagesRetained()
    {
        var properties = Request(new Registration()).DestinationBaseline!; var now = properties.ModifiedAt; var replacedAt = now.AddSeconds(1);
        var images = Enumerable.Range(1, 3).Select(id => new DocumentImageMetadata(id, 11, now, 1, now, 1, 0, now, 1, "PDF", 3, 128, id == 1 ? null : 7, "")).ToImmutableArray();
        var before = new DocumentMergeFacts(new SimulatorDocumentContext(Guid.NewGuid(), 1), properties, images, 2);
        var added = new DocumentImageMetadata(4, 11, replacedAt, 1, replacedAt, 1, 0, replacedAt, 1, "PDF", 3, 128, 7, "");
        var after = before with { Properties = properties with { ModifiedAt = replacedAt }, Images = [images[0], added], MainImageId = 1 };
        var proof = new DocumentPrintedFormReplacementReceipt(Guid.NewGuid(), 7, before, after, 4, false, replacedAt);
        proof.Validate();
        Assert.Throws<ArgumentException>(() => (proof with { After = after with { Images = [images[0], images[2], added] } }).Validate());
        Assert.Throws<ArgumentException>(() => (proof with { After = after with { Images = [added], MainImageId = 4 } }).Validate());
    }
    private static StandDocumentSaveRuntimeOptions Options()
    {
        var scope = Guid.NewGuid().ToString("N"); var temp = Path.GetTempPath();
        return new(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), Path.Combine(temp, "docview-editing-" + scope),
            PrivateArchiveStageProtocol.StandLocalRoot, 1, 1, new(true, [new(1, true, false, [7])], [1, 2], [1]),
            Path.Combine(temp, "docview-save-simulator-" + scope), Path.Combine(temp, "docview-save-journal-" + scope), Path.Combine(temp, "docview-save-artifacts-" + scope));
    }
    private static async Task<DocumentSaveResult> SeedAsync(StandDocumentSaveRuntime runtime, CancellationToken token)
    {
        var review = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, new(new(1, "", "", null, false, ""), false, true, [1, 2]), token);
        using var source = runtime.Artifacts.RegisterImport(Fixture);
        return await runtime.Saves.SubmitAsync(new(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(source.Selection),
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, review!.Validation.Candidate), new(EditingOutputFormat.Pdf, [], []), [], null, review.Validation.Confirmations), token);
    }
    private static async Task<DocumentSaveResult> RenditionAsync(StandDocumentSaveRuntime runtime, DocumentSaveResult target, int? form, bool main, Review review, CancellationToken token)
    {
        var properties = await runtime.Boundary.ReadPropertiesAsync(runtime.Context, target.Identities!.DocumentId, token);
        var source = runtime.Artifacts.RegisterImport(Fixture);
        var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, properties, new LocalDocumentSaveSource(source.Selection),
            new(form is null ? DocumentSaveMode.NewImage : DocumentSaveMode.PrintedForm, 1, properties!.DocumentId, null, form, main, null,
                new(properties.Values, false, true, properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray())),
            new(EditingOutputFormat.Pdf, [], []), [], null, []);
        await using var model = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.SimulatorArchive, runtime.Boundary, runtime.Saves, review,
            NullLogger<DocumentRenditionSaveViewModel>.Instance, source);
        await model.SaveCommand.ExecuteAsync().WaitAsync(token);
        return model.Result ?? new(request.OperationId, DocumentSaveOutcome.NotStarted, DocumentSavePhase.Accepted, null, request.Required, 0, DocumentSaveIssue.Denied, [])
        { Backend = DocumentSaveBackend.SimulatorArchive };
    }
    private static Task<byte[]> SourceHashAsync(CancellationToken token) => HashAsync(Fixture, token);
    private static async Task<byte[]> HashAsync(string path, CancellationToken token)
    { await using var stream = File.OpenRead(path); return await SHA256.HashDataAsync(stream, token); }
    private static async Task RememberCanonicalAsync(StandDocumentSaveRuntimeOptions options, Dictionary<string, byte[]> files, CancellationToken token)
    {
        using var catalog = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(options.CatalogRoot!, "catalog.bin"), token));
        foreach (var operation in catalog.RootElement.GetProperty("Operations").EnumerateArray())
        {
            var data = operation.GetProperty("Stage").GetProperty("Artifact");
            var artifact = new PrivateSaveArtifactDescriptor(data.GetProperty("Token").GetGuid(), data.GetProperty("Format").GetString() == "Pdf" ? "PDF" : "TIF",
                data.GetProperty("Pages").GetInt32(), data.GetProperty("Bytes").GetInt64(), data.GetProperty("Sha256").GetString()!);
            var path = PrivateArchiveCommitProtocol.Resolve(options.StandRoot, operation.GetProperty("OperationId").GetGuid(), artifact);
            if (!files.ContainsKey(path)) files.Add(path, await HashAsync(path, token));
        }
    }
    private sealed class Completion : IDocumentSaveCompletionInteraction
    {
        public Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(true); }
    }
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PendingOrdinaryOrSubsetPreventsBothNewRenditionCommands(bool subset, bool printed)
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var target = root.ExistingTargetResult;
        ports.Next = Unknown();
        if (subset) await root.SavePartCommand.ExecuteAsync(); else await root.SaveLocalCommand.ExecuteAsync();
        var pending = root.LastSaveResult;
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        Assert.Equal(0, ports.Renditions); Assert.Same(pending, root.LastSaveResult); Assert.Same(target, root.ExistingTargetResult);
        Assert.Contains("Новое сохранение недоступно", root.Status);
        ports.Recovered = Complete(pending!.OperationId);
        await root.RecoverCommand.ExecuteAsync();
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        Assert.Equal(subset ? 0 : 1, ports.Renditions);
        if (subset) { await root.RemainderCommand.ExecuteAsync(); await root.SavePrintedFormCommand.ExecuteAsync(); Assert.Equal(1, ports.Renditions); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnknownRenditionIncludingFailedCleanupHoldsAllWritesUntilExactRecovery(bool printed, bool failCleanup)
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        ports.Next = Unknown(); ports.FailAfterObservation = failCleanup;
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        var pending = root.LastSaveResult; Assert.Same(ports.Next, pending);
        await root.SaveLocalCommand.ExecuteAsync(); await root.SaveFaxCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        await root.SaveRenditionCommand.ExecuteAsync(); await root.SavePrintedFormCommand.ExecuteAsync();
        Assert.Equal(1, ports.LocalSaves); Assert.Equal(0, ports.FaxSaves); Assert.Equal(0, ports.Subsets); Assert.Equal(1, ports.Renditions);
        await root.ReopenCommand.ExecuteAsync(); Assert.Same(pending, root.LastSaveResult);
        ports.FailAfterObservation = false; ports.Recovered = Complete(pending!.OperationId);
        await root.RecoverCommand.ExecuteAsync(); Assert.Equal(pending.OperationId, ports.RecoveredId);
        ports.Next = Complete(); await root.SaveLocalCommand.ExecuteAsync(); Assert.Equal(2, ports.LocalSaves);
    }

    [Fact]
    public async Task CancelledSourceReviewPreservesTheCompleteSelectedTarget()
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var target = root.ExistingTargetResult;
        ports.CancelRendition = true; await root.SaveRenditionCommand.ExecuteAsync();
        Assert.Same(target, root.LastSaveResult); Assert.Same(target, root.ExistingTargetResult);
        ports.CancelRendition = false; await root.SavePrintedFormCommand.ExecuteAsync(); Assert.Same(target, ports.CapturedTarget);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RootCloseJoinsSingleRenditionSubmissionAndRetainsLatePublication(bool printed)
    {
        var ports = new Desktop(); var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        ports.Next = Unknown(); ports.HoldRendition = true;
        var command = printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand;
        var running = command.ExecuteAsync(); await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Same(running, command.ExecuteAsync());
        Assert.True(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(3))); await running;
        Assert.Equal(1, ports.Renditions); Assert.True(ports.Drained); Assert.True(ports.Disposed); Assert.Same(ports.Next, root.LastSaveResult);
    }

    [Fact]
    public async Task PositiveIdsOfAnUnconfirmedFirstSaveDoNotAuthorizeTargetSelection()
    {
        var ports = new Desktop { Next = Unknown() }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.Null(root.ExistingTargetResult); Assert.False(root.SaveRenditionCommand.CanExecute(null));
        Assert.False(root.SavePrintedFormCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenditionExplicitReviewCancellationAndStaleRecheckHaveNoPreparationOrDispatch(bool stale)
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var request = Request(selection);
        var interaction = new Review { Accept = stale, OnReview = () => ports.Denied = stale };
        await using var model = Model(request, ports, saves, interaction, selection);
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(1, interaction.Reviews); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches); Assert.Null(model.Result);
        Assert.False(selection.Disposed); Assert.True(model.CanSubmit);
    }

    [Fact]
    public async Task MainChoiceFreezesDuringReviewAndDuplicateSubmitCannotChangeTarget()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var request = Request(selection); var interaction = new Review { Hold = true };
        await using var model = Model(request, ports, saves, interaction, selection);
        model.MakeMain = true; Assert.Equal(request.DestinationBaseline, model.Captured.DestinationBaseline);
        var running = model.SaveCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Throws<InvalidOperationException>(() => model.MakeMain = false);
        Assert.Same(running, model.SaveCommand.ExecuteAsync()); interaction.Release.TrySetResult(); await running;
        Assert.Equal(1, ports.Dispatches); Assert.Equal(request.Intent.DocumentId, ports.Dispatched!.Intent.DocumentId);
        Assert.True(ports.Dispatched.Intent.MakeMain); Assert.Equal(DocumentSaveDialogState.ReconciliationRequired, model.State);
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsOwnedReviewWithoutPublishingOrDroppingRegistration()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var interaction = new Review { Hold = true };
        var model = Model(Request(selection), ports, saves, interaction, selection);
        var running = model.SaveCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); await running;
        Assert.True(interaction.Drained); Assert.True(selection.Disposed); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task FailedRegistrationCleanupRetainsExactUnknownAndPermitsExplicitCloseRetry()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration { RemainingFailures = 2 }; var request = Request(selection);
        var model = Model(request, ports, saves, new Review(), selection);
        await model.SaveCommand.ExecuteAsync(); var actual = model.Result;
        Assert.NotNull(actual); Assert.Equal(request.OperationId, actual.OperationId); Assert.False(actual.IsComplete);
        await Assert.ThrowsAsync<IOException>(async () => await model.DisposeAsync());
        Assert.Same(actual, model.Result); await model.DisposeAsync(); Assert.True(selection.Disposed); Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task AFailingViewNotificationCannotEraseAnActualCompleteRenditionResponse()
    {
        var ports = new SavePorts { CompleteDispatch = true }; await using var saves = ports.Coordinator();
        var selection = new Registration(); var request = Request(selection);
        await using var model = Model(request, ports, saves, new Review(), selection);
        void FailingView(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        { if (model.State == DocumentSaveDialogState.Completed) throw new InvalidOperationException(); }
        model.PropertyChanged += FailingView;
        try
        {
            await model.SaveCommand.ExecuteAsync();
            var actual = Assert.IsType<DocumentSaveResult>(model.Result);
            Assert.True(actual.IsComplete); Assert.Equal(request.OperationId, actual.OperationId);
            Assert.Equal(1, ports.Dispatches); Assert.True(selection.Disposed);
        }
        finally { model.PropertyChanged -= FailingView; }
    }

    private static DocumentSaveStandViewModel Root(Desktop ports) => new(ports, NullLogger<DocumentSaveStandViewModel>.Instance);
    private static DocumentSaveResult Complete(Guid? operation = null) => new(operation ?? Guid.NewGuid(), DocumentSaveOutcome.Committed,
        DocumentSavePhase.Completed, new(11, 12), DocumentSaveRequiredSteps.PropertiesAndPersons,
        DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveIssue.None, [])
    { Backend = DocumentSaveBackend.SimulatorArchive };
    private static DocumentSaveResult Unknown() => Complete() with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.ServerReturned, Completed = 0 };

    private sealed class Desktop : IDocumentSaveStandInteraction
    {
        public DocumentSaveResult Next = Complete(); public DocumentSaveResult? Recovered, CapturedTarget;
        public int LocalSaves, FaxSaves, Subsets, Renditions; public Guid RecoveredId;
        public bool CancelRendition, FailAfterObservation, HoldRendition, Drained, Disposed;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CanSaveFax => true; public bool CanSavePart => true; public bool CanOpenRemainder => HasPendingRemainder;
        public bool HasPendingRemainder { get; private set; }
        public bool IsAvailable => !Disposed;
        public DocumentSaveResult? SaveObservation { get; private set; }
        public event EventHandler? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) { LocalSaves++; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) { FaxSaves++; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task<DocumentSaveResult?> SavePartAsync(CancellationToken token) { Subsets++; HasPendingRemainder = true; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task OpenRemainderAsync(CancellationToken token) { HasPendingRemainder = false; return Task.CompletedTask; }
        public Task<bool> OpenFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public async Task<DocumentSaveResult?> SaveRenditionAsync(DocumentSaveResult original, bool printedForm, CancellationToken token)
        {
            Assert.True(original.IsComplete); CapturedTarget = original; Renditions++;
            if (CancelRendition) return null;
            try { if (HoldRendition) { Entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); } }
            catch (OperationCanceledException) { }
            finally { Drained = true; }
            SaveObservation = Next; if (FailAfterObservation) throw new IOException(); return Next;
        }
        public Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
        { RecoveredId = original.OperationId; SaveObservation = Recovered ?? original; return Task.FromResult<DocumentSaveResult?>(SaveObservation); }
        public Task<bool> ReopenAsync(CancellationToken token) => Task.FromResult(true);
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) { Assert.False(HoldRendition && !Drained); return Task.FromResult(new EditingHostDecision(true)); }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private static DocumentSaveRequest Request(Registration selection)
    {
        var now = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
        var target = new DocumentPropertySnapshot(11, 1, new(1, "", "", null, false, ""), null, 1, 1, now, now,
            [new(1, 1, 0, 1, now, false)], [], false, true, 0, DocumentPropertyFields.All);
        return new(Guid.NewGuid(), 1, new SimulatorDocumentContext(Guid.NewGuid(), 1), target,
            new LocalDocumentSaveSource(selection.Selection), new(DocumentSaveMode.NewImage, 1, 11, null, null, false, null,
                new(target.Values, false, true, [1])), new(EditingOutputFormat.Pdf, [], []), [], null, []);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcquisitionReviewBorrowsSourceAndNeverDispatchesOrClaimsSaved(bool stale)
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        using var selection = new Registration(); var request = Request(selection);
        var interaction = new Review { OnReview = () => ports.Denied = stale };
        var model = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.SimulatorArchive, ports, saves,
            interaction, NullLogger<DocumentRenditionSaveViewModel>.Instance, captureOnly: true);
        model.MakeMain = true;
        model.OriginalStorageId = 1;
        await model.SaveCommand.ExecuteAsync();
        Assert.Null(model.Result); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches);
        if (stale) { Assert.Null(model.CapturedRequest); Assert.Equal(DocumentSaveDialogState.Editing, model.State); }
        else
        {
            Assert.Equal(DocumentSaveDialogState.Captured, model.State);
            Assert.Equal(request.OperationId, model.CapturedRequest!.OperationId);
            Assert.Same(request.Source, model.CapturedRequest.Source);
            Assert.Same(request.DestinationBaseline, model.CapturedRequest.DestinationBaseline);
            Assert.True(model.CapturedRequest.Intent.MakeMain);
            Assert.Equal(1, model.CapturedRequest.Intent.OriginalStorageId);
            Assert.Throws<InvalidOperationException>(() => model.OriginalStorageId = 2);
            await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, interaction.Reviews);
        }
        await model.DisposeAsync(); Assert.False(selection.Disposed);
    }

    [Fact]
    public async Task AcquisitionReviewCloseJoinsCancellationWithoutReleasingOuterSource()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        using var selection = new Registration(); var interaction = new Review { Hold = true };
        var model = new DocumentRenditionSaveViewModel(Request(selection), DocumentSaveBackend.SimulatorArchive,
            ports, saves, interaction, NullLogger<DocumentRenditionSaveViewModel>.Instance, captureOnly: true);
        var pending = model.SaveCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); await pending;
        Assert.True(interaction.Drained); Assert.False(selection.Disposed); Assert.Null(model.CapturedRequest);
        Assert.Equal(0, ports.Dispatches); Assert.Equal(0, ports.Preparations);
    }

    private static DocumentRenditionSaveViewModel Model(DocumentSaveRequest request, SavePorts ports, DocumentSaveCoordinator saves, Review review, Registration selection) =>
        new(request, DocumentSaveBackend.SimulatorArchive, ports, saves, review, NullLogger<DocumentRenditionSaveViewModel>.Instance, selection);
    private sealed class Registration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; } = new(Guid.NewGuid());
        public bool Disposed; public int RemainingFailures;
        public void Dispose() { if (RemainingFailures-- > 0) throw new IOException(); Disposed = true; }
    }
    private sealed class Review : IDocumentRenditionSaveInteraction
    {
        public bool Accept = true, Hold, Drained; public int Reviews; public Action? OnReview; public Func<Task>? OnReviewAsync;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public async Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token)
        {
            Reviews++; Entered.TrySetResult();
            try { if (Hold) await Release.Task.WaitAsync(token); OnReview?.Invoke(); if (OnReviewAsync is not null) await OnReviewAsync(); return Accept; }
            finally { Drained = true; }
        }
    }
    private sealed class SavePorts : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        public bool Denied, CompleteDispatch; public int Preparations, Dispatches; public DocumentSaveRequest? Dispatched;
        private DocumentSaveJournalEntry? entry;
        private readonly DocumentSaveArtifact artifact = new(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64));
        public DocumentSaveCoordinator Coordinator() => new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) =>
            Task.FromResult(new DocumentSaveAdmission(Denied ? DocumentSaveIssue.Conflict : DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.SimulatorArchive));
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) { Preparations++; return Task.FromResult(artifact); }
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact value, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, value));
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(entry);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => throw new NotSupportedException();
        public Task WriteAsync(DocumentSaveJournalEntry value, long? expectedRevision, CancellationToken token)
        { Assert.Equal(expectedRevision, entry?.Revision); DocumentSaveJournalRules.ValidateTransition(entry, value); entry = value; return Task.CompletedTask; }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatched = request; Dispatches++; if (CompleteDispatch) return Task.FromResult(new DocumentSaveDispatchResult(new(11, 12), false)); throw new IOException(); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry value, CancellationToken token)
        {
            if (!CompleteDispatch || Dispatched is null) return Task.FromResult<DocumentSaveProbe?>(null);
            var now = Dispatched.DestinationBaseline!.ModifiedAt;
            return Task.FromResult<DocumentSaveProbe?>(new(new(11, 12), 1, artifact, true, value.Completed, DocumentSaveBackend.SimulatorArchive,
                new(12, 11, now, 1, now, 1, 0, now, 1, "PDF", artifact.Pages, artifact.Bytes, null, ""), 12, Dispatched.DestinationBaseline));
        }
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => Task.FromResult(request.Required);
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => Task.FromResult<ImmutableArray<DocumentSaveIssue>>([]);
    }
}
