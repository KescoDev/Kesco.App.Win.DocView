using System.Collections.Immutable;
using System.Windows;
using DocView.Domain;
using DocView.Simulation;

namespace DocView.Presentation.Wpf;

/// <summary>Explicit --demo shell entries for A's independently simulated transports; never constructed for native startup.</summary>
/// <remarks>All captures belong to this private synthetic context and never use the active archive selection.
/// Titles state simulation; no mailbox, printer, fax server, archive write or B13 save callback is supplied.
/// Real finished producer bindings are separately verified and must replace synthetic preparation only with
/// configured native transport/audit authority. Scanner/folder import remains unavailable until its B13 consumer.</remarks>
internal static class DemoFeatureEntryComposition
{
    internal static FeatureEntryPoints Create() => new(Mail: Mail, Print: Print, Fax: Fax,
        MailHistory: owner => Label(MailFeatureFactory.CreateHistory(owner, 1, 1, new SimulatedMailConversations())));

    private static Window Mail(Window owner)
    {
        var selection = Selection(OutputTransport.Email);
        return Label(MailFeatureFactory.CreateComposer(owner, 1, [new("sender@example.invalid", "Тестовый отправитель")],
            [new("recipient@example.invalid", "Тестовый получатель")], selection, new SimulatedDeliveryAttemptStore(),
            new SimulatedMailPreparation(selection.Items.Select(item => item.CapturedFacts).ToImmutableArray(), [1, 2, 3]),
            new SimulatedMailTransport(new SimulatedDeliveryEndpoint())));
    }
    private static Window Print(Window owner)
    {
        var selection = Selection(OutputTransport.Print);
        var request = new PrintRequest(Guid.NewGuid(), 1, "SIMULATOR", 1, PrintOrientation.Portrait, PrintScale.Original,
            new(0, 0, 0, 0), true, [], selection);
        return Label(PrintFeatureFactory.Create(owner, request, new SimulatedDeliveryAttemptStore(),
            new SimulatedPrintPreparation(selection.Items.Select(item => item.CapturedFacts).ToImmutableArray()),
            new SimulatedPrintAdapter(new SimulatedDeliveryEndpoint())));
    }
    private static Window Fax(Window owner)
    {
        var row = new FaxSummary(1, 1, FaxDirection.Incoming, 0, false, false, false, DateTimeOffset.UnixEpoch,
            "Тестовый факс", "fixture.tif", "Симулятор", "Симулятор", Guid.NewGuid(), new(true, true, false, false, false));
        var workspace = new SimulatedFaxWorkspace(1, [row], new SimulatedDeliveryEndpoint());
        return Label(FaxFeatureFactory.Create(owner, new(1, 1, FaxDirection.Incoming, false), new SimulatedDeliveryAttemptStore(), workspace, workspace));
    }
    private static T Label<T>(T window) where T : Window
    { window.Title = "Тестовый режим — " + window.Title; return window; }
    private static OutputSelection Selection(OutputTransport transport)
    {
        var id = Guid.NewGuid(); var geometry = new EditingPageGeometry(300, 400, 72, 72, EditingCoordinateSpace.PdfPoints);
        var graph = new DocumentEditingState([new(Guid.NewGuid(), id, 0, geometry, new(0), geometry.Bounds)], EditingOutputFormat.Pdf).Snapshot();
        var rights = new OutputRights(false, transport == OutputTransport.Email, transport == OutputTransport.Print);
        var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.ImageFolder),
            Guid.NewGuid(), graph.Revision, true, rights, rights);
        return new(transport, "", [new(facts, true, new("Тестовое изображение", null, true, "fixture", true, 0, ""),
            OutputContentKind.Paged, graph, [new(id, 1)], OutputPageChoice.All, [])]);
    }
}
