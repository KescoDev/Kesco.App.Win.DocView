using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static async Task<IDisposable> CreateLanguageScopeAsync(System.Windows.Application app)
    {
        var store = new SimulatedOperatorLanguageStore();
        await store.SaveAsync(language, default);
        var model = Own(new OperatorLanguageViewModel(store, NullLogger<OperatorLanguageViewModel>.Instance));
        await model.ReloadAsync();
        var type = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DesktopLanguagePresentation", true)!;
        return (IDisposable)Activator.CreateInstance(type, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null, [app.Dispatcher, model], null)!;
    }
    // The same real constructors as production, with explicit synthetic read ports.
    // No constructor or private state is replaced; actions that write are never invoked.
    private static int Extended(string mode)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, args) =>
        {
            File.WriteAllText(Path.Combine(directory, "dispatcher-failure.json"), JsonSerializer.Serialize(new
            { Scenario = scenario, Type = args.Exception.GetType().Name, args.Exception.Message,
                Methods = new System.Diagnostics.StackTrace(args.Exception).GetFrames().Select(f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name).Take(12).ToArray() }));
        };
        _ = app.Dispatcher.InvokeAsync(async () =>
        {
            Exception? failure = null;
            IDisposable? languageScope = null;
            try
            {
                var languageStore = new SimulatedOperatorLanguageStore();
                await languageStore.SaveAsync(language, default);
                var languageModel = Own(new OperatorLanguageViewModel(languageStore, NullLogger<OperatorLanguageViewModel>.Instance));
                await languageModel.ReloadAsync();
                var scopeType = typeof(DocView.Presentation.Wpf.MailComposeWindow).Assembly.GetType("DocView.Presentation.Wpf.DesktopLanguagePresentation", true)!;
                languageScope = (IDisposable)Activator.CreateInstance(scopeType, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null, [app.Dispatcher, languageModel], null)!;
                if (mode == "features") await FeatureCases();
                else if (mode == "editor") await EditorCases();
                else if (mode == "save") await SaveCases();
                else if (mode == "shell") await ShellCases();
                else if (mode == "extras") await ExtraCases();
                else if (mode == "web") await WebCase();
                else if (mode == "forms") await FormCases();
                else if (mode == "content") await ContentCase();
                else await PriorityCases();
            }
            catch (Exception error) { failure = error; }
            finally
            {
                foreach (Window window in app.Windows.Cast<Window>().ToArray()) window.Close();
                languageScope?.Dispose();
                foreach (var value in fixtureOwners.AsEnumerable().Reverse())
                    if (value is IAsyncDisposable asyncOwner) await asyncOwner.DisposeAsync();
                    else if (value is IDisposable owner) owner.Dispose();
            }
            var result = new { RuntimeProofSuccess = failure is null, Scenario = scenario,
                FailureType = failure?.GetType().Name, InnerType = failure?.InnerException?.GetType().Name,
                FailureMethods = failure is null ? [] : new System.Diagnostics.StackTrace(failure).GetFrames()
                    .Select(x => x.GetMethod()?.DeclaringType?.Name + "." + x.GetMethod()?.Name).Take(8).ToArray(),
                Cases = completedCases, Sql = false, ExternalEffects = false };
            File.WriteAllText(Path.Combine(directory, "cases.json"), JsonSerializer.Serialize(result));
            Console.WriteLine(JsonSerializer.Serialize(result)); app.Shutdown(failure is null ? 0 : 1);
        });
        return app.Run();
    }


    private static OutputSelection Output(OutputTransport transport, bool paged)
    {
        var artifact = Guid.NewGuid();
        var facts = new OutputItemFacts(Guid.NewGuid(), new LocalOutputSource(Guid.NewGuid(), OutputLocalProvenance.FreeFile),
            Guid.NewGuid(), paged ? 1 : 0, true, new(true, true, true), new(true, true, true));
        var geometry = new EditingPageGeometry(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints);
        ImmutableArray<EditingPage> pages = [new(Guid.NewGuid(), artifact, 0, geometry, new(0), geometry.Bounds),
            new(Guid.NewGuid(), artifact, 1, geometry, new(0), geometry.Bounds)];
        var item = new OutputSelectionItem(facts, true, new("Synthetic", null, true, "Synthetic", true, 0, "pdf"),
            paged ? OutputContentKind.Paged : OutputContentKind.OriginalFile,
            paged ? new(1, pages, EditingOutputFormat.Pdf, false, false, false, false) : null,
            paged ? [new(artifact, 2)] : [], OutputPageChoice.All, []);
        return new(transport, "Synthetic reason", [item]);
    }

    private static async Task FeatureCases()
    {
        var selection = Output(OutputTransport.Email, false);
        var mailDelivery = Own(new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()));
        var mail = Own(new MailComposeViewModel(new(mailDelivery,
            new SimulatedMailPreparation([.. selection.Items.Select(x => x.CapturedFacts)], [1, 2, 3]),
            new SimulatedMailTransport(new SimulatedDeliveryEndpoint())), 1,
            [new("sender@example.invalid", "Synthetic")], [new("recipient@example.invalid", "Synthetic")], selection));
        await Case("mail-compose", "MailComposeWindow", mail, null);
        var history = Own(new MailHistoryViewModel(new MailConversationSession(new SimulatedMailConversations(), 1), 22));
        await Case("mail-history-empty", "MailHistoryWindow", history, null);
        var loaded = Own(new MailHistoryViewModel(new MailConversationSession(new SimulatedMailConversations(), 1), 22));
        await loaded.LoadAsync(); await Case("mail-history-loaded", "MailHistoryWindow", loaded, null);
        var printSelection = Output(OutputTransport.Print, true);
        var printDelivery = Own(new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()));
        var request = new PrintRequest(Guid.NewGuid(), 1, "SYNTHETIC-NO-SPOOL", 2, PrintOrientation.Auto, PrintScale.Fit,
            new(0,0,0,0), false, [], printSelection);
        var print = Own(new PrintViewModel(new(printDelivery, new SimulatedPrintPreparation([.. printSelection.Items.Select(x => x.CapturedFacts)]),
            new SimulatedPrintAdapter(new SimulatedDeliveryEndpoint())), request));
        await Case("print-settings", "PrintWindow", print, null);
        var graph = printSelection.Items[0].Editing!;
        await Case("save-part-range", "DocumentSavePageSelectionWindow",
            new DocumentSavePageSelectionViewModel(graph, graph.Pages[0].Id, []), EditingOutputFormat.Pdf);
        var invalid = new DocumentSavePageSelectionViewModel(graph, graph.Pages[0].Id, []); invalid.SetMultipleText("not pages"); invalid.ChooseMultipleMode(true);
        await Case("save-part-invalid", "DocumentSavePageSelectionWindow", invalid, EditingOutputFormat.Pdf);
        var scanner=Own(new ScannerViewModel(new ScannerReads(),(_,_)=>throw new InvalidOperationException("No scan capture.")));
        await Case("scanner-empty","ScannerWindow",scanner,null);
        string inputDirectory=Path.Combine(directory,"incoming");Directory.CreateDirectory(inputDirectory);
        File.WriteAllBytes(Path.Combine(inputDirectory,"synthetic.tif"),[1,2,3]);
        var source=new DocView.Infrastructure.DirectoryIncomingFileSource(inputDirectory,IncomingFolderKind.Scanner,Guid.NewGuid(),TimeSpan.FromMilliseconds(10));
        var incomingDelivery=Own(new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()));
        var incoming=Own(new AcquisitionViewModel(source,new(source,Refuse<IAcquisitionSaveConsumer>(),incomingDelivery),1,AcquisitionMode.NewDocument,null,null));
        await Case("incoming-files","IncomingFilesWindow",incoming,null,null,LegacyWorkspaceContext.SystemFolder);
    }

    private sealed class ScannerReads : IScannerDeviceAdapter
    {
        public ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token)=>ValueTask.FromResult<IReadOnlyList<ScannerDevice>>([]);
        public ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string id,CancellationToken token)=>throw new InvalidOperationException("No scanner selected.");
        public ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request,CancellationToken token)=>throw new InvalidOperationException("No physical capture.");
    }

    private static async Task PriorityCases()
    {
        IReadOnlyList<NativeDocumentSaveArchive> archives = [new(1, 1, "synthetic-host", "C:\\synthetic", "\\\\synthetic\\archive", false)];
        await Case("native-archive", "NativeSaveArchiveWindow", archives);
        await Case("save-warning", "DocumentSaveWarningWindow", ImmutableArray.Create(DocumentPropertyIssue.FutureDate, DocumentPropertyIssue.SinglePerson));
        var now = new DateTime(2026, 10, 10, 12, 0, 0, DateTimeKind.Utc);
        var properties = new DocumentPropertySnapshot(11, 1, new(1, "", "", null, false, ""), null, 1, 1, now, now,
            [new(1, 1, 0, 1, now, false)], [], false, true, 0, DocumentPropertyFields.All);
        var images = new[] { 12, 13 }.Select(id => new DocumentImageMetadata(id, 11, now, 1, now, 1, 0, now, 1, "PDF", 3, 128, null, "")).ToImmutableArray();
        var facts = new DocumentMergeFacts(new SimulatorDocumentContext(Guid.NewGuid(), 1), properties, images, 12);
        await Case("image-delete-confirmation", "DocumentImageWorkflowConfirmationWindow", facts, 12, true);
        await Case("image-save-confirmation", "DocumentImageWorkflowConfirmationWindow", facts, 12, false);
        await Case("rendition-confirmation", "DocumentRenditionConfirmationWindow", facts, true, (IReadOnlyList<DocumentImageMetadata>)images);
        await Case("load-settings", "DocumentLoadSettingsWindow", new WorkspaceLayoutPreference(), true,
            (Action<DocumentLoadSettingsDraft>)(_ => throw new InvalidOperationException("Unexpected Apply.")));
        await Case("load-settings-unavailable", "DocumentLoadSettingsWindow", new WorkspaceLayoutPreference(), false,
            (Action<DocumentLoadSettingsDraft>)(_ => throw new InvalidOperationException("Unexpected Apply.")));
        await Case("link-settings", "DocumentLinkSettingsWindow", new DocumentLinkDisplayPreference(), true,
            (Action<DocumentLinkDisplayPreference>)(_ => throw new InvalidOperationException("Unexpected Apply.")));
        var workflow = Own(new WorkflowSettingsViewModel(new SimulatedWorkflowPreferenceStore(), NullLogger.Instance));
        await workflow.ReloadAsync(); await Case("workflow-settings", "WorkflowSettingsWindow", workflow);
        var language = Own(new OperatorLanguageViewModel(new SimulatedOperatorLanguageStore(), NullLogger.Instance));
        await language.ReloadAsync(); await Case("operator-language", "OperatorLanguageWindow", language);
        var message = Own(new MessageSettingsViewModel(new SimulatedMessagePreferenceStore(), NullLogger.Instance));
        await message.ReloadAsync(); await Case("message-settings", "MessageSettingsWindow", message, false);
    }
}
