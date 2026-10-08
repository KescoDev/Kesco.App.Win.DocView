using System.Collections.Immutable;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static readonly DocumentReadContext Scope = new DocumentNodeContext(1);
    private static readonly DateTime AuditAt = new(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc);
    private static DocumentPropertySnapshot PropertySnapshot() => new(1, 1, new(1, LongName[..100], "Т-001", new(2026, 10, 3), false, LongName), new DateTime(2026, 10, 3), 1, 1, AuditAt, AuditAt,
        [new(1, 11, 0, 1, AuditAt, false), new(2, 12, 1, 1, AuditAt, true)], [], false, true, 0, DocumentPropertyFields.All);

    private static async Task MetadataCases()
    {
        var ports = new MetadataPorts(); var archive = new SimulatedArchiveReader();
        var history = Own(new WorkHistoryViewModel(new WorkHistory(new WorkBatchService(archive, NullLogger<WorkBatchService>.Instance))));
        var model = Own(new DocumentPropertiesViewModel(new(ports, NullLogger<DocumentPropertyService>.Instance), ports, Scope, 1,
            NullLogger<DocumentPropertiesViewModel>.Instance, history, new(ports, NullLogger<SimilarDocumentService>.Instance), ports, new(ports, NullLogger<DocumentPropertyPersonsService>.Instance), ports));
        var type = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentPropertiesWindow", true)!;
        var logger = typeof(NullLogger<>).MakeGenericType(type).GetField("Instance")!.GetValue(null)!;
        await Case("properties-view", "DocumentPropertiesWindow", model, logger);
        await Case("rights", "DocumentRightsWindow", Own(new DocumentRightsViewModel(new(new RightsReader(), NullLogger<DocumentRightsService>.Instance), Scope, 1, NullLogger<DocumentRightsViewModel>.Instance)));
        foreach (var issue in new[] { DocumentPropertyIssue.MissingCustomName, DocumentPropertyIssue.FutureDate, DocumentPropertyIssue.MissingNumber, DocumentPropertyIssue.NumberWithoutDigits, DocumentPropertyIssue.SinglePerson, DocumentPropertyIssue.CountryMismatch })
            await Case("property-warning-" + issue, "DocumentPropertyDecisionWindow", issue);
        var original = PropertySnapshot(); var draft = new DocumentPropertyDraft(original.Values, true, false, [11]); var facts = new DocumentPropertyFacts(1, true, false, true);
        var review = new DocumentPropertyReview(Scope, original, draft, facts, DocumentPropertyRules.Review(original, draft, facts, new(2026, 10, 8)));
        var similar = Own(new SimilarDocumentsViewModel(new(ports, NullLogger<SimilarDocumentService>.Instance), review, NullLogger.Instance, default));
        await similar.LoadCommand.ExecuteAsync();
        if (!similar.Loaded) throw new InvalidOperationException("Synthetic similar documents did not load.");
        await Case("similar", "SimilarDocumentsWindow", similar);
        await Case("link-role", "DocumentLinkRoleWindow", original, original with { DocumentId = 2, PersistedDate = AuditAt.AddDays(1) });
        var browser = FixtureCatalog();
        var anchor = new Button { Content = "Тестовый владелец" }; var owner = new Window { Content = anchor, Width = 300, Height = 120 }; owner.Show();
        try { await Case("links-empty", "DocumentLinksWindow", Own(new DocumentLinkPopupViewModel(browser, new CatalogDocumentContext(CatalogPath.Root, new(1, CatalogGrouping.None)), 1001)), anchor, null, null, null, false); }
        finally { owner.Close(); }
        if (ports.Writes != 0) throw new InvalidOperationException("Unexpected synthetic mutation.");
    }

    private sealed class RightsReader : IDocumentRightsReader
    {
        public Task<DocumentRightsPage?> ReadAsync(DocumentReadContext context, int id, PageRequest page, CancellationToken token) => Task.FromResult<DocumentRightsPage?>(new([new(1, LongName, true), new(2, "Тестовый получатель", false)], false));
    }

    /// <summary>Public in-memory read ports; mutations counted and refused, never forwarded to external services.</summary>
    private sealed class MetadataPorts : IDocumentPropertyStore, IDocumentPropertyPersonsReader, ISimilarDocumentReader, IDocumentPropertyInteraction, IDocumentSimilarityInteraction, IDocumentPropertySelectionInteraction
    {
        internal int Writes;
        public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<DocumentPropertySnapshot?>(PropertySnapshot());
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => Task.FromResult<DocumentPropertyFacts?>(new(1, true, false, true));
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) { Writes++; throw new InvalidOperationException("Unexpected mutation."); }
        public Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int id, DateOnly? date, ImmutableArray<DocumentPropertyPersonIdentity> persons, PageRequest page, CancellationToken token) => Task.FromResult<DocumentPropertyPersonPage?>(new(persons.Select(x => new DocumentPropertyPersonDisplay(x.PersonId, x.Position, x.Locked, LongName, true)).ToImmutableArray(), false));
        public Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token) => Task.FromResult<SimilarDocumentPage?>(new([new(2, 1, LongName[..100], "Тестовый тип", "Т-002", new(2026, 10, 3), LongName, false)], false));
        public Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token) => Task.FromResult(DocumentPropertyChoice.Cancel);
        public Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel model, CancellationToken token) => Task.FromResult(new SimilarDocumentDecision(SimilarDocumentChoice.Cancel));
        public Task<LookupEntry?> ChooseTypeAsync(int id, CancellationToken token) => Task.FromResult<LookupEntry?>(null);
        public Task<ImmutableArray<int>?> ChoosePersonsAsync(ImmutableArray<int> ids, CancellationToken token) => Task.FromResult<ImmutableArray<int>?>(null);
        public Task ShowRightsAsync(DocumentReadContext context, int id, CancellationToken token) => Task.CompletedTask;
        public Task OpenDocumentAsync(DocumentReadContext context, int id, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentPropertyLabels> ReadLabelsAsync(DocumentPropertySnapshot original, int typeId, CancellationToken token) => Task.FromResult(new DocumentPropertyLabels(LongName, "Синтетический создатель", "Синтетический редактор"));
    }

    private static async Task PaneCases()
    {
        var archive = new SimulatedArchiveReader();
        foreach (bool selected in new[] { false, true })
        {
            var messages = Own(new MessageViewModel(new(archive, NullLogger<MessageBrowser>.Instance)));
            if (selected) await messages.SelectAsync(new(1, 10), 1001);
            var paneType = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.MessagePane", true)!;
            var pane = (FrameworkElement)Activator.CreateInstance(paneType, BindingFlags.Instance | BindingFlags.NonPublic, null, [messages, (Func<Func<Task>, Task>)(action => action())], null)!;
            await Pane("messages-" + selected, pane);
        }
        var browser = FixtureCatalog(); var found = new SimulatedFoundSearchStore([]);
        var results = new SearchResultsBrowser(new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore>(), []), NullLogger<SearchResultsBrowser>.Instance);
        await Case("document-picker-empty", "SearchDocumentPickerWindow", Own(new SearchDocumentPickerViewModel(results, 1, new([], FoundSearchMode.Replace, true))), Own(new SearchDocumentPickerSurface(browser, results)), LongName, null, null, NullLogger.Instance);
        var preview = Own(new PreviewViewModel(new DocumentPreview(DispatchProxy.Create<IDocumentImageCatalog, UnexpectedPort>(), DispatchProxy.Create<IImagePageRenderer, UnexpectedPort>(), NullLogger<DocumentPreview>.Instance)));
        var signatures = Own(new DocumentSignaturePanelViewModel(preview, () => 1, (_, _) => throw new InvalidOperationException("No document selected."), NullLogger<DocumentSignaturePanelViewModel>.Instance));
        var signatureType = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentSignaturesPane", true)!;
        var signature = (Expander)Activator.CreateInstance(signatureType, BindingFlags.Instance | BindingFlags.NonPublic, null, [signatures], null)!;
        Own(signature);
        await Pane("signatures-empty", signature);
    }

    private static async Task Pane(string name, FrameworkElement content)
    {
        scenario = name;
        var host = new Window { Content = content, Title = "Синтетический host", Width = 700, Height = 350, MinWidth = 400, MinHeight = 230 };
        host.Show(); await CaptureOwnedAsync(host);
        if (content is Expander expander) { expander.IsExpanded = true; await CaptureOwnedAsync(host); }
        host.Close(); completedCases.Add(new { Scenario = name, View = content.GetType().Name, ActualClosed = !host.IsVisible });
    }
}
