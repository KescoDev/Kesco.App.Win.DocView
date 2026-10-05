using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Opt-in actual-worker tests of the marked private save stand; no SQL or native master calls.</summary>
public sealed class DocumentSaveStandRuntimeTests
{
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
