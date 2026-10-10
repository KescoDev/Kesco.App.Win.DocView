using System.IO;
using System.Reflection;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static async Task WebCase()
    {
        await using var broker = new WebSelectionBroker(Refuse<IWebSelectionValidator>());
        await using var session = broker.Create(new(LookupKind.Person, true, 0, null, null));
        var reservation = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        reservation.Start(); int port = ((System.Net.IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop();
        await using var listener = new DocView.Infrastructure.LoopbackWebSelectionListener(port, NullLogger<DocView.Infrastructure.LoopbackWebSelectionListener>.Instance);
        listener.Start();
        var endpoint = listener.Register(session, new Uri("https://synthetic.invalid/"));
        await Case("web-selector-unstarted-browser", "WebSelectionWindow", session, endpoint, NullLogger.Instance);

    }
    private static async Task ExtraCases()
    {
        var facts = SaveFacts();
        var artifact = new DocumentSaveArtifact(Guid.NewGuid(), EditingOutputFormat.Pdf, 3, 128, new string('0', 64));
        var content = new DocumentSaveProbe(new(11, 12), 1, artifact, true, DocumentSaveRequiredSteps.None,
            DocumentSaveBackend.SimulatorArchive, facts.Images[0], 12, facts.Properties);
        var review = new DocumentSaveCompletionReview(Guid.NewGuid(), facts.Origin, 1, content,
            DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveMode.NewImage, Guid.NewGuid(),
            new(facts.Properties.Values, true, false, [1]), [], null);
        await Case("completion-partial", "DocumentSaveCompletionConfirmationWindow", review);
        await Case("completion-warning", "DocumentSaveCompletionConfirmationWindow", review with { RequiredConfirmations = [DocumentPropertyIssue.CountryMismatch] });
        await Case("news-unavailable", "StartupNewsWindow", null, (IReadOnlySet<string>)new HashSet<string>(), NullLogger.Instance);
        var choices = Own(new LegacyLaunchChoiceViewModel((_, _) => Task.FromResult(new LegacyLaunchChoicePage(
            [new(11, LongName, "Synthetic type", "001", new(2026, 10, 10))], false)), (_, _) => Task.FromResult(true), true, false));
        await Case("legacy-choice-long", "LegacyLaunchChoiceWindow", choices);
        var external = Own(new ExternalContextProjection(new(LegacyWorkspaceContext.SystemFolder),
            (_, _) => Task.FromResult(new ExternalContextPage([new(LongName, "Synthetic")], "Synthetic", false)),
            (_, _, _) => throw new InvalidOperationException("No opening external files in visual proof.")));
        await Case("external-folders-long", "ExternalFoldersWindow", external, "Synthetic external folders", null);
        var foundStore = new DocView.Simulation.SimulatedFoundSearchStore([]);
        var found = Own(new FoundSearchViewModel(new(foundStore, NullLogger<FoundSearchService>.Instance)));
        await Case("found-empty", "FoundSearchWindow", found);
        var origins = (IReadOnlySet<string>)new HashSet<string>();
        var properties = new DocumentPropertyService(Refuse<IDocumentPropertyStore>(), NullLogger<DocumentPropertyService>.Instance);
        var creationService = new ElectronicFormCreationService(Refuse<IElectronicFormCreationReader>(), properties,
            Refuse<IElectronicFormCreationPolicy>(), NullLogger<ElectronicFormCreationService>.Instance);
        await Case("electronic-form-read-unavailable", "ElectronicFormWorkflowWindow", origins, NullLogger.Instance, false, null,
            (Func<IElectronicFormCreationInteraction, ElectronicFormCreationViewModel>)(interaction => new(creationService, interaction, null, true, null, origins,
                NullLogger<ElectronicFormCreationViewModel>.Instance)),
            (Func<int, CancellationToken, Task>)((_, _) => throw new InvalidOperationException("No select.")),
            (Func<int, CancellationToken, Task>)((_, _) => Task.CompletedTask), null);

        // Public review contract metadata is enough; protected host source is never read.
        var draftConstructor = typeof(EditingDraftReview).GetConstructors().Single();
        foreach (bool canSave in new[] { false, true })
        {
            var draft = (EditingDraftReview)draftConstructor.Invoke(draftConstructor.GetParameters().Select(p =>
                p.ParameterType == typeof(bool) ? (object)canSave : p.ParameterType.IsEnum ? Enum.GetValues(p.ParameterType).GetValue(0) :
                p.ParameterType == typeof(Guid) ? Guid.NewGuid() : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray());
            await Case("draft-can-save-" + canSave, "EditingDraftWindow", draft);
        }
        // Reuse the existing isolated subset fixture without changing VM state.
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        var fixtureType = typeof(DocView.Tests.DocumentSaveSubsetDesktopTests).GetNestedType("PreparedSubset", BindingFlags.NonPublic)!;
        var opened = (Task)fixtureType.GetMethod("OpenAsync", flags)!.Invoke(null, [true, true, true])!;
        await opened;
        await using var fixture = (IAsyncDisposable)opened.GetType().GetProperty("Result")!.GetValue(opened)!;
        var remainders = (DocumentSaveRemainders)fixtureType.GetField("Remainders", flags)!.GetValue(fixture)!;
        var operation = (Guid)fixtureType.GetField("Operation", flags)!.GetValue(fixture)!;
        var remainder = await remainders.ReadConfirmedAsync(operation, default);
        var baseline = remainder.Source.Baseline;
        var request = new DocumentSaveRequest(Guid.NewGuid(), 1, baseline.Origin, baseline.Properties,
            new PreparedRemainderDocumentSaveSource(operation, remainder.Artifact, baseline),
            new(DocumentSaveMode.ReplaceImage, 1, baseline.Image.DocumentId, baseline.Image.ImageId, null, false, null,
                new(baseline.Properties.Values, true, false, [1])),
            new(remainder.Artifact.Format, [], []), [], null, []);
        request.Validate();
        await Case("remainder-fresh-confirmation", "DocumentSaveRemainderConfirmationWindow", new DocumentSaveRemainderReplacementReview(remainder, request, true));
        var copy = await remainders.OpenIndependentCopyAsync(operation, default);
        var model = Own(new DocumentDetachedCopyViewModel(copy, NullLogger<DocumentDetachedCopyViewModel>.Instance));
        await model.LoadCommand.ExecuteAsync(); model.AcceptOwnership();
        await Case("detached-copy-ready", "DocumentDetachedCopyWindow", model, NullLoggerFactory.Instance);
    }

    private static async Task ContentCase()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var fixtureType = typeof(DocView.Tests.DocumentViewerContentTests).GetNestedType("Fixture", BindingFlags.NonPublic)!;
        var fixture = Activator.CreateInstance(fixtureType, flags, null, [], null)!;
        var catalog = (DocumentContentCatalog)fixtureType.GetField("Catalog", flags)!.GetValue(fixture)!;
        var preview = new PreviewViewModel(catalog);
        var details = new DocumentDetails(1, LongName, "Synthetic type", "001", null, "", 0, 10, default, default);
        var model = Own(new DocumentWindowViewModel(new WorkDocumentContext(new(1)), 1, preview, (_, _, _) => Task.FromResult<DocumentDetails?>(details)));
        await Case("document-viewer-and-thumbnails", "DocumentWindow", model, null, null, NullLogger.Instance);
    }
}
