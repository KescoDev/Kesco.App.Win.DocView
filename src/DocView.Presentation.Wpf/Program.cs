using DocView.Application;
using DocView.DataAccess;
using System.IO;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Composition root: injects the archive adapter, diagnostics and state; performs no SQL execution.</summary>
internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Exclusive protocol helpers run before logging/App/SQL composition. The caller owns
        // their private pipes, finite deadlines and process drain; no ordinary UI fallback.
        if (args.Length == 2 && args[0] == "--native-print-worker")
            return NativePrintWorker.Run(args[1]);
        if (args.Length == 3 && args[0] == "--native-incoming-worker")
            return IncomingFileWorker.RunAsync(args[1], args[2]).GetAwaiter().GetResult();
        if (args.Length == 2 && args[0] == "--native-network-output-worker")
            return NetworkDiskOutputWorker.RunAsync(args[1]).GetAwaiter().GetResult();
        StartupCommandLine startup;
        ManagementConsoleLaunch management;
        try
        {
            management = ManagementConsoleLaunch.Parse(args);
            if (management.ObserverOnly)
            {
                try { return RunManagementObserver(); }
                catch (Exception) { Console.Error.WriteLine("ManagementObserverFailure"); return 2; }
            }
            startup = StartupCommandLine.Parse(management.ApplicationArguments);
        }
        catch (StartupOptionException error) { Console.Error.WriteLine(error.IssueCode); return 2; }
        var logger = new StartupLogger<LegacyLaunchDispatcher>();
        LegacyLaunchDispatcher? launches = null; WindowsLaunchIpc? launchIpc = null; MainWindow? launchOwner = null;
        try
        {
            var remaining = startup.RemainingArguments;
            bool udcCallback = remaining.Count == 1 && Path.GetExtension(remaining[0]).Equals(".tif", StringComparison.OrdinalIgnoreCase) &&
                UdcPendingJob.TryReadIntent(Path.GetFileName(remaining[0]), out _);
            // Only explicit synthetic invocation identities isolate stands from resident routing.
            // The UDC durable capture/duplicate barrier retains sole ownership of its callback.
            if (!udcCallback)
            {
                launches = new((command, token) => launchOwner is { } owner
                    ? owner.Dispatcher.InvokeAsync(() => owner.ExecuteLegacyLaunchAsync(command, token), System.Windows.Threading.DispatcherPriority.Normal, token).Task.Unwrap()
                    : Task.FromResult(new LegacyLaunchReceipt(Guid.Empty, LegacyLaunchOutcome.Refused, "LaunchOwnerNotReady")),
                    logger);
                    launchIpc = WindowsLaunchIpc.TryStart(AppContext.BaseDirectory, launches.Submit, logger, startup.SyntheticInvocation);
                    if (launchIpc is null)
                    {
                        var receipt = WindowsLaunchIpc.ForwardAsync(AppContext.BaseDirectory, startup.LaunchRequest!, CancellationToken.None,
                            syntheticInvocation: startup.SyntheticInvocation).GetAwaiter().GetResult();
                        logger.LogInformation(new EventId(1064, "LaunchForwarded"), "Launch forwarded: {Outcome}; {IssueCode}", receipt.Outcome, receipt.IssueCode);
                        if (management.OpenConsole) StartManagementObserver(startup, logger);
                        return receipt.Outcome is LegacyLaunchOutcome.Queued or LegacyLaunchOutcome.Completed or LegacyLaunchOutcome.NoAction or LegacyLaunchOutcome.Duplicate ? 0 : 3;
                    }
                _ = launches.Submit(startup.LaunchRequest!);
            }
            return RunInteractive(startup, launches, window => launchOwner = window, showSplash: !udcCallback,
                factory => logger.Attach(factory.CreateLogger<LegacyLaunchDispatcher>()), management.OpenConsole);
        }
        catch (Exception) { Console.Error.WriteLine("StartupFailure"); return 1; }
        finally
        {
            // MainWindow joins its queue before borrowed services. Pre-UI failures cancel an unreleased ready barrier.
            launches?.BeginShutdown();
            try { JoinLaunchOwner(launchIpc?.DisposeAsync().AsTask()); }
            finally
            {
                JoinLaunchOwner(launches?.DisposeAsync().AsTask());
            }
        }
    }
    private static void JoinLaunchOwner(Task? drain)
    {
        if (drain is null) return;
        if (!drain.Wait(TimeSpan.FromSeconds(30))) throw new LegacyLaunchException("LaunchShutdownNotDrained");
        drain.GetAwaiter().GetResult();
    }
    private static async Task<int> RunAsync(StartupCommandLine startup, JsonFileLoggerProvider sink, ILoggerFactory logging,
        LegacyLaunchDispatcher? launches, Action<MainWindow> setLaunchOwner, System.Windows.Application application,
        StartupSplashPresenter? splash, SqlDiagnosticSession sqlDiagnostics, CancellationToken startupToken, IManagementDiagnostics management)
    {
        string[] args = startup.RemainingArguments.ToArray();
        if (args.Contains("--demo-save", StringComparer.OrdinalIgnoreCase) || args.Contains("--demo-save-unc", StringComparer.OrdinalIgnoreCase) ||
            args.Contains("--demo-save-recovery", StringComparer.OrdinalIgnoreCase))
        {
            if (args.Any(value => value.StartsWith("--sql", StringComparison.OrdinalIgnoreCase)) ||
                args.Contains("--demo-save", StringComparer.OrdinalIgnoreCase) && args.Contains("--demo-save-unc", StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Standalone save entry requires one explicit non-native scope.");
            var standWindow = new DocumentSaveStandWindow(args.Contains("--demo-save-unc", StringComparer.OrdinalIgnoreCase), sink, logging,
                args.Contains("--demo-save-recovery", StringComparer.OrdinalIgnoreCase));
            using var standExceptions = new DesktopExceptionObserver(application, standWindow, logging.CreateLogger<DesktopExceptionObserver>(), drainLogs: () => sink.DisposeAsync().AsTask());
            await ShowAndJoinAsync(application, standWindow, null, startupToken);
            return standExceptions.ExitCode;
        }
        bool substitutions = args.Contains("--demo-substitution", StringComparer.OrdinalIgnoreCase);
        bool autoReadDemo = args.Contains("--demo-auto-read", StringComparer.OrdinalIgnoreCase);
        bool notificationDemo = args.Contains("--demo-notifications", StringComparer.OrdinalIgnoreCase);
        bool integrityDemo = args.Contains("--demo-content-missing", StringComparer.OrdinalIgnoreCase);
        bool sqlNotifications = args.Contains("--sql-notifications", StringComparer.OrdinalIgnoreCase);
        bool demo = substitutions || autoReadDemo || notificationDemo || integrityDemo || args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        bool pendingRenderDemo = args.Contains("--demo-pending-render", StringComparer.OrdinalIgnoreCase);
        if (pendingRenderDemo && !demo) throw new ArgumentException("Pending render fixture requires explicit demo mode.");
        if (sqlNotifications && demo) throw new ArgumentException("SQL notifications cannot be combined with demo mode.");
        // Explicit TEMP fixture enables profile-reopen GUI tests without touching an operator's settings.
        int profileArgument = Array.FindIndex(args, x => string.Equals(x, "--demo-display-profile", StringComparison.OrdinalIgnoreCase));
        string? demoProfile = null;
        if (profileArgument >= 0)
        {
            if (!demo || profileArgument + 1 >= args.Length) throw new ArgumentException("Display fixture requires demo mode and a TEMP file path.");
            demoProfile = Path.GetFullPath(args[profileArgument + 1]);
            string temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!demoProfile.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Display fixture must be inside TEMP.");
        }
        var roles = demo ? null : await Task.Run(() => RuntimeDatabaseRoles.Create(logging.CreateLogger<SqlDatabaseExecutor>(), sqlDiagnostics, management: management), startupToken);
        var database = roles?.Documents;
        var simulated = demo ? new SimulatedArchiveReader() : null;
        if (autoReadDemo) simulated!.ReadDelayMilliseconds = 5000;
        IArchiveReader reader = database is not null ? new SqlArchiveReader(database, roles!.Users) :
            substitutions ? new SimulatedSubstitutionArchive(simulated!) : simulated!;
        var browser = new ArchiveBrowser(reader, logging.CreateLogger<ArchiveBrowser>(), management: management);
        ISharedFolderStore sharedStore = database is null ? new SimulatedSharedFolderStore(simulated!) : new SqlSharedFolderStore(database, database);
        var sharedService = new SharedFolderService(sharedStore, (ISharedGrantStore)sharedStore, logging.CreateLogger<SharedFolderService>());
        using var simulatedCatalog = demo ? CatalogDemo.Create(reader) : null;
        if (simulatedCatalog is not null) simulatedCatalog.SharedSource = sharedStore;
        var sqlCatalog = database is null ? null : new SqlCatalogStore(database,
            roles!.Accounting, roles.Users);
        ICatalogReader catalogReader = sqlCatalog is not null ? sqlCatalog : simulatedCatalog!;
        var catalogBrowser = new CatalogBrowser(catalogReader, (ILookupReader)catalogReader, (ICatalogSettingsStore)catalogReader,
            (ICatalogShareStore)catalogReader, logging.CreateLogger<CatalogBrowser>());
        var catalog = new CatalogViewModel(catalogBrowser);
        IFoundSearchStore foundStore = database is not null ? new SqlFoundSearchStore(database) :
            new SimulatedFoundSearchStore(Enumerable.Range(1, 125).Select(i => new DocView.Domain.FoundDocument(1000 + i,
                $"Тестовый договор {i:000}", "Договор", i switch { 5 => "MOTOR-123", 6 => "NoA-123", _ => $"Т-{i:000}" }, new DateTime(2026, 9, 30).AddDays(-i))
            { ContentMissing = integrityDemo && i == 125, SignatureWithoutForm = integrityDemo && i == 124 }),
                visibleWork: Enumerable.Range(1, 125).Select(i => (1000 + i, 1)),
                distributionEvents:
                [
                    new(1001, 1, DocView.Domain.ImageDistributionChannel.Email, 1, new(2026, 10, 1), "demo@example.test"),
                    new(1002, 2, DocView.Domain.ImageDistributionChannel.Fax, 1, new(2026, 10, 1), "+111"),
                    new(1003, 3, DocView.Domain.ImageDistributionChannel.Fax, 1, new(2026, 10, 1), "+111", Successful: false),
                    new(1004, 4, DocView.Domain.ImageDistributionChannel.Fax, 1, new(2026, 10, 1), "+222", Outgoing: false),
                    new(1005, 5, DocView.Domain.ImageDistributionChannel.Fax, 1, new(2026, 10, 1), "+222", Successful: false, Outgoing: false)
                ], completionSnapshots: Enumerable.Range(1, 125).ToDictionary(i => i + 1000, i => i switch
                {
                    1 => new DocView.Domain.DocumentCompletionSnapshot(true, [1], [[], []]),
                    2 => new DocView.Domain.DocumentCompletionSnapshot(true, [2], [[]]),
                    3 => new DocView.Domain.DocumentCompletionSnapshot(false, [], [[1], [2]]),
                    4 => new DocView.Domain.DocumentCompletionSnapshot(false, [], [[1]]),
                    8 => new DocView.Domain.DocumentCompletionSnapshot(true, [], []),
                    124 when integrityDemo => new DocView.Domain.DocumentCompletionSnapshot(false, [1], [[]]),
                    125 when integrityDemo => new DocView.Domain.DocumentCompletionSnapshot(false, [], []),
                    _ => new DocView.Domain.DocumentCompletionSnapshot(false, [], [[]])
                }), descriptions: new Dictionary<int, string> { [1005] = "Alpha O'Brien_%[x]~", [1006] = "Alpha Beta" },
                typeCatalog: CatalogDemo.SearchTypeFacts,
                documentTypes: Enumerable.Range(1, 125).ToDictionary(i => i + 1000, i => i == 6 ? 2 : 1),
                printedForms: new Dictionary<int, IReadOnlyList<SimulatedPrintedForm>>
                { [1001] = [new(1, "A"), new(2, "B")], [1002] = [new(1, "A")], [1003] = [new(2, "B")] },
                imageMetadata: Enumerable.Range(1, 125).ToDictionary(i => i + 1000, i => (IReadOnlyList<SimulatedImageMetadata>)(i switch
                {
                    1 => [new(1, 100, 1, DocView.Domain.StoredImageFormatSelection.Tiff), new(2, 2000, 20, DocView.Domain.StoredImageFormatSelection.Pdf)],
                    2 => [new(2, 2000, 20, DocView.Domain.StoredImageFormatSelection.Pdf)],
                    3 => [new(3, 100, 20, DocView.Domain.StoredImageFormatSelection.Tiff), new(3, 100, 20, DocView.Domain.StoredImageFormatSelection.Tiff)],
                    4 => [new(0, 0, 0, DocView.Domain.StoredImageFormatSelection.Tiff)],
                    8 => [],
                    125 when integrityDemo => [],
                    _ => [new(1, 100, 1, DocView.Domain.StoredImageFormatSelection.Pdf)]
                })),
                storageCatalog: [new(1, 1, 6), new(2, 2, 5), new(3, 3, 4)],
                messages:
                [
                    new(1001,1,2,new(2026,10,1),null,"Alpha O'Brien_%[x]~",OutgoingVisible:true),
                    new(1002,2,1,new(2026,10,1),new(2026,10,1),"Alpha Beta",IncomingVisible:true,SenderIsManager:true),
                    new(1003,3,1,new(2026,10,1),null,"Beta",IncomingVisible:true,SenderIsSubordinate:true)
                ],
                formFinancialFacts: Enumerable.Range(1, 125).ToDictionary(i => i + 1000, i => new SimulatedFormFinancialFacts(
                    i % 2 + 1, forms: i is 1 or 2 or 8 ? [new(i % 2 + 1, true, i * 100m, true, new(2026, 10, 1))] : [],
                    contractCurators: i == 3 ? [1, 2] : [], accountingDocument: i == 6,
                    postingAccountingIds: i == 1 ? [1] : [],
                    operations: i == 2 ? [new(1, new(2026, 10, 1), true, false), new(2, new(2026, 9, 30), false, true)] : [])),
                links: [new(1001, 1002), new(1002, 1003), new(1001, 1006)],
                signatureFacts: Enumerable.Range(1, 125).ToDictionary(i => i + 1000, i => new SimulatedSignatureSearchFacts(
                    i switch
                    {
                        1 => [new(1, null, 1, null, new(2026, 10, 1)), new(100, 11, 1, null, new(2026, 10, 1), 1), new(101, 11, 1, null, new(2026, 10, 1))],
                        2 => [new(1, null, 2, null, new(2026, 10, 1))],
                        3 => [new(2, 31, 1, null, new(2026, 10, 1)), new(2, 32, 2, null, new(2026, 10, 1))],
                        4 => [new(2, 41, 1, null, new(2026, 10, 1))],
                        124 when integrityDemo => [new(1, null, 1, null, new(2026, 10, 1))],
                        _ => []
                    }, i == 8 || integrityDemo && i == 125 ? [] : i is 1 or 3 ? [i * 10 + 1, i * 10 + 2] : [i * 10 + 1],
                    hasForm: i is 1 or 2 or 8, hasMainImage: i != 8 && (!integrityDemo || i != 125))),
                personLinks: [(1001, 1), (1001, 2), (1002, 2), (1003, 3)],
                people: [new(1, 1, false, true, 1, [1], [1], [2], 2), new(2, 2, false, false, 2, [2], [2], [], null), new(3, 1, true, true, 1, [1], [1, 2], [3], 3)],
                personThemes: [new(1, 1, 6), new(2, 2, 3), new(3, 4, 5)],
                businessProjects: [new(1, 1, 6), new(2, 2, 3), new(3, 4, 5)]);
        var foundService = new FoundSearchService(foundStore, logging.CreateLogger<FoundSearchService>());
        using var simulatedQueries = database is null ? new SimulatedSavedQueryStore() : null;
        ISavedQueryStore queryStore = database is null ? simulatedQueries! : new SqlSavedQueryStore(database);
        var savedQueries = new SavedQueryService(queryStore, new LegacySearchXmlAdapter(), logging.CreateLogger<SavedQueryService>());
        ISearchResultsReader searchReader = database is not null ? new SqlSearchResultsReader(database) :
            new SimulatedSearchResultsReader((SimulatedFoundSearchStore)foundStore,
                new Dictionary<int, ISavedQueryStore> { { 1, queryStore } },
                Enumerable.Range(1, 125).Select(i => new DocView.Domain.DocumentDetails(1000 + i,
                    $"Тестовый договор {i:000}", "Договор", $"Т-{i:000}", new DateTime(2026, 9, 30).AddDays(-i), "",
                    i == 125 ? (byte)1 : (byte)0, null, new(2026, 9, 30), new(2026, 10, 1))));
        if (simulatedCatalog is not null) simulatedCatalog.SearchSource = searchReader;
        var searchBrowser = new SearchResultsBrowser(searchReader, logging.CreateLogger<SearchResultsBrowser>());
        async Task<DocumentDetails?> ReadContentDetails(DocumentReadContext context, int id, CancellationToken token)
        {
            DocumentDetails? details = context switch
            {
                WorkDocumentContext work => await reader.GetDocumentAsync(work.Folder, id, token),
                CatalogDocumentContext archive => await catalogBrowser.DetailsAsync(id, archive.Path, archive.Preferences, token),
                DocumentNodeContext node => await catalogBrowser.NodeDetailsAsync(node, id, token),
                SearchResultsContext found => await searchBrowser.DetailsAsync(found, id, token),
                SharedDocumentContext incoming => await sharedService.ReadDocumentAsync(incoming.Folder, id, token),
                _ => throw new ArgumentException("Unsupported content origin.")
            };
            token.ThrowIfCancellationRequested(); return details;
        }
        async Task<bool> AuthorizeContent(DocumentReadContext context, int id, CancellationToken token)
            => (await ReadContentDetails(context, id, token))?.DocumentId == id;
        var simulatedContent = demo ? new SimulatedDocumentContent(AuthorizeContent) : null;
        if (integrityDemo) simulatedContent!.Set(new(1125, null, false, []));
        var sqlContent = database is null ? null : new SqlDocumentContentReader(database, Environment.MachineName);
        IDocumentContentReader contentReader = sqlContent is not null ? sqlContent : simulatedContent!;
        IArchiveLocationProvider copyReader = sqlContent is not null ? sqlContent : simulatedContent!;
        var copyEvents = new ArchiveCopyEvents();
        IArchiveCopyRequester copyRequester = sqlContent is not null ? new SqlArchiveCopyRequester(database!) : simulatedContent!;
        var copyWorkflow = new ArchiveCopyWorkflow(contentReader, copyReader, copyRequester, copyEvents, logging.CreateLogger<ArchiveCopyWorkflow>());
        int? copyDestination = demo ? 2 : null;
        string? configuredDestination = Environment.GetEnvironmentVariable("DOCVIEW_ARCHIVE_COPY_DESTINATION");
        if (!string.IsNullOrWhiteSpace(configuredDestination))
        {
            if (configuredDestination.Length > 10 || !int.TryParse(configuredDestination, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int parsed) || parsed <= 0) throw new InvalidOperationException("Invalid archive copy destination.");
            copyDestination = parsed;
        }
        var documentViewOptions = await Task.Run(() => startup.Apply(DocumentViewRuntimeOptions.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))), startupToken);
        foreach (string issue in documentViewOptions.Issues)
            logging.CreateLogger<DocumentViewRuntimeOptions>().LogWarning("Full-page cache configuration issue: {IssueCode}", issue);
        RuntimeDiagnosticEvents.CachePolicy(logging.CreateLogger<DocumentViewRuntimeOptions>(),
            documentViewOptions.FullPageCacheEnabled, 128L * 1024 * 1024, 8);
        var annotationOptions = await Task.Run(() => DocumentAnnotationRuntimeOptions.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json")), startupToken);
        var sourceMemoryOptions = SourceSnapshotBudget.Shared.Options;
        logging.CreateLogger<ProcessPageRenderer>().LogInformation("Compressed source snapshot configuration: build {BuildVersion}, total {TotalBytes}, single file {MaximumFileBytes}, concurrent admissions {Admissions}, source {ConfigurationSource}; logical reservation of compressed bytes, pixel and codec memory additional",
            typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown",
            sourceMemoryOptions.TotalBytes, sourceMemoryOptions.MaximumFileBytes, 2, sourceMemoryOptions.ConfigurationSource);
        foreach (string issue in annotationOptions.Issues)
            RuntimeDiagnosticEvents.AnnotationConfigurationIssue(logging.CreateLogger<DocumentAnnotationRuntimeOptions>(), issue);
        var propertyService = database is null ? null : new DocumentPropertyService(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>());
        var signatureService = database is null ? null : new DocumentSignatureService(new SqlDocumentSignatureStore(database), logging.CreateLogger<DocumentSignatureService>());
        var editingRuntime = database is null ? null : new DocumentEditingRuntime(database, propertyService!, signatureService!,
            contentReader, copyReader, sqlCatalog!, logging, new(Enabled: documentViewOptions.FullPageCacheEnabled), annotationOptions.SourceCodePage);
        var documentSessions = new DocumentSessionRegistry(contentReader, copyReader, () => demo ? new SimulatedContentRenderer(pendingRenderDemo,
            () => logging.CreateLogger<SimulatedContentRenderer>().LogInformation("Demo rendering held until owner cancellation")) :
            new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "ImagingWorker", "DocView.Imaging.Worker.exe"),
                logging.CreateLogger<ProcessPageRenderer>(), annotationOptions.SourceCodePage, management), logging.CreateLogger<DocumentContentCatalog>(),
            fullPageCacheOptions: new(Enabled: documentViewOptions.FullPageCacheEnabled), overlays: editingRuntime?.PageOverlays, management: management);
        var contentViews = new List<WeakReference<PreviewViewModel>>();
        IReadOnlyList<PreviewViewModel> LiveContentViews()
        {
            contentViews.RemoveAll(reference => !reference.TryGetTarget(out _));
            return contentViews.Select(reference => reference.TryGetTarget(out var view) ? view : null).OfType<PreviewViewModel>().ToArray();
        }
        PreviewViewModel CreateContentPreview()
        {
            var view = new PreviewViewModel(documentSessions, logging.CreateLogger<PreviewViewModel>());
            contentViews.RemoveAll(reference => !reference.TryGetTarget(out _));
            contentViews.Add(new(view));
            if (copyDestination is { } destination) view.ConfigureArchiveCopies(copyWorkflow, destination);
            return view;
        }
        var preview = CreateContentPreview();
        var webForms = WebFormConfiguration.FromEnvironment(readAddresses: database is null);
        IWebFormAddressReader? webAddresses = database is null ? null : new SqlWebFormAddressReader(database);
        if (webAddresses is not null) webForms = webForms with { Fallback = null, EmployeeSelector = null, PersonSelector = null };
        ElectronicFormBrowserComposition.Initialize(BrowserCompatibilityConfiguration.FromEnvironment(webForms.AllowedOrigins));
        IElectronicFormReader electronicReader = sqlContent is not null ? sqlContent : simulatedContent!;
        var electronicForms = new ElectronicFormNavigationService(electronicReader, new ElectronicFormNavigationPolicy(),
            logging.CreateLogger<ElectronicFormNavigationService>(), webAddresses);
        IWebSelectionValidator webValidator = database is null ? new SimulatedWebSelectionValidator([1, 2, 3], [1, 2, 3], async (context, token) =>
            context.DocumentContext is null || await AuthorizeContent(context.DocumentContext, context.DocumentId!.Value, token)) :
            new SqlWebSelectionValidator(database);
        var webSelections = new DesktopWebSelectionRuntime(webForms, webValidator, logging);
        var searchResults = new SearchResultsViewModel(searchBrowser,
            new SearchXmlAnalyzer(new LegacySearchXmlAdapter()), mutations: new FoundSearchViewModel(foundService));
        IMessageReader messageReader = database is null ? new SimulatedCatalogMessageReader((IMessageReader)reader, catalogReader, searchReader, sharedStore) : new SqlMessageReader(database);
        var messageBrowser = new MessageBrowser(messageReader, logging.CreateLogger<MessageBrowser>());
        var messages = new MessageViewModel(messageBrowser);
        IFolderWriter folderWriter = database is null ? simulated! : new SqlFolderWriter(database);
        var renamer = new FolderRenamer(folderWriter, logging.CreateLogger<FolderRenamer>());
        var creator = new FolderCreator((IFolderCreator)folderWriter, logging.CreateLogger<FolderCreator>());
        var deleter = new FolderDeleter((IFolderDeleter)folderWriter, logging.CreateLogger<FolderDeleter>());
        var mover = new FolderMover((IFolderMover)folderWriter, logging.CreateLogger<FolderMover>());
        IDocumentWorkStore workStore = database is null ? (IDocumentWorkStore)reader : new SqlDocumentWorkStore(database);
        var work = new DocumentWorkService(workStore, logging.CreateLogger<DocumentWorkService>());
        IWorkBatchStore batchStore = database is null ? (IWorkBatchStore)reader : new SqlWorkBatchStore(database);
        var batch = new WorkBatchService(batchStore, logging.CreateLogger<WorkBatchService>());
        IMessageReadStore readStore = database is null ? (IMessageReadStore)reader : new SqlMessageReadStore(database);
        var readService = new MessageReadService(readStore, logging.CreateLogger<MessageReadService>());
        IMailingListStore mailingStore = database is null ? new SimulatedMailingListStore(() => reader is SimulatedSubstitutionArchive { Granted: true }) : new SqlMailingListStore(database);
        var mailingService = new MailingListService(mailingStore, logging.CreateLogger<MailingListService>());
        IMessageSendStore sendStore = database is null ? new SimulatedMessageSendStore(batchStore, simulated!) :
            new SqlMessageSendStore(database, args.Contains("--stand-message-delivery", StringComparer.OrdinalIgnoreCase) ? new SqlStandMessageDispatcher(database) : new SqlMessageDispatcher(database));
        if (sendStore is SimulatedMessageSendStore simulatedSend && args.Contains("--demo-missing-recipient", StringComparer.OrdinalIgnoreCase)) simulatedSend.MissingEmployeeId = 3;
        var sendService = new MessageSendService(sendStore, batch, logging.CreateLogger<MessageSendService>());
        var composeService = new MessageComposeService((IMessageComposeReader)sendStore);
        MainWindow? main = null;
        var linkService = database is null ? null : new DocumentLinkService(new SqlDocumentLinkStore(database, database), propertyService!, logging.CreateLogger<DocumentLinkService>());
        var similarity = database is null ? null : new SimilarDocumentService(new SqlSimilarDocumentReader(database), logging.CreateLogger<SimilarDocumentService>());
        var propertyPersons = database is null ? null : new DocumentPropertyPersonsService(new SqlDocumentPropertyPersonsReader(database), logging.CreateLogger<DocumentPropertyPersonsService>());
        var documentRights = database is null ? null : new DocumentRightsService(new SqlDocumentRightsReader(database), logging.CreateLogger<DocumentRightsService>());
        var electronicEditor = database is null ? null : new ElectronicFormEditorService(propertyService!, electronicReader,
            new ElectronicFormNavigationPolicy(), logging.CreateLogger<ElectronicFormEditorService>(), webAddresses);
        var electronicCreation = database is null ? null : new ElectronicFormCreationService(new SqlElectronicFormCreationReader(database),
            propertyService!, new ElectronicFormCreationPolicy(), logging.CreateLogger<ElectronicFormCreationService>());
        var historyInteractions = database is null ? null : new DocumentPropertyInteractions(() => main!, catalogBrowser, documentRights!,
            (context, id, token) => main!.OpenDocumentAsync(context, id, token), logging);
        var documentHistory = database is null ? null : new DocumentActionHistoryService(propertyService!, signatureService!,
            logging.CreateLogger<DocumentActionHistoryService>(), historyInteractions, linkService, editingRuntime!.Stamps);
        var history = new WorkHistoryViewModel(new WorkHistory(batch, logging.CreateLogger<WorkHistory>(), readService, sharedService, documents: documentHistory), logging.CreateLogger<WorkHistoryViewModel>());
        editingRuntime?.ConfigureStampActions(documentSessions, history, id => main!.PublishDocumentMutation(id));
        var signaturePreferencesStore = database is null ? null : new ConfirmedMessageSignaturePreferenceStore(
            () => main?.ConfirmedMessagePreferences, application.Dispatcher);
        var signaturePreferences = database is null ? null : new SignaturePreferencesService(signaturePreferencesStore!,
            logging.CreateLogger<SignaturePreferencesService>(), requireConfirmedRead: true);
        var signatureFollowups = database is null ? null : new SignaturePostCommitService(signatureService!, readService, batch, logging.CreateLogger<SignaturePostCommitService>());
        DocumentSignaturePanelViewModel CreateSignaturePanel(PreviewViewModel content, System.Windows.Window owner) =>
            new(content, () => main!.SignatureWorkspaceEmployeeId, (scope, employee) => new(signatureService!, signatureFollowups!,
                editingRuntime is null ? new ReadOnlyPreviewSignaturePreparation(content) : editingRuntime.CreateSignaturePreparation(content),
                new DocumentSignatureInteractions(() => owner, signaturePreferences!,
                    (id, text, token) => main!.OpenSignatureMessageAsync(employee, id, text, owner, token), logging),
                history, scope, employee, logging.CreateLogger<DocumentSignaturesViewModel>()),
                logging.CreateLogger<DocumentSignaturePanelViewModel>(), id => main!.PublishDocumentMutation(id),
                webAddresses is null ? null : async (employee, token) =>
                {
                    var address = await new EmployeeProfileNavigation(webAddresses).ResolveAsync(employee, token);
                    await EmployeeProfileWindow.ShowAsync(owner, address, employee, logging.CreateLogger<EmployeeProfileWindow>(), token);
                }, refreshOverlay: scope => main!.PublishSignatureOverlay(scope));
        DocumentPropertiesWindow CreateProperties(DocumentReadContext context, int id, System.Windows.Window owner)
        {
            DocumentPropertiesWindow? window = null;
            var interaction = new DocumentPropertyInteractions(() => window!, catalogBrowser, documentRights!,
                (origin, document, token) => main!.OpenDocumentAsync(origin, document, token), logging);
            var viewModel = new DocumentPropertiesViewModel(propertyService!, interaction, context, id,
                logging.CreateLogger<DocumentPropertiesViewModel>(), history, similarity!, interaction, propertyPersons!, interaction);
            window = new(viewModel, logging.CreateLogger<DocumentPropertiesWindow>()) { Owner = owner }; return window;
        }
        IFolderRuleReader ruleReader = database is null ? (IFolderRuleReader)reader : new SqlFolderRuleStore(database);
        var ruleService = new FolderRuleService(ruleReader, (IFolderRuleWriter)ruleReader,
            (IFolderRuleApplication)ruleReader, logging.CreateLogger<FolderRuleService>());
        ArchiveViewModel? model = null;
        var readMarks = new MessageReadViewModel(readService, history, () => model!.ReconcileReadAsync());
        model = new ArchiveViewModel(browser, preview, messages, readMarks);
        var notificationSource = notificationDemo ? new UdpNotificationSource(new(System.Net.IPAddress.Loopback, 0),
            System.Net.IPAddress.Loopback, logging.CreateLogger<UdpNotificationSource>()) : null;
        Func<Task>? simulateNotification = notificationSource is null ? null : async () =>
        {
            await simulated!.RenameAsync(new(1, 11), "Изменено извне", default);
            var completed = simulatedContent?.CompletePendingCopies() ?? [];
            await UdpNotificationSimulator.ReplayAsync(notificationSource.LocalEndpoint,
                [new(System.Text.Encoding.ASCII.GetBytes("11|1|11|0|f"))], default);
            foreach (int id in completed) await UdpNotificationSimulator.ReplayAsync(notificationSource.LocalEndpoint,
                [new(System.Text.Encoding.ASCII.GetBytes($"14|{id}l"))], default);
        };
        Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscriptionFactory = null;
        if (sqlNotifications)
        {
            System.Net.IPAddress Address(string name)
            {
                string? value = Environment.GetEnvironmentVariable(name) ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                if (!System.Net.IPAddress.TryParse(value, out var address)) throw new ArgumentException($"Configure numeric IPv4 {name} before enabling SQL notifications.");
                _ = new NotificationEndpoint(address.ToString(), 10300);
                return address;
            }
            var receivers = new UdpNotificationReceiverFactory(Address("DOCVIEW_NOTIFICATION_LOCAL_IPV4"),
                Address("DOCVIEW_NOTIFICATION_SERVER_IPV4"), logging.CreateLogger<UdpNotificationSource>());
            var subscriptions = new SqlNotificationSubscriptionStore(database!);
            subscriptionFactory = publish => new NotificationSubscriptionSession(subscriptions, receivers, publish,
                logging.CreateLogger<NotificationSubscriptionSession>(), logging.CreateLogger<NotificationQueue>());
        }
        FoundSearchViewModel CreateSearch() => new(foundService, new SearchXmlAnalyzer(new LegacySearchXmlAdapter()), savedQueries: savedQueries,
            criteriaEditor: new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter()));
        PreviewViewModel CreateSearchPreview() => CreateContentPreview();
        var webLookup = new WebSelectionWorkflow(webSelections, webForms, catalogBrowser, logging.CreateLogger<WebSelectionWorkflow>(), webAddresses);
        var searchWorkflow = new SourceSearchWorkflow(CreateSearch, new(new SearchCriteriaXmlEditor(new LegacySearchXmlAdapter())),
            catalogBrowser, searchBrowser, CreateSearchPreview, (context, id, token) => main!.OpenDocumentAsync(context, id, token),
            preview => new DocumentContentSurface(preview, logging.CreateLogger<DocumentContentSurface>(), electronicForms, webForms.AllowedOrigins, webForms.Fallback),
            logging.CreateLogger<SourceSearchWorkflow>(), webLookup.ChooseEmployeesAsync, webLookup.ChoosePersonsAsync,
            (view, surface) => main!.RegisterDocumentPicker(view, surface));
        var operatorLanguage = new OperatorLanguageViewModel(database is null ? new SimulatedOperatorLanguageStore() : new SqlOperatorLanguageStore(roles!.Users, database), logging.CreateLogger<OperatorLanguageViewModel>());
        using var languagePresentation = new DesktopLanguagePresentation(application.Dispatcher, operatorLanguage);
        DocumentLinksViewModel CreateLinks(DocumentLinkScope scope, System.Windows.Window owner)
        {
            var interaction = new DocumentLinkInteractions(() => owner, searchWorkflow, () => main!.SignatureWorkspaceEmployeeId);
            return new(linkService!, interaction, history, scope, logging.CreateLogger<DocumentLinksViewModel>(), interaction);
        }
        ElectronicFormWorkflowWindow CreateFormWorkflow(ElectronicFormEntryRequest request, System.Windows.Window owner)
        {
            ElectronicFormPreviewService? handoff = request.Scope is { } scope && request.Preview is { } content
                ? new(content, scope.Origin, scope.DocumentId, ReadContentDetails, logging.CreateLogger<ElectronicFormPreviewService>()) : null;
            Task SelectExisting(int id, CancellationToken token) => handoff is not null ? handoff.SelectExistingAsync(id, token) :
                request.Scope is { } savedScope ? main!.SelectSavedElectronicFormAsync(savedScope, id, token) :
                throw new DocumentContentException("Просмотр документа недоступен.");
            return new(webForms.AllowedOrigins, logging.CreateLogger<ElectronicFormWorkflowWindow>(), request.Kind == ElectronicFormEntryKind.Child,
                request.Kind != ElectronicFormEntryKind.Existing ? null : interaction => new(electronicEditor!, interaction, request.Scope!.Origin,
                    request.Scope.DocumentId, request.IsMainWindow, false, Guid.Empty, webForms.Fallback, webForms.AllowedOrigins, logging.CreateLogger<ElectronicFormEditorViewModel>()),
                request.Kind == ElectronicFormEntryKind.Existing ? null : interaction => new(electronicCreation!, interaction, request.CurrentPersonId,
                    request.IsMainWindow, request.Scope, webForms.AllowedOrigins, logging.CreateLogger<ElectronicFormCreationViewModel>(), request.PreviousTypeId, request.PreviousDirection),
                SelectExisting, SelectExisting)
            { Owner = owner };
        }
        LocalImageOutputWindow CreateLocalOutput(System.Windows.Window owner)
        {
            LocalImageOutputWindow? window = null;
            var release = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(database!), new SqlDocumentReleaseReasonProjector(database!),
                new SqlArchiveDownloadAuditWriter(database!), logging.CreateLogger<DocumentReleaseAdmission>());
            var workspace = new ImageOutputWorkspace(editingRuntime!.Artifacts, contentReader, propertyService!, release, sqlCatalog!,
                main!.NativeFeatureActor, Environment.MachineName, logging);
            var outputModel = new ImageOutputViewModel(OutputTransport.Download, workspace, logging, initialize: async token =>
            {
                if (main.CaptureLocalOutput() is { } local)
                {
                    var captured = await local.Editor.CaptureOutputCopyAsync(false, token);
                    await workspace.AddLocalCaptureAsync(captured, Path.GetFileName(local.Path), local.Provenance, token); return;
                }
                var path = CancellableEditorFilePicker.Select(window ?? owner, token, "Выбрать изображение с диска");
                if (path is null) return;
                using var registration = editingRuntime.Artifacts.RegisterImport(path);
                await workspace.AddLocalAsync(registration.Selection, Path.GetFileName(path), OutputLocalProvenance.ImageFolder, token);
            }, allowLocalFiles: true);
            window = new(outputModel, logging) { Owner = owner, RegisterFile = editingRuntime.Artifacts.RegisterImport,
                ChooseDocument = (parent, token) => searchWorkflow.ChooseScopedAsync(parent, main.NativeFeatureActor, "", token) };
            return window;
        }
        ArchiveImageOutputWindow CreateArchiveOutput(System.Windows.Window owner, DocumentReadContext origin, int[] ids, int? image, int actor)
        {
            var release = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(database!), new SqlDocumentReleaseReasonProjector(database!),
                new SqlArchiveDownloadAuditWriter(database!), logging.CreateLogger<DocumentReleaseAdmission>());
            var output = new ImageOutputWorkspace(editingRuntime!.Artifacts, contentReader, propertyService!, release, sqlCatalog!, actor, Environment.MachineName, logging,
                stampReader: new SqlDocumentStampOverlayReader(database!));
            var outputModel = new ImageOutputViewModel(OutputTransport.Download, output, logging,
                initialize: token => output.AddArchiveAsync(origin, [.. ids], image, OutputTransport.Download, token));
            return new(outputModel, logging) { Owner = owner,
                ChooseDocument = (parent, token) => searchWorkflow.ChooseScopedAsync(parent, actor, "", token) };
        }
        var nativeSave = database is null ? null : new NativeDocumentSaveDesktop(database, sqlCatalog!, catalogBrowser,
            editingRuntime!, logging, actor => new DocumentSaveNativeActions(actor, work, propertyService!,
                new DocumentSaveDesktopActions(main!, () => main!.CanRunSaveFollowUps,
                    (source, ids) =>
                    {
                        var composer = new MessageSendViewModel(source, ids, composeService, sendService, mailingService);
                        composer.ConfigurePersonalMessages(main!.LocalDisplayPreferences.Current.Layout.PersonMessage); return composer;
                    },
                    () => main!.CreateConfiguredMailingList(), main!.OpenSavedNativeAsync, main!.RefreshSavedNativeAsync,
                    main!.OpenSavedFormNativeAsync)), management: management,
            contentObserver: new NativeDocumentSaveContentObserver(documentSessions, application.Dispatcher, LiveContentViews,
                documentId => main?.PublishDocumentMutation(documentId)));
        string? incomingRoot = Environment.GetEnvironmentVariable("DOCVIEW_INCOMING_ROOT");
        var externalProfiles = new JsonExternalListProfileStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "ExternalDisplay"));
        FeatureEntryPoints? nativeFeatures = nativeSave is not null && !string.IsNullOrWhiteSpace(incomingRoot)
            ? new(Incoming: owner => new NativeIncomingDesktop(incomingRoot, main!.NativeFeatureActor, nativeSave, editingRuntime!.Artifacts, owner, logging: logging, profiles: externalProfiles).CreateWindow(),
                IncomingAdd: async (owner, origin, documentId, token) =>
                {
                    int actor = main!.NativeFeatureActor;
                    var target = await nativeSave.CaptureAcquisitionTargetAsync(origin, documentId, actor, token);
                    token.ThrowIfCancellationRequested();
                    return new NativeIncomingDesktop(incomingRoot, actor, nativeSave, editingRuntime!.Artifacts, owner, target, logging, profiles: externalProfiles).CreateWindow();
                }) : null;
        if (nativeSave is not null) nativeFeatures = (nativeFeatures ?? new()) with
        {
            Scanner = owner => NativeScannerDesktop.Create(owner, main!.NativeFeatureActor, nativeSave,
                Environment.GetEnvironmentVariable("DOCVIEW_WIA_CAPTURE_ENABLED") == "1", logging),
            ScannerAdd = async (owner, origin, documentId, token) =>
            {
                int actor = main!.NativeFeatureActor;
                var target = await nativeSave.CaptureAcquisitionTargetAsync(origin, documentId, actor, token);
                token.ThrowIfCancellationRequested();
                return NativeScannerDesktop.Create(owner, actor, nativeSave,
                    Environment.GetEnvironmentVariable("DOCVIEW_WIA_CAPTURE_ENABLED") == "1", logging, target);
            }
        };
        if (database is not null) nativeFeatures = (nativeFeatures ?? new()) with
        {
            NativeHelp = (owner, token) =>
            {
                token.ThrowIfCancellationRequested();
                System.Windows.Window help = new StartupNewsWindow(new SqlLegacyHelpReader(database), webForms.AllowedOrigins,
                    logging.CreateLogger<StartupNewsWindow>())
                { Owner = owner };
                DesktopLanguagePresentation.SetStatic(help, System.Windows.Window.TitleProperty, "Справка");
                return Task.FromResult(help);
            }
        };
        string? nativePrinter = Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_PRINTER");
        string ResolveNativePrinter()
        {
            string? preference = operatorLanguage.WorkflowSettings?.Current?.PersonPrinter;
            string? selected = string.IsNullOrWhiteSpace(preference) ? nativePrinter : preference;
            if (!string.IsNullOrWhiteSpace(selected)) return selected;
            try { logging.CreateLogger("NativePrint").LogWarning("Print chooser refused: {IssueCode}, step {Step}, outcome {Outcome}",
                DeliveryIssue.Unavailable, "PrinterSelection", "Unconfigured"); }
            catch { /* A collector failure must not alter the established preparation refusal. */ }
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        }
        string? faxInSetting = Environment.GetEnvironmentVariable("DOCVIEW_FAX_IN_FOLDER_ID");
        string? faxOutSetting = Environment.GetEnvironmentVariable("DOCVIEW_FAX_OUT_FOLDER_ID");
        int faxIn = NativeFaxFolder(faxInSetting), faxOut = NativeFaxFolder(faxOutSetting);
        var nativeFaxMail = database is not null && Environment.GetEnvironmentVariable("DOCVIEW_EWS_ENABLED") == "1"
            ? new NativeMailDesktop(database, editingRuntime!.Artifacts, contentReader, propertyService!, logging) : null;
        if (database is not null && nativeSave is not null && (faxIn > 0 || faxOut > 0)) nativeFeatures = (nativeFeatures ?? new()) with
        {
            NativeFaxIncoming = faxIn > 0,
            NativeFaxOutgoing = faxOut > 0,
            NativeFax = (owner, direction, token) => NativeFaxDesktop.CreateAsync(owner, main!.NativeFeatureActor,
                direction == FaxDirection.Incoming ? faxIn : faxOut, direction, database, nativeSave, editingRuntime!.Artifacts, logging, token, nativeFaxMail, subscriptionFactory, sqlCatalog, profiles: externalProfiles)
        };
        static int NativeFaxFolder(string? setting) => string.IsNullOrWhiteSpace(setting) ? 0 :
            int.TryParse(setting, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int folder) && folder > 0
                ? folder : throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (database is not null && nativeSave is not null)
        {
            var directories = new ExternalDirectoryAccess(Environment.ProcessPath!);
            var externalFolders = new ExternalFolderCatalog(new SqlAuthorizedFaxFolderReader(database),
                new SqlExternalArchiveServerReader(database, database), directories);
            nativeFeatures = (nativeFeatures ?? new()) with
            {
                NativeIncomingFile = async (owner, path, token) =>
                {
                    if (!Path.IsPathFullyQualified(path)) throw new LegacyLaunchException("LaunchFilePathInvalid");
                    string normalized = Path.GetFullPath(path);
                    if (!ScanFileMetadata.Supports(normalized, IncomingFolderKind.SystemFolder))
                    {
                        if (!await directories.CanReadAsync(normalized, IncomingFolderKind.SystemFolder, token)) throw new LegacyLaunchException("LaunchFileFormatUnavailable");
                        return await nativeFeatures!.ExternalFolders!(owner, LegacyWorkspaceContext.SystemFolder, normalized, token);
                    }
                    string root = Path.GetDirectoryName(normalized) ?? throw new LegacyLaunchException("LaunchFileDirectoryUnavailable");
                    if (!await directories.CanReadAsync(root, IncomingFolderKind.SystemFolder, token)) throw new LegacyLaunchException("LaunchFileDirectoryUnavailable");
                    await using (var source = directories.Open(root, IncomingFolderKind.SystemFolder))
                        if (await source.FindAsync(Path.GetFileName(normalized), token) is null) throw new LegacyLaunchException("LaunchFileUnavailable");
                    return new NativeIncomingDesktop(root, main!.NativeFeatureActor, nativeSave, editingRuntime!.Artifacts, owner,
                        logging: logging, kind: IncomingFolderKind.SystemFolder, profiles: externalProfiles).CreateWindow(Path.GetFileName(normalized));
                },
                ExternalFolders = (owner, context, path, token) => NativeExternalFolders.CreateAsync(owner, main!.NativeFeatureActor,
                    new(context, path), externalFolders, directories, incomingRoot,
                    (parent, folder, root, cancellation) => NativeFaxDesktop.CreateAsync(parent, main!.NativeFeatureActor, folder.Id, folder.Direction,
                        database, nativeSave, editingRuntime!.Artifacts, logging, cancellation, nativeFaxMail, subscriptionFactory, sqlCatalog, externalFolders, root, externalProfiles),
                    (parent, root, kind) => new NativeIncomingDesktop(root, main!.NativeFeatureActor, nativeSave, editingRuntime!.Artifacts, parent,
                        logging: logging, kind: kind, profiles: externalProfiles).CreateWindow(), logging.CreateLogger<NativeExternalFolders>(), token),
                ResolveScannerFolder = token => externalFolders.ResolveScannerAsync(main!.NativeFeatureActor, incomingRoot, token),
                ResolveScannerFolders = token => externalFolders.ReadScannerRootsAsync(main!.NativeFeatureActor, incomingRoot, token)
            };
        }
        Task<(IPrintAdapter Adapter, IsolatedWindowsPrintAdapter Catalog, bool Enabled, string Printer)> CreateNativePrintAdapterAsync(int actor, DocumentImageMetadata image, CancellationToken token) =>
            CreateNativePrintAdapterForIdentityAsync(actor, image.DocumentId, image.ImageId, 0, null, token);
        async Task<(IPrintAdapter Adapter, IsolatedWindowsPrintAdapter Catalog, bool Enabled, string Printer)> CreateNativePrintAdapterForIdentityAsync(
            int actor, int documentId, int imageId, int formId, Guid? renditionRegistration, CancellationToken token,
            string? capturedPrinter = null, bool? capturedSubmissionEnabled = null)
        {
            string printer = capturedPrinter ?? ResolveNativePrinter();
            bool enabled = capturedSubmissionEnabled ?? Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_PRINT_ENABLED") == "1";
            var catalog = new IsolatedWindowsPrintAdapter(new NativePrintProcess(Environment.ProcessPath!, logging.CreateLogger<NativePrintProcess>()), actor, printer, enabled);
            try
            {
                IPrintAdapter adapter = catalog;
                if (Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_UDC_ENABLED") == "1")
                {
                    if (nativeSave is null) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
                    var captures = await NativeDocumentSaveDesktop.OpenUdcStoreAsync(actor, token);
                    adapter = new DurableUdcPrintAdapter(captures, catalog, capture =>
                        new IsolatedWindowsPrintAdapter(new NativePrintProcess(Environment.ProcessPath!, logging.CreateLogger<NativePrintProcess>()),
                            actor, printer, enabled, capture), actor, printer, documentId, imageId, Environment.ProcessPath!,
                        logging.CreateLogger<DurableUdcPrintAdapter>(), formId, renditionRegistration);
                }
                return (adapter, catalog, enabled, printer);
            }
            catch { await catalog.DisposeAsync(); throw; }
        }
        if (database is not null) nativeFeatures = (nativeFeatures ?? new()) with
        {
            NativePrint = async (owner, origin, image, token) =>
            {
                int actor = main!.NativeFeatureActor;
                var (adapter, catalogAdapter, enabled, printer) = await CreateNativePrintAdapterAsync(actor, image, token);
                var admission = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(database),
                    new SqlDocumentReleaseReasonProjector(database), new SqlArchiveDownloadAuditWriter(database),
                    logging.CreateLogger<DocumentReleaseAdmission>());
                ArchivePrintPreparation? preparation = null;
                try
                {
                    preparation = await ArchivePrintPreparation.OpenAsync(editingRuntime!.Artifacts, editingRuntime.Artifacts,
                        editingRuntime.Artifacts, contentReader, propertyService!, admission, origin, image,
                        new SqlPrintBusinessAudit(database), (IPrinterCatalog)adapter, actor, Environment.MachineName, enabled, token,
                        logging.CreateLogger<ArchivePrintPreparation>());
                    var request = new PrintRequest(Guid.NewGuid(), actor, printer, 1, PrintOrientation.Auto,
                        PrintScale.Fit, new(0, 0, 0, 0), true, [], preparation.Selection);
                    string journalPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "DocView", "NativePrint", actor.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    await Task.Run(() => Directory.CreateDirectory(journalPath), token);
                    var journal = new FileDeliveryAttemptStore(journalPath);
                    token.ThrowIfCancellationRequested();
                    var owned = preparation;
                    return PrintFeatureFactory.Create(owner, request, journal, owned, adapter,
                        returnToDocument: adapter is DurableUdcPrintAdapter ? (receipt, cancellation) => main!.ReturnUdcAndOpenAsync(owner, receipt.IntentId, null, cancellation) : null,
                        releaseAdapter: async () =>
                    { await ((IAsyncDisposable)adapter).DisposeAsync(); if (!ReferenceEquals(adapter, catalogAdapter)) await catalogAdapter.DisposeAsync(); await owned.DisposeAsync(); });
                }
                catch
                {
                    await ((IAsyncDisposable)adapter).DisposeAsync();
                    if (!ReferenceEquals(adapter, catalogAdapter)) await catalogAdapter.DisposeAsync();
                    if (preparation is not null) await preparation.DisposeAsync();
                    throw;
                }
            }
        };
        if (database is not null) nativeFeatures = (nativeFeatures ?? new()) with
        {
            NativeElectronicFormPrint = async (owner, origin, documentId, token) =>
            {
                int actor = main!.NativeFeatureActor;
                string printer = ResolveNativePrinter();
                bool enabled = Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_PRINT_ENABLED") == "1";
                var process = new NativePrintProcess(Environment.ProcessPath!, logging.CreateLogger<NativePrintProcess>());
                var chooserCatalog = new IsolatedWindowsPrintAdapter(process, actor, printer, enabled);
                try
                {
                    string? endpoint = await new SqlReportServiceConfigurationReader(database).ReadReportingServiceUrlAsync(token);
                    string[] origins = Uri.TryCreate(endpoint, UriKind.Absolute, out var configured) && configured.Scheme is "http" or "https" &&
                        configured.UserInfo.Length == 0 && configured.Fragment.Length == 0 ? [configured.GetLeftPart(UriPartial.Authority)] : [];
                    var reader = new SqlElectronicFormPrintReader(database);
                    var renderer = new IsolatedElectronicFormPrintRenderer(process, editingRuntime!.Artifacts, reader, endpoint, origins,
                        logging.CreateLogger<IsolatedElectronicFormPrintRenderer>());
                    string? UnavailableReason(ElectronicFormPrintTemplate row) => string.IsNullOrWhiteSpace(endpoint)
                        ? "Адрес сервера отчётов не настроен." : origins.Length != 1 ? "Настроенный адрес сервера отчётов недопустим."
                        : row.PrintType != 1 ? "Этот печатный шаблон HTML ещё не поддерживается."
                        : row.Url is not { Length: > 0 and <= 300 } || !row.Url.StartsWith('/') || row.Url.Any(char.IsControl)
                            ? "Путь отчёта недопустим." : null;
                    bool Supported(ElectronicFormPrintTemplate row) => UnavailableReason(row) is null;
                    var desktop = new NativeElectronicFormPrintDesktop(reader, renderer, editingRuntime.Artifacts, chooserCatalog, enabled, Supported,
                        async (chooser, facts, template, preparation, cancellation) =>
                        {
                            if (preparation.SourceMargins is not { } margins || preparation.Selection.Items.Length != 1 ||
                                preparation.Selection.Items[0].CapturedFacts.Source is not LocalOutputSource source)
                                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                            var (adapter, catalogAdapter, allowed, capturedPrinter) = await CreateNativePrintAdapterForIdentityAsync(
                                actor, facts.Document.DocumentId, 0, template.FormId, source.RegistrationId, cancellation, printer, enabled);
                            try
                            {
                                var request = new PrintRequest(Guid.NewGuid(), actor, capturedPrinter, 1, PrintOrientation.Auto,
                                    PrintScale.Original, margins, true, [], preparation.Selection, Form: null);
                                string journalPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "DocView", "NativePrint", actor.ToString(System.Globalization.CultureInfo.InvariantCulture));
                                await Task.Run(() => Directory.CreateDirectory(journalPath), cancellation);
                                cancellation.ThrowIfCancellationRequested();
                                return PrintFeatureFactory.Create(chooser, request, new FileDeliveryAttemptStore(journalPath), preparation, adapter,
                                    returnToDocument: adapter is DurableUdcPrintAdapter ? (receipt, ct) => main!.ReturnUdcAndOpenAsync(chooser, receipt.IntentId, null, ct) : null,
                                    releaseAdapter: async () =>
                                    { await ((IAsyncDisposable)adapter).DisposeAsync(); if (!ReferenceEquals(adapter, catalogAdapter)) await catalogAdapter.DisposeAsync(); });
                            }
                            catch
                            { await ((IAsyncDisposable)adapter).DisposeAsync(); if (!ReferenceEquals(adapter, catalogAdapter)) await catalogAdapter.DisposeAsync(); throw; }
                        }, logging, chooserCatalog.DisposeAsync, UnavailableReason);
                    return await desktop.CreateAsync(owner, origin, documentId, actor, token);
                }
                catch { await chooserCatalog.DisposeAsync(); throw; }
            }
        };
        if (database is not null && Environment.GetEnvironmentVariable("DOCVIEW_EWS_ENABLED") == "1")
        {
            var mail = new NativeMailDesktop(database, editingRuntime!.Artifacts, contentReader, propertyService!, logging, roles!.Persons,
                (owner, actor, token) => searchWorkflow.ChooseScopedAsync(owner, actor, "", token), webLookup.ChoosePersonsAsync);
            nativeFeatures = (nativeFeatures ?? new()) with
            {
                NativeMail = (owner, origin, image, response, token) => mail.CreateComposerAsync(owner, origin, image,
                    main!.NativeFeatureActor, response, token),
                NativeMailSelection = (owner, origin, ids, image, token) => mail.CreateSelectionComposerAsync(owner, origin, ids, image,
                    main!.NativeFeatureActor, token),
                NativeLocalMail = (owner, capture, name, provenance, token) => mail.CreateLocalComposerAsync(owner, capture, name, provenance, main!.NativeFeatureActor, token),
                NativeMailHistory = (owner, origin, image, token) => mail.CreateHistoryAsync(owner, origin, image, main!.NativeFeatureActor,
                    (response, cancellation) => { cancellation.ThrowIfCancellationRequested(); return main!.OpenNativeMailResponseAsync(origin, image, response); }, token)
            };
        }
        main = new MainWindow(model, demo, BorrowedDesktopLogs.Instance, logging.CreateLogger<MainWindow>(), documentSessions, renamer, creator, deleter, mover,
            employee => new DocumentWorkViewModel(employee, work, browser, creator, history),
            (source, ids, ending) => new WorkBatchViewModel(source.EmployeeId, ids, ending, batch, browser, creator, history), history,
            () => new MailingListViewModel(mailingService),
            (source, ids) => new MessageSendViewModel(source, ids, composeService, sendService, mailingService),
            logging.CreateLogger<NotificationQueue>(), notificationSource, simulateNotification, subscriptionFactory,
            CreateSearch, catalog,
            (kind, value, format, multiple) => new LookupViewModel(catalogBrowser, kind, value, format, multiple), searchResults, searchWorkflow,
            demo ? (demoProfile is null ? null : new JsonWorkspaceDisplayStore(demoProfile)) :
                new LegacyWorkspaceDisplayStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "display-profiles.json")),
            (destination, caption) => new FolderRulesViewModel(destination, caption, ruleService, browser, history), sharedService,
            demo ? null : publish => new SelectedImageFileObserver(copyReader, publish, logging.CreateLogger<SelectedImageFileObserver>()),
            electronicForms, webForms, (context, id, publish) => new DocumentWindow(new(context, id, CreateContentPreview(), ReadContentDetails, () => new MessageViewModel(messageBrowser)),
                electronicForms, webForms, logging.CreateLogger<DocumentWindow>(), demo ? null : new SelectedImageFileObserver(copyReader, publish, logging.CreateLogger<SelectedImageFileObserver>()),
                database is null ? null : CreateSignaturePanel, database is null ? null : CreateProperties,
                database is null ? null : CreateFormWorkflow, id => main!.PublishDocumentMutation(id), editingRuntime is null ? null : editingRuntime.CreateEntry,
                editingRuntime is null ? null : editingRuntime.CreateStampEntry,
                (origin, id, owner, token) => main!.CreateCapturedComposerAsync(origin, [id], owner, token)), webSelections, copyEvents,
            database is null ? null : CreateProperties, database is null ? null : CreateSignaturePanel, database is null ? null : CreateLinks,
            database is null ? null : CreateFormWorkflow, editingRuntime, CreateLocalOutput, demo ? DemoFeatureEntryComposition.Create(logging) : nativeFeatures, nativeSave,
            database is null ? null : CreateArchiveOutput,
            capture => new MessageSendViewModel(capture, new(composeService, ReadContentDetails), composeService, sendService, mailingService, catalogBrowser.SearchEmployeeNamesAsync),
            new(composeService, ReadContentDetails), operatorLanguage, externalProfiles);
        main.ConfigureDocumentHttpLinks60(database is null ? null : new SqlDocumentHttpLinkReader(database));
        main.ConfigureMenuWork60(batch);
        if (database is not null) main.ConfigureTypedFormMenus60(new TypedElectronicFormService60(
            new SqlTypedElectronicFormMenu60(database), new TypedElectronicFormAddress60()));
        using var errors = new DesktopExceptionObserver(application, main, logging.CreateLogger<DesktopExceptionObserver>(), main.RequestFatalShutdown, () => sink.DisposeAsync().AsTask());
        using var sqlNotificationsPresenter = new SqlErrorNotificationPresenter(main, sqlDiagnostics, () => operatorLanguage.UiLanguage);
        if (launches is not null)
        {
            setLaunchOwner(main);
            main.ConfigureLegacyLaunch(launches, database is null ? null : new(new SqlLegacyLaunchTargetReader(database), ReadContentDetails));
            main.ConfigureLegacyCallbacks(searchBrowser, database is null ? null : new SqlLegacySimilarLaunchReader(database),
                LegacyCallbackReply.ParseOrigins(Environment.GetEnvironmentVariable("DOCVIEW_LAUNCH_CALLBACK_ALLOWED_ORIGINS") ?? ""));
        }
        if (args.Length == 1 && Path.GetExtension(args[0]).Equals(".tif", StringComparison.OrdinalIgnoreCase) &&
            UdcPendingJob.TryReadIntent(Path.GetFileName(args[0]), out _))
        {
            if (nativeSave is null || Environment.GetEnvironmentVariable("DOCVIEW_NATIVE_UDC_ENABLED") != "1" ||
                !Path.IsPathFullyQualified(args[0]) || !UdcPendingJob.TryReadIntent(Path.GetFileName(args[0]), out var callbackIntent))
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            main.ConfigureUdcCallback(callbackIntent, args[0]);
        }
        if (nativeSave is not null) editingRuntime!.ConfigureNativeSaveAs((owner, editor, selected, token) =>
            nativeSave.ShowNewAsync(owner, editor.ArchiveKey?.Origin, token, editor: editor, selectedOnly: selected));
        if (nativeSave is not null) editingRuntime!.ConfigureNativeSave((owner, editor, token) =>
            nativeSave.ShowEditorReplacementAsync(owner, editor, token));
        if (nativeSave is not null) editingRuntime!.ConfigureNativeSelectionSave((owner, editor, capture, selection, token) =>
            nativeSave.ShowSelectionAsync(owner, editor, capture, selection, token));
        if (database is not null) editingRuntime!.ConfigureNativeDownload(async (owner, editor, selected, token) =>
        {
            if (editor.ArchiveKey is null) throw new DocumentContentException("Исходное изображение недоступно.");
            var access = new DocumentEditingAccessService(propertyService!, contentReader, logging.CreateLogger<DocumentEditingAccessService>());
            EditorArchiveSaveIntent capture;
            try { capture = await editor.CaptureArchiveOutputAsync(access, selected, token); }
            catch (DocumentSaveOperationException error) when (error.Issue is DocumentSaveIssue.Denied or DocumentSaveIssue.Conflict)
            { throw new DocumentContentException("Исходное изображение изменилось или недоступно."); }
            var baseline = capture.Source.Baseline;
            var preparation = new EditingDownloadPreparation(capture.Source, capture.Selection);
            var admission = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(database), new SqlDocumentReleaseReasonProjector(database),
                new SqlArchiveDownloadAuditWriter(database), logging.CreateLogger<DocumentReleaseAdmission>());
            var output = new ImageOutputWorkspace(editingRuntime!.Artifacts, contentReader, propertyService!, admission, sqlCatalog!, baseline.Properties.ActorId,
                Environment.MachineName, logging);
            var outputModel = new ImageOutputViewModel(OutputTransport.Download, output, logging, initialize: async cancellation =>
            {
                var artifact = await preparation.PrepareAsync(editingRuntime.Owners, cancellation);
                await output.AddCapturedAsync(baseline, artifact, preparation, () => editor.IsRevisionCurrent(capture.Source.GraphRevision), true, OutputTransport.Download, cancellation);
            });
            var window = new ArchiveImageOutputWindow(outputModel, logging)
            { Owner = owner, Title = "Выгрузка текущей редакции" };
            try { await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token); }
            finally { await window.CloseOwnedAsync(); }
        });
        if (database is not null)
        {
            async Task<EditorTransportOutputCapture> CaptureEditorOutputAsync(DocumentEditorViewModel editor, bool selected, OutputTransport transport, CancellationToken token)
            {
                if (editor.ArchiveKey is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                var access = new DocumentEditingAccessService(propertyService!, contentReader, logging.CreateLogger<DocumentEditingAccessService>());
                EditorArchiveSaveIntent capture;
                try { capture = await editor.CaptureArchiveOutputAsync(access, selected, token); }
                catch (DocumentSaveOperationException error) when (error.Issue is DocumentSaveIssue.Denied or DocumentSaveIssue.Conflict)
                { throw new DeliveryRefusalException(DeliveryIssue.SourceChanged); }
                return new(capture.Source, capture.Selection, transport);
            }
            var editorMail = new NativeMailDesktop(database, editingRuntime!.Artifacts, contentReader, propertyService!, logging, roles!.Persons,
                (owner, actor, token) => searchWorkflow.ChooseScopedAsync(owner, actor, "", token), webLookup.ChoosePersonsAsync);
            editingRuntime.ConfigureNativeEditorMail(async (owner, editor, selected, token) =>
            {
                var capture = await CaptureEditorOutputAsync(editor, selected, OutputTransport.Email, token);
                var window = await editorMail.CreateEditorComposerAsync(owner, capture, editingRuntime.Owners, token);
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                try { window.Show(); await OwnedEditorOutputWindow.ObserveAsync(window, closed.Task, token); }
                finally { await OwnedEditorOutputWindow.CloseAsync(window, closed.Task); }
            });
            editingRuntime.ConfigureNativeEditorPrint(async (owner, editor, selected, token) =>
            {
                var capture = await CaptureEditorOutputAsync(editor, selected, OutputTransport.Print, token);
                var baseline = capture.Source.Baseline;
                IPrintAdapter? adapter = null; IsolatedWindowsPrintAdapter? catalog = null;
                EditorPrintPreparation? preparation = null; EditorOutputFactsOwner? facts = null; PrintWindow? window = null;
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    bool enabled;
                    string printer;
                    (adapter, catalog, enabled, printer) = await CreateNativePrintAdapterAsync(baseline.Properties.ActorId, baseline.Image, token);
                    var admission = new DocumentReleaseAdmission(new SqlDocumentReleaseRightsReader(database), new SqlDocumentReleaseReasonProjector(database),
                        new SqlArchiveDownloadAuditWriter(database), logging.CreateLogger<DocumentReleaseAdmission>());
                    facts = await EditorOutputFactsOwner.OpenAsync(capture, editingRuntime.Owners, editingRuntime.Artifacts, contentReader,
                        propertyService!, admission, token, logging.CreateLogger<EditorOutputFactsOwner>());
                    preparation = new(facts, editingRuntime.Artifacts, new SqlPrintBusinessAudit(database), (IPrinterCatalog)adapter,
                        Environment.MachineName, enabled, logging.CreateLogger<EditorPrintPreparation>());
                    var request = new PrintRequest(Guid.NewGuid(), baseline.Properties.ActorId, printer, 1, PrintOrientation.Auto,
                        PrintScale.Fit, new(0, 0, 0, 0), true, [], preparation.Selection);
                    string journalPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "NativePrint",
                        baseline.Properties.ActorId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    await Task.Run(() => Directory.CreateDirectory(journalPath), token);
                    var ownedPreparation = preparation;
                    window = PrintFeatureFactory.Create(owner, request, new FileDeliveryAttemptStore(journalPath), preparation, adapter,
                        returnToDocument: adapter is DurableUdcPrintAdapter ? (receipt, cancellation) => main!.ReturnUdcAndOpenAsync(owner, receipt.IntentId, null, cancellation) : null,
                        releaseAdapter: async () => { await ((IAsyncDisposable)adapter).DisposeAsync(); if (!ReferenceEquals(adapter, catalog)) await catalog.DisposeAsync(); await ownedPreparation.DisposeAsync(); });
                    window.Closed += (_, _) => closed.TrySetResult(); window.Show();
                    await OwnedEditorOutputWindow.ObserveAsync(window, closed.Task, token);
                }
                finally
                {
                    if (window is not null) await OwnedEditorOutputWindow.CloseAsync(window, closed.Task);
                    else
                    {
                        try { if (adapter is not null) await ((IAsyncDisposable)adapter).DisposeAsync(); if (catalog is not null && !ReferenceEquals(adapter, catalog)) await catalog.DisposeAsync(); }
                        finally { if (preparation is not null) await preparation.DisposeAsync(); else if (facts is not null) await facts.DisposeAsync(); else await capture.DisposeAsync(); }
                    }
                }
            });
        }
        main.ConfigureConsoleLaunch(sink.SetConsoleEnabledAsync);
        main.ConfigureStartupNews(database is null ? null : new SqlStartupNewsReader(database), webForms.AllowedOrigins,
            startup.LaunchRequest?.Commands.Any(x => x is TrayLaunch) == true);
        await ShowAndJoinAsync(application, main, splash, startupToken);
        return errors.ExitCode != 0 ? errors.ExitCode : main.ShutdownExitCode;
    }
}

