using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Actual B18 consumer → capture-only requisites → B13 private fax association, without SQL or a device.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveFaxCompositionTests
{
    [Fact]
    public async Task ReviewedFaxDispatchesOnceAssociatesOriginalAndRetainsSource()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var token = deadline.Token;
        string scope = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
        string inputPath = Path.Combine(temporary, "docview-fax-fixture-" + scope + ".tif");
        FixtureCorpus.WriteTiff(inputPath, 64, 96, 2);
        byte[] before = SHA256.HashData(await File.ReadAllBytesAsync(inputPath, token));
        int publications = 0;
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), Path.Combine(temporary, "docview-save-archive-" + scope), 1, 1,
            new(true, [new(1, true, false, [])], [1, 2], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
            Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope))
        { Fault = (point, _, _) => { if (point == StandSaveFaultPoint.CatalogPublished) publications++; return Task.CompletedTask; } };
        await using var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token);
        var fax = new DocumentSaveFax(1001, true);
        var facts = new DocumentFaxSaveFacts(runtime.Context, 1, fax, 1, new(2026, 10, 5, 12, 0, 0), null,
            "fixture@example.invalid", 1, "Sender", 2, "Recipient");
        var source = await runtime.FaxFixtures.RegisterAsync(Guid.NewGuid(), facts, inputPath, token);
        Guid operation = Guid.NewGuid();
        var services = new DocumentSaveDialogServices(runtime.CreationTypes, MessageRequired: true)
        { AcquiredFaxSource = source, CaptureFaxOperationId = operation };
        var input = new DocumentPropertyDraft(new(1, "", "", new(2026, 10, 5), false, ""), false, true, []);
        DocumentSaveRequest request;
        await using (var model = new DocumentSaveViewModel(runtime.CreationReview, runtime.Saves, new Interaction(),
            1, 1, runtime.Context, DocumentSaveBackend.SimulatorArchive, input, services, NullLogger<DocumentSaveViewModel>.Instance))
        {
            await model.LoadDefaultsCommand.ExecuteAsync().WaitAsync(token);
            await model.RefreshTypeCommand.ExecuteAsync().WaitAsync(token);
            await model.ReviewRequisitesCommand.ExecuteAsync().WaitAsync(token);
            Assert.True(model.RequisitesAccepted, model.Status);
            await model.SaveCommand.ExecuteAsync().WaitAsync(token);
            Assert.Equal(DocumentSaveDialogState.Captured, model.State); Assert.Null(model.Result);
            request = Assert.IsType<DocumentSaveRequest>(model.CapturedRequest);
            Assert.Equal(operation, request.OperationId); Assert.Equal(source, request.Source); Assert.Equal(fax, request.Fax);
            Assert.Equal(0, publications);
        }
        var row = new FaxSummary(1001, 1, FaxDirection.Incoming, 0, false, false, false, DateTimeOffset.UnixEpoch,
            "fixture", "fixture.tif", "Sender", "Recipient", Guid.NewGuid(), new(true, false, true, false, false));
        var workspace = new SimulatedFaxWorkspace(1, [row], new SimulatedDeliveryEndpoint());
        var workflow = new FaxSaveWorkflow(workspace, runtime.Saves);
        var result = await workflow.SaveAsync(request, token);
        Assert.True(result.IsComplete, $"{result.Outcome}/{result.Issue}/{result.Phase}");
        Assert.False(result.CleanupRequired); Assert.False(result.CanCheckpointNativeSource);
        Assert.True((result.Completed & DocumentSaveRequiredSteps.FaxAssociation) != 0);
        var associated = await ((IDocumentFaxSaveFactsReader)runtime.Boundary).ReadAsync(runtime.Context, 1, fax, token);
        Assert.Equal(result.Identities!.ImageId, associated!.AssociatedImageId);
        _ = await workflow.SaveAsync(request, token); // Same identity cannot dispatch even if UI row has not refreshed.
        var recovered = await runtime.Saves.RecoverAsync(operation, token);
        Assert.True(recovered.IsComplete); Assert.Equal(result.Identities, recovered.Identities); Assert.Equal(1, publications);
        Assert.Equal(before, SHA256.HashData(await File.ReadAllBytesAsync(inputPath, token)));
        workspace.Replace(row with { Saved = true });
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.SaveAsync(request with { OperationId = Guid.NewGuid() }, token));
        Assert.Equal(1, publications);
    }

    private sealed class Interaction : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Registered fax cannot be substituted.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
    }
}
