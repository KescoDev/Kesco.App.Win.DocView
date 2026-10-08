using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    /// <summary>Opens real owned dialogs with in-memory catalogs; closes without invoking any write callback.</summary>
    private static int Dialogs()
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _ = application.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                string caption = string.Join(" ", Enumerable.Repeat("Синтетическое длинное название", 6));
                using var store = new SimulatedCatalogStore([], [new(1, null, caption)],
                    Enum.GetValues<LookupKind>().ToDictionary(x => x, _ => (IReadOnlyList<LookupEntry>)
                        Enumerable.Range(1, 105).Select(i => new LookupEntry(i, caption + i)).ToArray()), new(1, CatalogGrouping.None));
                var browser = new CatalogBrowser(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
                await using var lookup = new LookupViewModel(browser, LookupKind.Employee, "1");
                await Display("LookupWindow", lookup);
                await Display("DocumentPropertyAuditWindow", new DocumentPropertyAuditCard(1, 1, caption, true, new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc)));
                await Display("DocumentColumnsWindow", new DocumentColumnsViewModel(WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work)),
                    (Func<DocumentListProfile, Task>)(_ => throw new InvalidOperationException("Unexpected write.")));
                var archive = new SimulatedArchiveReader();
                var archiveBrowser = new ArchiveBrowser(archive, NullLogger<ArchiveBrowser>.Instance);
                var creator = new FolderCreator(archive, NullLogger<FolderCreator>.Instance);
                await using var work = new DocumentWorkViewModel(1, new(archive, NullLogger<DocumentWorkService>.Instance), archiveBrowser, creator);
                await Display("DocumentWorkWindow", work, 1001, NullLogger.Instance);
                await using var batch = new WorkBatchViewModel(1, [1001, 1002], false, new(archive, NullLogger<WorkBatchService>.Instance), archiveBrowser, creator);
                await Display("WorkBatchWindow", batch, NullLogger.Instance);
                var sharedStore = new SimulatedSharedFolderStore(archive);
                await using var shared = new SharedFolderCommandsViewModel(new(sharedStore, sharedStore, NullLogger<SharedFolderService>.Instance), sharedFolder: new(3, 302));
                await Display("SharedFolderMembershipWindow", shared, caption, NullLogger.Instance, null!, null!);
                var mailingService = new MailingListService(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance);
                await using var mailing = new MailingListViewModel(mailingService);
                await Display("MailingListWindow", mailing);
                await using var mailingEdit = new MailingListViewModel(mailingService);
                mailingEdit.BeginCreate();
                await Display("MailingListEditorWindow", mailingEdit);
                var messageStore = new SimulatedMessageSendStore(archive, archive);
                await using var message = new MessageSendViewModel(new(1), [1001], new(messageStore),
                    new(messageStore, new(archive, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance), mailingService);
                await Display("MessageSendWindow", message, (Func<MailingListViewModel>)(() => new(mailingService)));
                await SignatureDialogs(caption);
                using var queries = new SimulatedSavedQueryStore([new(1, "Синтетический запрос", "<Options><Option name='Unknown' value='Synthetic' /></Options>")]);
                var found = new SimulatedFoundSearchStore([]);
                var resultsReader = new SimulatedSearchResultsReader(found, new Dictionary<int, ISavedQueryStore> { [1] = queries }, []);
                await using var results = new SearchResultsViewModel(new(resultsReader, NullLogger<SearchResultsBrowser>.Instance), new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
                await using var archiveView = new ArchiveViewModel(archiveBrowser);
                await archiveView.RefreshAsync(); results.SetOwners(archiveView.Folders);
                await results.ChildrenAsync(results.Roots[0]); await results.SelectAsync(results.Roots[0].Children.Single(x => x.QueryId == 1));
                if (!results.NeedsConfirmation) throw new InvalidOperationException("Expected query review.");
                await Display("SearchQueryReviewWindow", results);
                Console.WriteLine(JsonSerializer.Serialize(new { RuntimeProofSuccess = true, Windows = 13, Sql = false, MutationInvoked = false }));
                application.Shutdown(0);
            }
            catch (Exception error)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { RuntimeProofSuccess = false, FailureType = error.GetType().Name }));
                application.Shutdown(1);
            }
        });
        return application.Run();
    }

    private static async Task Display(string type, params object[] arguments)
    {
        var view = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf." + type, true)!;
        var window = (Window)Activator.CreateInstance(view, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
        window.Show();
        await CaptureOwnedAsync(window);
        Capture(window, "loaded");
        bool nativeEscape = followup && GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (nativeEscape) await KeyAsync(window, 0x1B);
        bool escapeClosed = !window.IsVisible;
        if (window.IsVisible) window.Close();
        completedCases.Add(new { View = type, NativeEscape = nativeEscape, EscapeClosed = escapeClosed });
        System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "dialog-close.json"), JsonSerializer.Serialize(completedCases));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (window.IsVisible) await Task.Delay(20, deadline.Token);
    }
}
