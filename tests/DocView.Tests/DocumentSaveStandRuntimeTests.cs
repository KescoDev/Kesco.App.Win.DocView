using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Opt-in actual-worker tests of the marked private save stand; no SQL or native master calls.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveStandRuntimeTests
{
    [SaveStandFact]
    public Task DesktopLostResponseReopensExactOperationAndRequiresNewApprovalWithoutRepublishing() => DesktopRecoveryAsync(false);

    [SaveStandFact]
    public Task DesktopPartialPersonsPrefixSurvivesRestartCancelStaleAndRevokedCompletion() => DesktopRecoveryAsync(true);

    [SaveStandFact]
    public Task DesktopConfirmedLinksPrefixIsNotReplayedWhenOnlyFaxRemains() => DesktopRecoveryAsync(true, true);

    private static async Task DesktopRecoveryAsync(bool personsPrefix, bool linksPrefix = false)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        var scope = Guid.NewGuid().ToString("N"); var temporary = Path.GetTempPath();
        const string fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
        byte[] hash;
        await using (var sourceFile = File.OpenRead(fixture)) hash = await System.Security.Cryptography.SHA256.HashDataAsync(sourceFile, token);
        var operation = Guid.NewGuid(); int publications = 0, persons = 0, faxes = 0, links = 0; bool cancelAttempt = false;
        var directory = new StandSaveDirectory(true, [new(1, true, false, [])], [1, 2], [1]);
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1, directory,
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope))
        {
            Fault = (point, id, _) =>
            {
                if (id != operation) return Task.CompletedTask; // Separate authorized link-target fixture, before recovery.
                if (point == StandSaveFaultPoint.CatalogPublished) { publications++; if (!personsPrefix) throw new IOException("Injected lost response"); }
                if (point == StandSaveFaultPoint.PersonsPublished) { persons++; if (personsPrefix && !linksPrefix && persons == 1) throw new IOException("Injected partial persons prefix"); }
                if (point == StandSaveFaultPoint.LinksPublished) { links++; if (linksPrefix && links == 1) throw new IOException("Injected confirmed links prefix"); }
                if (point == StandSaveFaultPoint.FaxPublished) faxes++;
                if (point == StandSaveFaultPoint.CompletionAttemptRecorded && cancelAttempt) { cancelAttempt = false; throw new OperationCanceledException("Injected cancellation after attempt capture"); }
                return Task.CompletedTask;
            }
        };
        DocumentSaveResult original;
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            ImmutableArray<DocumentSaveLink> originalLinks = [];
            if (linksPrefix)
            {
                using var targetSelection = runtime.Artifacts.RegisterImport(fixture);
                var targetRequest = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(targetSelection.Selection),
                    new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                        new(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1, 2])),
                    new(EditingOutputFormat.Pdf, [], []), [], null, [DocumentPropertyIssue.MissingCustomName]);
                var target = await runtime.Saves.SubmitAsync(targetRequest, token); Assert.True(target.IsComplete);
                var baseline = Assert.IsType<DocumentPropertySnapshot>(await runtime.Boundary.ReadPropertiesAsync(runtime.Context, target.Identities!.DocumentId, token));
                originalLinks = [new(new(runtime.Context, baseline.DocumentId), baseline, CatalogLinkDirection.Bases, null)];
            }
            var facts = new DocumentFaxSaveFacts(runtime.Context, 1, new(1001, true), 1, new(2026, 10, 5), null,
                "fixture@example.test", 1, "Sender", 2, "Recipient");
            var source = await runtime.FaxFixtures.RegisterAsync(Guid.NewGuid(), facts, fixture, token);
            var request = new DocumentSaveRequest(operation, 1, runtime.Context, null, source,
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                    new(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1, 2])),
                new(EditingOutputFormat.Pdf, [], []), originalLinks, facts.Fax, [DocumentPropertyIssue.MissingCustomName]);
            original = await runtime.Saves.SubmitAsync(request, token); Assert.False(original.IsComplete);
            var confirmed = (personsPrefix ? DocumentSaveRequiredSteps.PropertiesAndPersons : 0) | (linksPrefix ? DocumentSaveRequiredSteps.Links : 0);
            Assert.NotNull(original.Identities); Assert.Equal(confirmed, original.Completed);
        }
        await using var reopened = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var prompt = new DesktopPrompt(); await using var model = new DocumentSaveCompletionViewModel(operation, reopened.Saves, prompt,
            NullLogger<DocumentSaveCompletionViewModel>.Instance, original);
        Assert.Equal(original, model.Result); Assert.Equal(1, publications);
        await model.RecoverCommand.ExecuteAsync().WaitAsync(token); Assert.NotNull(model.Review);
        Assert.Equal(original.Completed, model.Result!.Completed); Assert.Equal(original.Identities, model.Result.Identities);
        Assert.Equal(0, prompt.Calls); Assert.Equal(0, faxes);
        await model.ContinueCommand.ExecuteAsync().WaitAsync(token); Assert.Equal(1, prompt.Calls); Assert.False(model.Result.IsComplete);
        Assert.Equal(1, publications); Assert.Equal(personsPrefix ? 1 : 0, persons); Assert.Equal(0, faxes);

        // Existing attempt-capture fault advances the private revision without applying any missing group.
        var stale = model.Review!;
        cancelAttempt = true;
        var cancelled = await reopened.Saves.ContinueCompletionAsync(new(Guid.NewGuid(), stale, []), token);
        Assert.False(cancelled.IsComplete); Assert.Equal(original.Completed, cancelled.Completed);
        var rejected = await reopened.Saves.ContinueCompletionAsync(new(Guid.NewGuid(), stale, []), token);
        Assert.False(rejected.IsComplete); Assert.Equal(original.Completed, rejected.Completed);
        prompt.Accept = true; prompt.OnApprove = () => reopened.Boundary.ConfigureDirectory(directory with { ActorEnabled = false });
        await model.ContinueCommand.ExecuteAsync().WaitAsync(token); Assert.False(model.Result!.IsComplete);
        Assert.Equal(original.Completed, model.Result.Completed); Assert.Null(model.Review);
        reopened.Boundary.ConfigureDirectory(directory); prompt.OnApprove = null;
        await model.RecoverCommand.ExecuteAsync().WaitAsync(token); cancelAttempt = true;
        await model.ContinueCommand.ExecuteAsync().WaitAsync(token); Assert.False(model.Result!.IsComplete);
        Assert.Equal(original.Completed, model.Result.Completed); Assert.Null(model.Review);
        await model.RecoverCommand.ExecuteAsync().WaitAsync(token); await model.ContinueCommand.ExecuteAsync().WaitAsync(token);
        Assert.True(model.Result!.IsComplete); Assert.False(model.Result.CanCheckpointNativeSource);
        Assert.Equal(original.Identities, model.Result.Identities); Assert.Equal(operation, model.Result.OperationId);
        Assert.Equal(1, publications); Assert.Equal(1, persons); Assert.Equal(1, faxes); Assert.Equal(linksPrefix ? 1 : 0, links);
        var before = prompt.Calls; await model.ContinueCommand.ExecuteAsync().WaitAsync(token); await model.RecoverCommand.ExecuteAsync().WaitAsync(token);
        Assert.Equal(before, prompt.Calls); Assert.Equal(1, publications); Assert.Equal(1, persons); Assert.Equal(1, faxes); Assert.Equal(linksPrefix ? 1 : 0, links);
        await using var finalSource = File.OpenRead(fixture); Assert.Equal(hash, await System.Security.Cryptography.SHA256.HashDataAsync(finalSource, token));
    }

    private sealed class DesktopPrompt : IDocumentSaveCompletionInteraction
    {
        public bool Accept; public int Calls; public Action? OnApprove;
        public Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; OnApprove?.Invoke(); return Task.FromResult(Accept); }
    }
    public sealed class SaveStandFactAttribute : FactAttribute
    {
        public SaveStandFactAttribute()
        { if (Environment.GetEnvironmentVariable("DOCVIEW_TEST_SAVE_STAND") != "1") Skip = "Explicit marked standalone archive/worker opt-in required."; }
    }

    [SaveStandFact]
    public async Task EditedAcquiredFaxSaveAllAssociatesExactSourceWithoutCheckpointingItsDirtyGraph()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = deadline.Token;
        var scope = Guid.NewGuid().ToString("N");
        var temporary = Path.GetTempPath();
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1,
            new(true, [new(1, true, false, [])], [1, 2], [1]),
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope));
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var facts = new DocumentFaxSaveFacts(runtime.Context, 1, new(1001, true), 1, new DateTime(2026, 10, 5, 12, 0, 0), null,
            "fixture@example.test", 1, "Sender", 2, "Recipient");
        var source = await runtime.FaxFixtures.RegisterAsync(Guid.NewGuid(), facts,
            @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf", token);
        var opened = await runtime.AcquisitionEditingOwners.GetOrOpenAsync(source, token);
        var owner = Assert.IsType<DocumentAcquisitionEditingOwner>(opened.Owner);
        var observed = await owner.ExecuteAsync(new ReadEditingState(), token);
        var edited = await owner.ExecuteAsync(new RotateEditingPages([observed.State!.Graph.Pages[0].Id], 1), token);
        Assert.True(edited.State!.Graph.IsDirty);
        var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null,
            new EditedAcquiredFaxDocumentSaveSource(owner.DraftId, edited.State.Graph.Revision, source),
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                new(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1, 2])),
            new(EditingOutputFormat.Pdf, [], []), [], facts.Fax, [DocumentPropertyIssue.MissingCustomName]);
        var result = await runtime.Saves.SubmitAsync(request, token);
        Assert.True(result.IsComplete); Assert.False(result.CanCheckpointNativeSource);
        var associated = await runtime.Boundary.ReadAsync(runtime.Context, 1, facts.Fax, token);
        Assert.Equal(result.Identities!.ImageId, associated!.AssociatedImageId);
        // Saving to the stand does not authorize native checkpoint/implicit acquisition cleanup.
        await Assert.ThrowsAsync<DocumentContentException>(async () => await runtime.DisposeAsync());
        var closed = await runtime.AcquisitionEditingOwners.CloseAsync(source, edited.State.Graph.Revision, true, token);
        Assert.Equal(EditingRequestOutcome.Closed, closed.Outcome);
    }

    [SaveStandFact]
    public async Task LostPublishedResponseUsesReadOnlyRecoveryThenExplicitCompletionWithoutSecondFileDispatch()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = deadline.Token;
        var scope = Guid.NewGuid().ToString("N");
        var temporary = Path.GetTempPath();
        var published = 0;
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1,
            new(true, [new(1, true, false, [])], [1, 2], [1]),
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope))
        {
            Fault = (point, _, _) =>
            {
                if (point == StandSaveFaultPoint.CatalogPublished) { published++; throw new IOException("Synthetic lost published response"); }
                return Task.CompletedTask;
            }
        };
        Guid operation;
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            using var selection = runtime.Artifacts.RegisterImport(@"C:\docView_migration\TestArchive\v1\0000\00000001.pdf");
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(selection.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                    new(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1, 2])),
                new(EditingOutputFormat.Pdf, [], []), [], null, [DocumentPropertyIssue.MissingCustomName]);
            var lost = await runtime.Saves.SubmitAsync(request, token);
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, lost.Outcome); Assert.False(lost.IsComplete);
            Assert.NotNull(lost.Identities);
            operation = request.OperationId;
        }
        await using var restarted = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var partial = await restarted.Saves.RecoverAsync(operation, token);
        Assert.False(partial.IsComplete); Assert.Equal(DocumentSaveIssue.FinalizationIncomplete, partial.Issue);
        var review = await restarted.Saves.ReadCompletionAsync(operation, token);
        Assert.Equal(DocumentSaveRequiredSteps.PropertiesAndPersons, review.Missing);
        var approval = new DocumentSaveCompletionApproval(Guid.NewGuid(), review, []);
        var complete = await restarted.Saves.ContinueCompletionAsync(approval, token);
        Assert.True(complete.IsComplete); Assert.False(complete.CanCheckpointNativeSource);
        var duplicate = await restarted.Saves.ContinueCompletionAsync(approval, token);
        Assert.Equal(complete.Identities, duplicate.Identities);
        Assert.Equal(1, published);
    }

    [SaveStandFact]
    public Task SubsetDesktopActualWorkerReplacesOnlyOriginalWithExactRemainder() => SubsetDesktopReplacementAsync(false);

    [SaveStandFact]
    public async Task SubsetDesktopUnknownFirstTransfersVerifiedStageAndReopensReadonlyWithoutRepublishing()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        const string fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
        byte[] before;
        await using (var input = File.OpenRead(fixture)) before = await System.Security.Cryptography.SHA256.HashDataAsync(input, token);
        var scope = Guid.NewGuid().ToString("N"); var temporary = Path.GetTempPath();
        var firstOperation = Guid.NewGuid(); var publications = new List<Guid>();
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1,
            new(true, [new(1, true, false, [])], [1], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
            Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope))
        {
            Fault = (point, operation, _) =>
            {
                if (point == StandSaveFaultPoint.CatalogPublished)
                { publications.Add(operation); if (operation == firstOperation) throw new IOException("Injected first response loss"); }
                return Task.CompletedTask;
            }
        };
        DocumentSaveIdentities originalIds;
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            using var source = runtime.Artifacts.RegisterImport(fixture);
            var input = new DocumentPropertyDraft(new(1, "", "", new(2026, 10, 6), false, ""), false, true, [1]);
            var review = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, input, token); Assert.NotNull(review);
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(source.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, review.Validation.Candidate),
                new(EditingOutputFormat.Pdf, [], []), [], null, review.Validation.Confirmations);
            var original = await runtime.Saves.SubmitAsync(request, token); Assert.True(original.IsComplete); originalIds = original.Identities!;
            var content = await ((IDocumentContentReader)runtime.Boundary).ReadAsync(runtime.Context, originalIds.DocumentId, token);
            var image = Assert.Single(content!.Images);
            var owner = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, image), token)).Owner!;
            var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            var access = (await runtime.EditingAccess.ReadAsync(runtime.Context, image, token)).Access!;
            var uncertain = await runtime.Saves.SubmitAsync(request with
            {
                OperationId = firstOperation,
                Source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, access),
                Selection = new(EditingOutputFormat.Pdf, [graph.Pages[0].Id], []) { RetainPageRemainder = true }
            }, token);
            Assert.False(uncertain.IsComplete); Assert.Equal(2, publications.Count); Assert.Equal(1, runtime.Remainders.PendingCount);
            Assert.Equal(EditingRequestOutcome.Closed, (await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, true, token)).Outcome);
            await runtime.DisposeAsync(); Assert.False(runtime.IsOperational);
        }
        await using var restarted = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        Assert.Contains(firstOperation, restarted.Remainders.PendingOperationIds);
        var observed = await restarted.Saves.RecoverAsync(firstOperation, token); Assert.False(observed.IsComplete);
        Assert.NotNull(observed.Identities); Assert.Equal(2, publications.Count);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => restarted.Remainders.ReadConfirmedAsync(firstOperation, token));
        var completion = await restarted.Saves.ReadCompletionAsync(firstOperation, token);
        var completed = await restarted.Saves.ContinueCompletionAsync(new(Guid.NewGuid(), completion, completion.RequiredConfirmations), token);
        Assert.True(completed.IsComplete); Assert.Equal(observed.Identities, completed.Identities); Assert.Equal(firstOperation, completed.OperationId);
        Assert.Equal(2, (await restarted.Remainders.ReadConfirmedAsync(firstOperation, token)).Artifact.Pages);
        await restarted.Remainders.DiscardAsync(firstOperation, token); Assert.Empty(restarted.Remainders.PendingOperationIds);
        Assert.Equal(2, publications.Count);
        var unchangedOriginal = await ((IDocumentContentReader)restarted.Boundary).ReadAsync(restarted.Context, originalIds.DocumentId, token);
        Assert.Equal(3, Assert.Single(unchangedOriginal!.Images).Pages);
        await using var unchanged = File.OpenRead(fixture); Assert.Equal(before, await System.Security.Cryptography.SHA256.HashDataAsync(unchanged, token));
    }

    [SaveStandFact]
    public Task SubsetDesktopUnknownSecondRestoresPinnedHandleReadonlyWithoutRepublishing() => SubsetDesktopReplacementAsync(true);

    /// <summary>Exercises actual encoded outputs and durable second ownership; the deterministic fault changes response delivery only.</summary>
    private static async Task SubsetDesktopReplacementAsync(bool loseSecond)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = deadline.Token;
        const string fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
        byte[] before;
        await using (var input = File.OpenRead(fixture)) before = await System.Security.Cryptography.SHA256.HashDataAsync(input, token);
        var scope = Guid.NewGuid().ToString("N"); var temporary = Path.GetTempPath();
        var publications = new List<Guid>(); var secondActive = false;
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1,
            new(true, [new(1, true, false, [])], [1], [1]),
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope))
        {
            Fault = (point, operation, _) =>
            {
                if (point == StandSaveFaultPoint.CatalogPublished)
                { publications.Add(operation); if (secondActive && loseSecond) throw new IOException("Injected second response loss"); }
                return Task.CompletedTask;
            }
        };
        Guid firstOperation; DocumentSaveIdentities originalIds, selectedIds; DocumentSaveResult second;
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            using var source = runtime.Artifacts.RegisterImport(fixture);
            var draft = new DocumentPropertyDraft(new(1, "", "", new(2026, 10, 6), false, ""), false, true, [1]);
            var creation = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, draft, token);
            Assert.NotNull(creation); Assert.True(creation.Validation.IsValid);
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(source.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, creation.Validation.Candidate), new(EditingOutputFormat.Pdf, [], []), [], null,
                creation.Validation.Confirmations);
            var original = await runtime.Saves.SubmitAsync(request, token); Assert.True(original.IsComplete, $"{original.Outcome}/{original.Phase}/{original.Issue}"); originalIds = original.Identities!;
            var content = await ((IDocumentContentReader)runtime.Boundary).ReadAsync(runtime.Context, originalIds.DocumentId, token);
            var image = Assert.Single(content!.Images); Assert.Equal(3, image.Pages);
            var access = (await runtime.EditingAccess.ReadAsync(runtime.Context, image, token)).Access!;
            var owner = (await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, image), token)).Owner!;
            var graph = (await owner.ExecuteAsync(new ReadEditingState(), token)).State!.Graph;
            graph = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), token)).State!.Graph;
            firstOperation = Guid.NewGuid();
            var selected = await runtime.Saves.SubmitAsync(request with
            {
                OperationId = firstOperation,
                Source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, access),
                Selection = new(EditingOutputFormat.Pdf, [graph.Pages[0].Id], []) { RetainPageRemainder = true }
            }, token);
            Assert.True(selected.IsComplete); selectedIds = selected.Identities!; Assert.NotEqual(originalIds.DocumentId, selectedIds.DocumentId);
            var retained = await runtime.Remainders.ReadConfirmedAsync(firstOperation, token); Assert.Equal(2, retained.Artifact.Pages);
            var review = await runtime.RemainderReplacement.ReviewAsync(firstOperation, token);
            Assert.Equal(originalIds.DocumentId, review.Request.Intent.DocumentId); Assert.Equal(originalIds.ImageId, review.Request.Intent.ImageId);
            // Existing source owner exclusion is enforced before any second dispatch.
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => runtime.RemainderReplacement.SubmitAsync(review, token));
            Assert.False(runtime.RemainderReplacement.HasSubmitted(firstOperation)); Assert.Equal(2, publications.Count);
            var closed = await runtime.EditingOwners.CloseAsync(owner.Key, graph.Revision, true, token); Assert.Equal(EditingRequestOutcome.Closed, closed.Outcome);
            review = await runtime.RemainderReplacement.ReviewAsync(firstOperation, token); secondActive = true;
            second = await runtime.RemainderReplacement.SubmitAsync(review, token);
            Assert.NotEqual(firstOperation, second.OperationId); Assert.Equal(3, publications.Count);
            if (loseSecond) { Assert.False(second.IsComplete); Assert.Equal(1, runtime.Remainders.PendingCount); }
            else { Assert.True(second.IsComplete); await runtime.Remainders.DiscardAsync(firstOperation, token); Assert.Equal(0, runtime.Remainders.PendingCount); }
        }
        await using var restarted = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        if (loseSecond)
        {
            Assert.True(restarted.RemainderReplacement.HasSubmitted(firstOperation));
            var prompt = new SubsetSecondPrompt(restarted);
            await using var decision = new DocumentSaveRemainderViewModel(firstOperation, restarted.Remainders,
                NullLogger<DocumentSaveRemainderViewModel>.Instance, replacement: restarted.RemainderReplacement, replacementInteraction: prompt);
            await decision.LoadCommand.ExecuteAsync().WaitAsync(token); Assert.True(decision.SecondSubmitted);
            await decision.RecoverCommand.ExecuteAsync().WaitAsync(token); var observed = decision.SecondResult!;
            Assert.False(observed.IsComplete); Assert.Equal(second.OperationId, observed.OperationId); Assert.Equal(originalIds, observed.Identities);
            Assert.False(decision.ApplyCommand.CanExecute(null)); Assert.True(decision.CompleteSecondCommand.CanExecute(null));
            await decision.CompleteSecondCommand.ExecuteAsync().WaitAsync(token); Assert.False(decision.Resolved);
            Assert.Contains(firstOperation, restarted.Remainders.PendingOperationIds);
            Assert.Equal(2, (await restarted.Remainders.ReadConfirmedAsync(firstOperation, token)).Artifact.Pages); Assert.Equal(3, publications.Count);
            prompt.Accept = true; await decision.CompleteSecondCommand.ExecuteAsync().WaitAsync(token);
            observed = decision.SecondResult!;
            Assert.True(observed.IsComplete); Assert.Equal(second.OperationId, observed.OperationId); Assert.Equal(originalIds, observed.Identities);
            Assert.True(decision.Resolved); Assert.Equal(2, prompt.Reviews); Assert.Equal(3, publications.Count);
            Assert.Equal(0, restarted.Remainders.PendingCount); Assert.False(decision.CompleteSecondCommand.CanExecute(null));
            Assert.DoesNotContain(firstOperation, restarted.Remainders.PendingOperationIds);
        }
        var savedOriginal = await ((IDocumentContentReader)restarted.Boundary).ReadAsync(restarted.Context, originalIds.DocumentId, token);
        var savedSelected = await ((IDocumentContentReader)restarted.Boundary).ReadAsync(restarted.Context, selectedIds.DocumentId, token);
        Assert.Equal(2, Assert.Single(savedOriginal!.Images).Pages); Assert.Equal(1, Assert.Single(savedSelected!.Images).Pages);
        Assert.Equal(3, publications.Count);
        await using var unchanged = File.OpenRead(fixture); Assert.Equal(before, await System.Security.Cryptography.SHA256.HashDataAsync(unchanged, token));
    }

    /// <summary>Deterministic desktop approval port using the actual stand completion service; refusal performs no mutation.</summary>
    private sealed class SubsetSecondPrompt(StandDocumentSaveRuntime runtime) : IDocumentSaveRemainderReplacementInteraction
    {
        internal bool Accept; internal int Reviews;
        public bool CanCompleteSecond => true;
        public Task<bool> ConfirmAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token) => throw new InvalidOperationException("Image resubmit is forbidden here.");
        public async Task CompleteSecondAsync(DocumentSaveResult original, CancellationToken token)
        {
            var review = await runtime.Saves.ReadCompletionAsync(original.OperationId, token); Reviews++;
            Assert.Equal(original.OperationId, review.OperationId); if (!Accept) return;
            var result = await runtime.Saves.ContinueCompletionAsync(new(Guid.NewGuid(), review, review.RequiredConfirmations), token);
            Assert.True(result.IsComplete); Assert.Equal(original.Identities, result.Identities);
        }
    }

    [SaveStandFact]
    public async Task ActualWorkerNewPrintedReplacementAndRestartRecoveryPreserveSourceAndProvenance()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = deadline.Token;
        var fixture = @"C:\docView_migration\TestArchive\v1\0000\00000001.pdf";
        byte[] before;
        await using (var initial = File.OpenRead(fixture)) before = await System.Security.Cryptography.SHA256.HashDataAsync(initial, token);
        var scope = Guid.NewGuid().ToString("N");
        var temporary = Path.GetTempPath();
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), PrivateArchiveStageProtocol.StandLocalRoot, 1, 1,
            new(true, [new(1, true, false, [7])], [1, 2], [1]),
            Path.Combine(temporary, "docview-save-simulator-" + scope), Path.Combine(temporary, "docview-save-journal-" + scope),
            Path.Combine(temporary, "docview-save-artifacts-" + scope));
        Guid lastOperation;
        DocumentSaveIdentities identities;
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            var input = new DocumentPropertyDraft(new(1, "", "", DateOnly.FromDateTime(DateTime.Now), false, ""), false, true, [1, 2]);
            var review = await runtime.CreationReview.ReviewAsync(Guid.NewGuid(), 1, input, token);
            Assert.NotNull(review); Assert.True(review.Validation.IsValid);
            using var selection = runtime.Artifacts.RegisterImport(fixture);
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, runtime.Context, null, new LocalDocumentSaveSource(selection.Selection),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, review.Validation.Candidate),
                new(EditingOutputFormat.Pdf, [], []), [], null, review.Validation.Confirmations);
            var saved = await runtime.Saves.SubmitAsync(request, token);
            Assert.True(saved.IsComplete); Assert.False(saved.CanCheckpointNativeSource);
            Assert.Equal(DocumentSaveBackend.SimulatorArchive, saved.Backend);
            identities = saved.Identities!;
            // Extend the real archived draft so even a one-page input has a nonempty SavePart remainder.
            var content = await ((IDocumentContentReader)runtime.Boundary).ReadAsync(runtime.Context, identities.DocumentId, token);
            var image = Assert.Single(content!.Images);
            var access = await runtime.EditingAccess.ReadAsync(runtime.Context, image, token);
            Assert.NotNull(access.Access);
            var opened = await runtime.EditingOwners.GetOrOpenAsync(new(runtime.Context, image), token);
            var owner = Assert.IsType<DocumentEditingOwner>(opened.Owner);
            using var extra = runtime.Artifacts.RegisterImport(fixture);
            var graph = await owner.ExecuteAsync(new InsertEditingPages(extra.Selection, [0]), token);
            Assert.NotNull(graph.State);
            var split = request with
            {
                OperationId = Guid.NewGuid(),
                Source = new EditingDocumentSaveSource(owner.DraftId, graph.State.Graph.Revision, access.Access),
                Selection = new(EditingOutputFormat.Pdf, [graph.State.Graph.Pages[0].Id], []) { RetainPageRemainder = true }
            };
            var selected = await runtime.Saves.SubmitAsync(split, token);
            Assert.True(selected.IsComplete);
            var remainder = await runtime.Remainders.ReadConfirmedAsync(selected.OperationId, token);
            Assert.Equal(graph.State.Graph.Pages.Length - 1, remainder.Artifact.Pages);
            await using (var copy = await runtime.Remainders.OpenIndependentCopyAsync(selected.OperationId, token))
                Assert.Equal(remainder.Artifact.Pages, copy.PageCount);
            await runtime.Remainders.DiscardAsync(selected.OperationId, token);
            Assert.Equal(0, runtime.Remainders.PendingCount);
            var close = await runtime.EditingOwners.CloseAsync(owner.Key, graph.State.Graph.Revision, true, token);
            Assert.Equal(EditingRequestOutcome.Closed, close.Outcome);
            DocumentSaveResult? printed = null;
            for (var i = 0; i < 2; i++)
            {
                var target = await runtime.Boundary.ReadPropertiesAsync(runtime.Context, identities.DocumentId, token);
                Assert.NotNull(target);
                using var nextSelection = runtime.Artifacts.RegisterImport(fixture);
                var next = request with
                {
                    OperationId = Guid.NewGuid(),
                    Source = new LocalDocumentSaveSource(nextSelection.Selection),
                    DestinationBaseline = target,
                    Intent = new(DocumentSaveMode.PrintedForm, 1, identities.DocumentId, null, 7, false, null,
                        new(target.Values, false, true, target.Persons.Where(p => p.Position == 0).Select(p => p.PersonId).ToImmutableArray()))
                };
                var observed = await runtime.Saves.SubmitAsync(next, token);
                Assert.True(observed.IsComplete);
                if (printed is not null) Assert.NotEqual(printed.Identities!.ImageId, observed.Identities!.ImageId);
                printed = observed;
            }
            lastOperation = printed!.OperationId;
            identities = printed.Identities!;
        }
        await using (var restarted = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        {
            var observed = await restarted.Saves.RecoverAsync(lastOperation, token);
            Assert.True(observed.IsComplete); Assert.Equal(identities, observed.Identities);
            Assert.Equal(DocumentSaveBackend.SimulatorArchive, observed.Backend);
            Assert.False(observed.CanCheckpointNativeSource);
            var facts = await restarted.ImageDeletion.ReadAsync(restarted.Context, identities.DocumentId, token);
            Assert.NotNull(facts);
            var deletion = new DocumentImageDeletionRequest(Guid.NewGuid(), facts, identities.ImageId);
            var removed = await restarted.ImageDeletion.DeleteAsync(deletion, token);
            Assert.True(removed.IsComplete);
            var recovered = await restarted.ImageDeletion.RecoverAsync(restarted.Context, deletion.OperationId,
                identities.DocumentId, identities.ImageId, token);
            Assert.True(recovered.IsComplete);
            Assert.Equal(removed.Receipt!.OperationId, recovered.Receipt!.OperationId);
            Assert.Equal(removed.Receipt.ImageId, recovered.Receipt.ImageId);
            Assert.Equal(removed.Receipt.DeletedAt, recovered.Receipt.DeletedAt);
            Assert.True(removed.Receipt.Before.Properties.HasSameRevision(recovered.Receipt.Before.Properties));
            Assert.True(removed.Receipt.After.Properties.HasSameRevision(recovered.Receipt.After.Properties));
            Assert.Equal(removed.Receipt.Before.Images.ToArray(), recovered.Receipt.Before.Images.ToArray());
            Assert.Equal(removed.Receipt.After.Images.ToArray(), recovered.Receipt.After.Images.ToArray());
            var current = await ((IDocumentContentReader)restarted.Boundary).ReadAsync(restarted.Context, identities.DocumentId, token);
            Assert.DoesNotContain(current!.Images, image => image.ImageId == identities.ImageId);
            Assert.NotEmpty(current.Images);
        }
        await using var original = File.OpenRead(fixture);
        Assert.Equal(before, await System.Security.Cryptography.SHA256.HashDataAsync(original, token));
        // Durable evidence is deliberately retained; never remove unknown/committed catalog files as test cleanup.
    }
}
