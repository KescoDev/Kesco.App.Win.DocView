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

/// <summary>Real isolated decoder/output, immutable history and exact stand save/delete recovery; no native SQL writes.</summary>
public sealed class DocumentImageWorkflowRuntimeTests
{
    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task LiveSaveAllAndSameImageReplacementRetainDraftSourceCanonicalHistoryAndActualCurrentContent()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        var options = Options(); var history = new Dictionary<string, byte[]>(); var sourceHash = await Hash(Fixture, token);
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var seed = await Seed(runtime, token); Assert.True(seed.IsComplete); await Remember(options, history, token);
        var journal = new ProcessDocumentSaveJournal(options.WorkerExecutable, NullLogger<ProcessDocumentSaveJournal>.Instance, options.JournalRoot);
        var originalJournal = JsonSerializer.Serialize(await journal.ReadAsync(seed.OperationId, token));
        var original = (await runtime.ImageDeletion.ReadAsync(runtime.Context, seed.Identities!.DocumentId, token))!;
        var image = original.Images.Single(); var owner = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, image), token)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
        try
        {
            graph = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), token)).State!.Graph;
            var baseline = (await runtime.EditingAccess.ReadAsync(runtime.Context, image, token)).Access!;
            var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, baseline);
            var newRequest = Request(runtime, source, DocumentSaveMode.NewDocument, null);
            var newReview = await runtime.Boundary.CheckAsync(newRequest, token);
            var newDocument = await runtime.Saves.SubmitAsync(newRequest with { Confirmations = newReview.RequiredConfirmations }, token);
            Assert.True(newDocument.IsComplete, $"SaveAll ended with {newDocument.Outcome}/{newDocument.Issue}"); Assert.NotEqual(seed.Identities.DocumentId, newDocument.Identities!.DocumentId);
            var retained = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            Assert.True(retained.IsDirty); Assert.Equal(graph.Revision, retained.Revision); Assert.True(retained.CanUndo);
            var replacement = await runtime.Saves.SubmitAsync(Request(runtime, source, DocumentSaveMode.ReplaceImage, original.Properties), token);
            Assert.True(replacement.IsComplete); Assert.Equal(seed.Identities, replacement.Identities);
            var current = (await runtime.ImageDeletion.ReadAsync(runtime.Context, original.Properties.DocumentId, token))!;
            Assert.Equal(original.MainImageId, current.MainImageId); Assert.Single(current.Images);
            Assert.Equal(image.ImageId, current.Images[0].ImageId); Assert.Equal(image.PrintedFormId, current.Images[0].PrintedFormId);
            Assert.Equal(image.OriginalStorageId, current.Images[0].OriginalStorageId);
            Assert.Equal(original.Properties.Values, current.Properties.Values); Assert.True(original.Properties.Persons.SequenceEqual(current.Properties.Persons));
            Assert.NotEqual(image, current.Images[0]);
            retained = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            Assert.True(retained.IsDirty); Assert.Equal(graph.Revision, retained.Revision);
            Assert.Equal(EditingRequestOutcome.DraftDecisionRequired, (await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, false, token)).Outcome);
            Assert.Equal(EditingRequestOutcome.Closed, (await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, true, token)).Outcome);
            var reopened = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, current.Images[0]), token)).Owner!;
            Assert.NotEqual(owner.DraftId, reopened.DraftId); Assert.False((await reopened.ExecuteAsync(new ReadEditingState(), token)).State!.Graph.IsDirty);
            Assert.Equal(EditingRequestOutcome.Closed, (await runtime.EditingOwners.CloseAsync(reopened.Key, 0, false, token)).Outcome);
            foreach (var pair in history) Assert.Equal(pair.Value, await Hash(pair.Key, token));
            await Remember(options, history, token); Assert.Equal(3, history.Count); Assert.Equal(sourceHash, await Hash(Fixture, token));
            Assert.True((await runtime.Saves.RecoverAsync(replacement.OperationId, token)).IsComplete);
            Assert.Equal(originalJournal, JsonSerializer.Serialize(await journal.ReadAsync(seed.OperationId, token)));
        }
        finally
        {
            var retained = await owner.ExecuteAsync(new ReadEditingState(), token);
            if (retained.State is { } state) await runtime.EditingOwners.CloseAsync(owner.Key, state.Graph.Revision, true, token);
        }
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task LostFullReplacementResponseSurvivesActualRuntimeShutdownAndExactReadonlyReopen()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        bool armed = false, lost = false; int publications = 0;
        var options = Options() with
        {
            Fault = (point, _, ct) =>
        { ct.ThrowIfCancellationRequested(); if (point == StandSaveFaultPoint.CatalogPublished) { publications++; if (armed && !lost) { lost = true; throw new IOException(); } } return Task.CompletedTask; }
        };
        var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        DocumentSaveResult unknown;
        try
        {
            var seed = await Seed(runtime, token); var before = (await runtime.ImageDeletion.ReadAsync(runtime.Context, seed.Identities!.DocumentId, token))!;
            var owner = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, before.Images[0]), token)).Owner!;
            var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            graph = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), token)).State!.Graph;
            var baseline = (await runtime.EditingAccess.ReadAsync(runtime.Context, before.Images[0], token)).Access!; armed = true;
            unknown = await runtime.Saves.SubmitAsync(Request(runtime, new(owner.DraftId, graph.Revision, baseline), DocumentSaveMode.ReplaceImage, before.Properties), token);
            Assert.False(unknown.IsComplete); Assert.Equal(2, publications); Assert.True(lost);
            Assert.True((await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph.IsDirty);
            Assert.Equal(EditingRequestOutcome.Closed, (await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, true, token)).Outcome);
            await runtime.DisposeAsync();
        }
        finally { await runtime.DisposeAsync(); }
        await using var reopened = await StandDocumentSaveRuntime.OpenAsync(options with { Fault = null }, NullLoggerFactory.Instance, token);
        await using var completion = new DocumentSaveCompletionViewModel(unknown.OperationId, reopened.Saves, new CompletionPrompt(),
            NullLogger<DocumentSaveCompletionViewModel>.Instance, unknown);
        await completion.RecoverCommand.ExecuteAsync().WaitAsync(token);
        Assert.Equal(unknown.Identities, completion.Result!.Identities); Assert.Equal(2, publications);
        Assert.False(completion.Result.IsComplete); Assert.NotNull(completion.Review);
        await completion.ContinueCommand.ExecuteAsync().WaitAsync(token);
        var exact = completion.Result!;
        Assert.True(exact.IsComplete); Assert.Equal(unknown.OperationId, exact.OperationId); Assert.Equal(unknown.Identities, exact.Identities); Assert.Equal(2, publications);
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task MetadataDeletionLostResponseKeepsArchiveBytesAndHistoricalSaveProofAfterReopen()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        bool lost = false; int deletions = 0;
        var options = Options() with
        {
            Fault = (point, _, ct) =>
        { ct.ThrowIfCancellationRequested(); if (point == StandSaveFaultPoint.ImageDeleteAfterPublish) { deletions++; if (!lost) { lost = true; throw new IOException(); } } return Task.CompletedTask; }
        };
        var history = new Dictionary<string, byte[]>(); DocumentImageDeletionRequest request; DocumentSaveResult imageSave; string historicalSave;
        var journal = new ProcessDocumentSaveJournal(options.WorkerExecutable, NullLogger<ProcessDocumentSaveJournal>.Instance, options.JournalRoot);
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            var seed = await Seed(runtime, token); var properties = (await runtime.Boundary.ReadPropertiesAsync(runtime.Context, seed.Identities!.DocumentId, token))!;
            using var import = runtime.Artifacts.RegisterImport(Fixture);
            imageSave = await runtime.Saves.SubmitAsync(new(Guid.NewGuid(), 1, runtime.Context, properties, new LocalDocumentSaveSource(import.Selection),
                new(DocumentSaveMode.NewImage, 1, properties.DocumentId, null, null, false, null, Draft(properties)), new(EditingOutputFormat.Pdf, [], []), [], null, []), token);
            Assert.True(imageSave.IsComplete); await Remember(options, history, token);
            historicalSave = JsonSerializer.Serialize(await journal.ReadAsync(imageSave.OperationId, token));
            var before = (await runtime.ImageDeletion.ReadAsync(runtime.Context, properties.DocumentId, token))!;
            request = new(Guid.NewGuid(), before, imageSave.Identities!.ImageId);
            var interaction = new DeletePrompt { Accept = false };
            await using (var cancel = new DocumentImageDeletionViewModel(runtime.ImageDeletion, request, interaction, NullLogger<DocumentImageDeletionViewModel>.Instance))
            { await cancel.DeleteCommand.ExecuteAsync(); Assert.Null(cancel.Result); Assert.Equal(0, deletions); }
            interaction.Accept = true;
            await using var model = new DocumentImageDeletionViewModel(runtime.ImageDeletion, request, interaction, NullLogger<DocumentImageDeletionViewModel>.Instance);
            await model.DeleteCommand.ExecuteAsync(); Assert.False(model.Result!.IsComplete); Assert.Equal(1, deletions);
            await model.DeleteCommand.ExecuteAsync(); Assert.Equal(1, deletions);
            var current = (await runtime.ImageDeletion.ReadAsync(runtime.Context, properties.DocumentId, token))!;
            Assert.Single(current.Images); Assert.Equal(before.MainImageId, current.MainImageId);
        }
        await using var reopened = await StandDocumentSaveRuntime.OpenAsync(options with { Fault = null }, NullLoggerFactory.Instance, token);
        var proof = await reopened.ImageDeletion.RecoverAsync(reopened.Context, request.OperationId, request.Original.Properties.DocumentId, request.ImageId, token);
        Assert.True(proof.IsComplete); proof.Receipt!.Validate(); Assert.True(proof.Receipt.Before.HasSameRevision(request.Original)); Assert.Equal(1, deletions);
        await using var recovery = new DocumentImageDeletionViewModel(reopened.ImageDeletion, request, new DeletePrompt(), NullLogger<DocumentImageDeletionViewModel>.Instance, proof);
        Assert.False(recovery.DeleteCommand.CanExecute(null)); await recovery.RecoverCommand.ExecuteAsync(); Assert.True(recovery.Result!.IsComplete);
        // The historical original save journal stays retained; its deleted image is intentionally not current probe authority.
        Assert.Equal(historicalSave, JsonSerializer.Serialize(await journal.ReadAsync(imageSave.OperationId, token)));
        foreach (var pair in history) Assert.Equal(pair.Value, await Hash(pair.Key, token));
    }

    [Fact]
    public async Task ReplacementReservationRequiresExactPublishedStandOwnerAndPreventsCloseAndOverlappingWrites()
    {
        var fixture = new EditingFixture(); var origin = new SimulatorDocumentContext(Guid.NewGuid(), 1);
        await using var registry = new DocumentEditingOwnerRegistry(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var owner = (await registry.GetOrOpenAsync(new(origin, fixture.Image), default)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content, NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await access.ReadAsync(origin, fixture.Image, default)).Access!; var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, baseline);
        var wrong = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveEditingReplacementAsync(source with { DraftId = Guid.NewGuid() }, default));
        Assert.Equal(DocumentSaveIssue.Conflict, wrong.Issue);
        var native = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveEditingReplacementAsync(source with { Baseline = baseline with { Origin = fixture.Origin } }, default));
        Assert.Equal(DocumentSaveIssue.CapabilityUnavailable, native.Issue);
        var lease = await registry.ReserveEditingReplacementAsync(source, default);
        Assert.Equal(EditingRequestOutcome.Busy, (await registry.CloseAsync(owner.Key, graph.Revision, true, default)).Outcome);
        var busy = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveEditingReplacementAsync(source, default)); Assert.Equal(DocumentSaveIssue.Busy, busy.Issue);
        await lease.DisposeAsync(); await lease.DisposeAsync();
        Assert.Equal(EditingRequestOutcome.Closed, (await registry.CloseAsync(owner.Key, graph.Revision, false, default)).Outcome);
        var missing = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveEditingReplacementAsync(source, default)); Assert.Equal(DocumentSaveIssue.Conflict, missing.Issue);
    }

    [DocumentSaveStandRuntimeTests.SaveStandFact]
    public async Task RevokedRightsAndStaleDestinationRefuseFullReplacementBeforeAnotherFilePublication()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        int publications = 0;
        var options = Options() with { Fault = (point, _, ct) => { ct.ThrowIfCancellationRequested(); if (point == StandSaveFaultPoint.CatalogPublished) publications++; return Task.CompletedTask; } };
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var seed = await Seed(runtime, token); var before = (await runtime.ImageDeletion.ReadAsync(runtime.Context, seed.Identities!.DocumentId, token))!;
        var owner = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, before.Images[0]), token)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
        graph = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), token)).State!.Graph;
        try
        {
            var baseline = (await runtime.EditingAccess.ReadAsync(runtime.Context, before.Images[0], token)).Access!;
            var captured = Request(runtime, new(owner.DraftId, graph.Revision, baseline), DocumentSaveMode.ReplaceImage, before.Properties);
            runtime.Boundary.ConfigureDirectory(options.Directory with { ActorEnabled = false });
            var denied = await runtime.Saves.SubmitAsync(captured, token); Assert.False(denied.IsComplete); Assert.Equal(1, publications);
            runtime.Boundary.ConfigureDirectory(options.Directory);
            using var import = runtime.Artifacts.RegisterImport(Fixture);
            var addition = await runtime.Saves.SubmitAsync(new(Guid.NewGuid(), 1, runtime.Context, before.Properties, new LocalDocumentSaveSource(import.Selection),
                new(DocumentSaveMode.NewImage, 1, before.Properties.DocumentId, null, null, false, null, Draft(before.Properties)), new(EditingOutputFormat.Pdf, [], []), [], null, []), token);
            Assert.True(addition.IsComplete); Assert.Equal(2, publications);
            var stale = await runtime.Saves.SubmitAsync(captured with { OperationId = Guid.NewGuid() }, token);
            Assert.False(stale.IsComplete); Assert.Equal(2, publications); Assert.Null(stale.Identities);
            Assert.True((await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph.IsDirty);
        }
        finally
        {
            runtime.Boundary.ConfigureDirectory(options.Directory);
            await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, true, token);
        }
    }

    private const string Fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
    private static StandDocumentSaveRuntimeOptions Options()
    {
        var scope = Guid.NewGuid().ToString("N"); var temp = Path.GetTempPath();
        return new(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), Path.Combine(temp, "docview-editing-" + scope),
            PrivateArchiveStageProtocol.StandLocalRoot, 1, 1, new(true, [new(1, true, false, [7])], [1, 2], [1]),
            Path.Combine(temp, "docview-save-simulator-" + scope), Path.Combine(temp, "docview-save-journal-" + scope), Path.Combine(temp, "docview-save-artifacts-" + scope));
    }
    private static DocumentPropertyDraft Draft(DocumentPropertySnapshot properties) => new(properties.Values, false, true,
        properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray());
    private static DocumentSaveRequest Request(StandDocumentSaveRuntime runtime, EditingDocumentSaveSource source, DocumentSaveMode mode, DocumentPropertySnapshot? destination) =>
        new(Guid.NewGuid(), 1, runtime.Context, destination, source, new(mode, 1, destination?.DocumentId,
            mode == DocumentSaveMode.ReplaceImage ? source.Baseline.Image.ImageId : null, null, mode == DocumentSaveMode.NewDocument, null, Draft(source.Baseline.Properties)),
            new(EditingOutputFormat.Pdf, [], []), [], null, mode == DocumentSaveMode.NewDocument ? [DocumentPropertyIssue.MissingCustomName] : []);
    private static async Task<DocumentSaveResult> Seed(StandDocumentSaveRuntime runtime, CancellationToken token)
    {
        var review = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, new(new(1, "", "", null, false, ""), false, true, [1, 2]), token);
        using var import = runtime.Artifacts.RegisterImport(Fixture);
        return await runtime.Saves.SubmitAsync(new(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(import.Selection),
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, review!.Validation.Candidate), new(EditingOutputFormat.Pdf, [], []), [], null, review.Validation.Confirmations), token);
    }
    private static async Task<byte[]> Hash(string path, CancellationToken token)
    { await using var stream = File.OpenRead(path); return await SHA256.HashDataAsync(stream, token); }
    private static async Task Remember(StandDocumentSaveRuntimeOptions options, Dictionary<string, byte[]> history, CancellationToken token)
    {
        using var catalog = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(options.CatalogRoot!, "catalog.bin"), token));
        foreach (var operation in catalog.RootElement.GetProperty("Operations").EnumerateArray())
        {
            var data = operation.GetProperty("Stage").GetProperty("Artifact");
            var artifact = new PrivateSaveArtifactDescriptor(data.GetProperty("Token").GetGuid(), data.GetProperty("Format").GetString() == "Pdf" ? "PDF" : "TIF",
                data.GetProperty("Pages").GetInt32(), data.GetProperty("Bytes").GetInt64(), data.GetProperty("Sha256").GetString()!);
            var path = PrivateArchiveCommitProtocol.Resolve(options.StandRoot, operation.GetProperty("OperationId").GetGuid(), artifact);
            if (!history.ContainsKey(path)) history.Add(path, await Hash(path, token));
        }
    }
    private sealed class DeletePrompt : IDocumentImageDeletionInteraction
    { internal bool Accept; public Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token) => Task.FromResult(Accept); }
    private sealed class CompletionPrompt : IDocumentSaveCompletionInteraction
    { public Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token) => Task.FromResult(true); }
}
