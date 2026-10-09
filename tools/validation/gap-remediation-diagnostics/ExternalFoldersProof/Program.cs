using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Assembly Views = typeof(IncomingFilesWindow).Assembly;
    private static readonly List<string> checks = [];
    private static readonly List<AcquisitionViewModel> incomingModels = [];
    private static readonly List<int> openedFaxFolders = [];
    private static readonly Ports ports = new();
    private static SimulatedCatalogStore? catalogStore;
    private static string localRoot = "", remoteRoot = "";
    private static int forbiddenEffects;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--native-incoming-worker") return IncomingFileWorker.RunAsync(args[1], args[2]).GetAwaiter().GetResult();
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(args[0]); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error); }
            finally
            {
                try { foreach (Window own in app.Windows.Cast<Window>().Reverse().ToArray()) own.Close(); await WaitAsync(() => app.Windows.Count == 0); }
                catch (Exception error) { failure ??= error.GetType().Name; exit = 1; }
                File.WriteAllText(Path.Combine(args[0], "external-folders.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0, Scope = "ActualMainTreeMenusExternalNavigatorAndIncomingFaxWindowsWithSyntheticSqlPortsActualLocalAndAuthorizedSmbNoImportOrExternalSend",
                    Checks = checks, FailureType = failure, ForbiddenEffects = forbiddenEffects, RemainingOwnWindows = app.Windows.Count,
                    OwnFixture = new DirectoryInfo(localRoot).Name,
                    WpfAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Views.Location))),
                    InfrastructureSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(IsolatedNetworkIncomingFileSource).Assembly.Location)))
                }, new JsonSerializerOptions { WriteIndented = true }));
                catalogStore?.Dispose(); app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private static async Task RunAsync(string evidence)
    {
        string fixture = "agent-b-external-" + Guid.NewGuid().ToString("N");
        localRoot = Path.Combine(@"C:\docView_migration\TestArchive\SmbSaveSimulator", fixture);
        remoteRoot = @"\\localhost\DocViewMigration_SaveSim\" + fixture;
        Directory.CreateDirectory(localRoot); Directory.CreateDirectory(Path.Combine(localRoot, "child"));
        await File.WriteAllBytesAsync(Path.Combine(localRoot, "scan_20261009123045.pdf"), [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(localRoot, "ordinary.png"), [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(localRoot, "child", "nested.tif"), [1, 2, 3]);
        ports.Rows.AddRange([new(3, FaxDirection.Incoming, "Incoming one", localRoot), new(8, FaxDirection.Incoming, "Incoming two", localRoot),
            new(12, FaxDirection.Outgoing, "Outgoing", localRoot)]);
        var dirs = new ExternalDirectoryAccess(Environment.ProcessPath!);
        var profiles = new JsonExternalListProfileStore(Path.Combine(evidence, "profiles"));
        var folderCatalog = new ExternalFolderCatalog(ports, ports, dirs);
        var create = Views.GetType("DocView.Presentation.Wpf.NativeExternalFolders", true)!.GetMethod("CreateAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        Task<Window> External(Window owner, LegacyWorkspaceContext kind, string? path, CancellationToken token)
            => (Task<Window>)create.Invoke(null, [owner, 7, new ExternalContextLocation(kind, path), folderCatalog, dirs, localRoot,
                (Func<Window, AuthorizedFaxFolder, string, CancellationToken, Task<Window>>)Fax,
                (Func<Window, string, IncomingFolderKind, Window>)Incoming, NullLogger.Instance, token])!;
        Task<Window> Fax(Window owner, AuthorizedFaxFolder folder, string root, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); openedFaxFolders.Add(folder.Id);
            var fax = new FaxPorts(folder.Id, folder.Direction);
            return Task.FromResult<Window>(FaxFeatureFactory.Create(owner, new(7, folder.Id, folder.Direction, false), new SimulatedDeliveryAttemptStore(), fax, fax, profiles: profiles));
        }
        Window Incoming(Window owner, string root, IncomingFolderKind kind)
        {
            var source = dirs.Open(root, kind);
            var window = AcquisitionFeatureFactory.Create(owner, source, 7, AcquisitionMode.NewDocument, null, new NeverSave(), new SimulatedDeliveryAttemptStore(), profiles: profiles,
                context: kind == IncomingFolderKind.Scanner ? LegacyWorkspaceContext.Scaner : LegacyWorkspaceContext.SystemFolder);
            incomingModels.Add((AcquisitionViewModel)window.DataContext); return window;
        }
        var featuresType = Views.GetType("DocView.Presentation.Wpf.FeatureEntryPoints", true)!;
        var featuresCtor = featuresType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderByDescending(c => c.GetParameters().Length).First();
        async Task<Window> LaunchFile(Window owner, string path, CancellationToken token)
        {
            await using (var probe = dirs.Open(Path.GetDirectoryName(path)!, IncomingFolderKind.SystemFolder))
                if (await probe.FindAsync(Path.GetFileName(path), token) is null) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            var fileView = Incoming(owner, Path.GetDirectoryName(path)!, IncomingFolderKind.SystemFolder);
            ((AcquisitionViewModel)fileView.DataContext).ConfigureInitialFile(Path.GetFileName(path)); return fileView;
        }
        var features = featuresCtor.Invoke(featuresCtor.GetParameters().Select(p => p.Name switch
        {
            "ExternalFolders" => (object)(Func<Window, LegacyWorkspaceContext, string?, CancellationToken, Task<Window>>)External,
            "NativeIncomingFile" => (Func<Window, string, CancellationToken, Task<Window>>)LaunchFile,
            _ => p.DefaultValue
        }).ToArray());
        var work = new SimulatedArchiveReader(); catalogStore = CatalogDemo.Create(work);
        var browser = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
        var archive = new ArchiveViewModel(new(work, NullLogger<ArchiveBrowser>.Instance));
        var mainType = Views.GetType("DocView.Presentation.Wpf.MainWindow", true)!;
        var ctor = mainType.GetConstructors(Private).Single();
        var arguments = new Dictionary<string, object?>
        {
            ["model"] = archive, ["demo"] = true, ["logs"] = new Noop(), ["logger"] = NullLogger.Instance,
            ["catalog"] = new CatalogViewModel(browser), ["featureEntries"] = features,
            ["lookupFactory"] = (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, value, format, multiple) => new(browser, kind, value, format, multiple))
        };
        var main = (Window)ctor.Invoke(ctor.GetParameters().Select(p => arguments.TryGetValue(p.Name!, out var argument) ? argument : p.DefaultValue).ToArray());
        main.Show(); main.WindowState = WindowState.Normal;
        var workspace = (ArchiveWorkspaceViewModel)mainType.GetField("workspace", Private)!.GetValue(main)!;
        await WaitAsync(() => !(bool)mainType.GetField("initializingWorkspace", Private)!.GetValue(main)! && workspace.Documents.Count > 0);
        Require(new WindowInteropHelper(main).Handle != 0, "ActualMainHwnd");
        Require(workspace.Folders.OfType<ExternalNavigationNode>().Count() == 4, "AllFourExternalRootsInCommonTree");
        var originalContext = workspace.ReadContext; await workspace.SelectDocumentsAsync([workspace.Documents[0]]); var originalSelection = workspace.CaptureMessageSelection();
        int draftReviews = 0; workspace.ConfigureNavigationGuard(_ => { draftReviews++; return Task.FromResult(false); }, NullLogger.Instance);
        var menu = Find<MenuItem>(main, "Menu.GotoFax"); Require(menu.IsEnabled, "FaxMenuAvailableWithoutConfiguredSingleFolder");
        await ((AsyncUiCommand)menu.Command).ExecuteAsync();
        var faxNavigator = await NavigatorAsync(LegacyWorkspaceContext.FaxIn);
        var faxModel = (ExternalContextProjection)faxNavigator.DataContext;
        Require(new WindowInteropHelper(faxNavigator).Handle != 0 && faxModel.Page!.Items.Length == 2, "ActualNavigatorShowsBothAuthorizedFaxFolders");
        Require(originalContext == workspace.ReadContext && originalSelection.SequenceEqual(workspace.CaptureMessageSelection()) && draftReviews == 0, "IndependentExternalOpenPreservesArchiveSelectionAndDirtyGuard");
        var faxList = Find<DataGrid>(faxNavigator, "External.Folders"); faxList.SelectedItem = faxModel.Page!.Items[1];
        await ClickAsync(faxNavigator, "External.Open", () => openedFaxFolders.Count == 1);
        Require(openedFaxFolders.SequenceEqual([8]), "CapturedSecondFaxFolderOpensActualFaxWindow");
        var faxChild = appWindow<FaxWindow>(faxNavigator); await WaitAsync(() => ((FaxViewModel)faxChild.DataContext).Page is not null);
        Require(new WindowInteropHelper(faxChild).Handle != 0, "ActualFaxChildHwnd");
        ports.Rows.RemoveAll(folder => folder.Id == 8);
        await ClickAsync(faxNavigator, "External.Open", () => !faxModel.IsBusy && faxModel.Status.Contains("Нет права"));
        Require(openedFaxFolders.Count == 1, "RevokedCapturedFaxCannotOpenAnotherChild");
        await ClickAsync(faxNavigator, "External.Refresh", () => !faxModel.IsBusy && faxModel.Page?.Items.Length == 1);
        Require(faxModel.Selected is null && !Find<Button>(faxNavigator, "External.Open").IsEnabled, "RefreshClearsRevokedRowAndOpenCapability");
        await ((AsyncUiCommand)Find<MenuItem>(main, "Menu.GotoFaxOut").Command).ExecuteAsync();
        var outgoing = await NavigatorAsync(LegacyWorkspaceContext.FaxOut);
        Require(((ExternalContextProjection)outgoing.DataContext).Page!.Items.Single().Fax!.Direction == FaxDirection.Outgoing, "SeparateOutgoingDirectionIsNotIncomingAuthority");
        await ((AsyncUiCommand)Find<MenuItem>(main, "Menu.GotoScan").Command).ExecuteAsync();
        var scan = await NavigatorAsync(LegacyWorkspaceContext.Scaner); var scanModel = (ExternalContextProjection)scan.DataContext;
        Require(scanModel.Page!.Items.Single().Caption == "child", "ActualScannerNavigatorLazilyShowsSubfolder");
        Find<DataGrid>(scan, "External.Folders").SelectedItem = scanModel.Page.Items[0];
        await ClickAsync(scan, "External.Navigate", () => !scanModel.IsBusy && scanModel.Location.Path!.EndsWith("child"));
        Require(scanModel.CanBack && scanModel.Page!.Items.IsEmpty, "ChildEmptyPageRetainsBackAndFileOpen");
        await ClickAsync(scan, "External.Back", () => !scanModel.IsBusy && scanModel.Location.Path == localRoot);
        Require(!scanModel.CanBack && scanModel.Page!.Items.Length == 1, "ActualBackFreshlyRestoresParentFolder");
        await ClickAsync(scan, "External.Open", () => incomingModels.Count == 1 && !incomingModels[0].IsBusy && incomingModels[0].Page is not null);
        Require(incomingModels[0].Page!.Items.Single().RelativeName == "scan_20261009123045.pdf", "ScannerChildRetainsPdfTifFormatAndParsedMetadata");
        Require(incomingModels[0].Page!.Items[0].DisplayDate == new DateTime(2026, 10, 9, 12, 30, 45), "ScannerChildOriginalLocalTimestamp");
        var scannerFiles = Find<DataGrid>(appWindow<IncomingFilesWindow>(scan), "B17.Files");
        scannerFiles.Columns[2].Width = 333; scannerFiles.Columns[2].DisplayIndex = 0; scannerFiles.Columns[1].Visibility = Visibility.Collapsed;
        var system = await External(main, LegacyWorkspaceContext.SystemFolder, remoteRoot, CancellationToken.None); system.Show();
        var systemModel = (ExternalContextProjection)system.DataContext;
        await WaitAsync(() => systemModel.Page is not null && !systemModel.IsBusy);
        Require(systemModel.Page!.Items.Single().DirectoryName == "child", "ActualSmbIsolatedFolderNavigation");
        await ClickAsync(system, "External.Open", () => incomingModels.Count == 2 && !incomingModels[1].IsBusy && incomingModels[1].Page is not null);
        Require(incomingModels[1].Page!.Items.Length == 2, "OrdinarySmbChildIncludesRasterUnlikeScanner");
        Require(incomingModels[0].Page!.Items.Length == 1 && originalContext == workspace.ReadContext && draftReviews == 0, "ThreeIndependentContextsDoNotRetargetEachOtherOrParentDraft");
        await CloseAsync(system); await CloseAsync(scan); await CloseAsync(outgoing); await CloseAsync(faxNavigator);
        var persisted = await profiles.ReadAsync(LegacyWorkspaceContext.Scaner, CancellationToken.None);
        Require(persisted is not null && persisted.Columns.Single(column => column.Key == nameof(IncomingFile.RelativeName)) is { Position: 0, Width: 333 } &&
            !persisted.Columns.Single(column => column.Key == nameof(IncomingFile.Description)).Visible, "ActualScannerWidthOrderVisibilityPersistAfterOwnedClose");
        var ordinaryProfile = await profiles.ReadAsync(LegacyWorkspaceContext.SystemFolder, CancellationToken.None);
        Require(ordinaryProfile is null || ordinaryProfile.Columns.Single(column => column.Key == nameof(IncomingFile.RelativeName)).Width != 333 &&
            ordinaryProfile.Columns.Single(column => column.Key == nameof(IncomingFile.Description)).Visible, "ScannerProfileCannotOverwriteOrdinaryFolderProfile");
        var tree = Find<TreeView>(main, "Archive.Folders");
        var scanRoot = workspace.Folders.OfType<ExternalNavigationNode>().Single(node => node.Kind == LegacyWorkspaceContext.Scaner);
        Find<ScrollViewer>(tree, "").ScrollToBottom();
        await WaitAsync(() => tree.ItemContainerGenerator.ContainerFromItem(scanRoot) is TreeViewItem);
        ((TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(scanRoot)).SetCurrentValue(TreeViewItem.IsSelectedProperty, true);
        var reopened = await NavigatorAsync(LegacyWorkspaceContext.Scaner); var reopenedModel = (ExternalContextProjection)reopened.DataContext;
        Require(originalContext == workspace.ReadContext && draftReviews == 0, "ActualCommonTreeItemOpensExternalOwnerWithoutDirtyNavigation");
        await ClickAsync(reopened, "External.Open", () => incomingModels.Count == 3 && !incomingModels[2].IsBusy && incomingModels[2].Page is not null);
        var restored = Find<DataGrid>(appWindow<IncomingFilesWindow>(reopened), "B17.Files");
        Require(restored.Columns[2].Width.Value == 333 && restored.Columns[2].DisplayIndex == 0 && restored.Columns[1].Visibility == Visibility.Collapsed, "ActualReopenedScannerAppliesIndependentProfile");
        await CloseAsync(reopened);
        Require(System.Windows.Application.Current.Windows.Count == 1, "NavigatorCloseDrainsAllOwnedIncomingFaxAndSmbHelpers");
        var launchReceipt = await (Task<LegacyLaunchReceipt>)mainType.GetMethod("ExecuteLegacyLaunchAsync", Private)!.Invoke(main,
            [new OpenFileLaunch(Path.Combine(localRoot, "ordinary.png")), CancellationToken.None])!;
        await WaitAsync(() => incomingModels.Count == 4 && incomingModels[3].Page is not null && !incomingModels[3].IsBusy);
        var launched = appWindow<IncomingFilesWindow>(main);
        Require(launchReceipt.Outcome == LegacyLaunchOutcome.Completed && incomingModels[3].Selected.Single().RelativeName == "ordinary.png" &&
            Find<DataGrid>(launched, "B17.Files").SelectedItem is IncomingFile { RelativeName: "ordinary.png" }, "ActualMainTypedFileLaunchDisplaysExactSourceSelectionWithoutImport");
        Require(originalContext == workspace.ReadContext && draftReviews == 0, "FileLaunchPreservesDirtyArchiveParent");
        Require(forbiddenEffects == 0, "NavigationNeverSavesSendsOrMutates");
        await CloseAsync(main); Require(System.Windows.Application.Current.Windows.Count == 0, "ActualMainClosed");

        async Task<Window> NavigatorAsync(LegacyWorkspaceContext kind)
        {
            Window? result = null;
            await WaitAsync(() => (result = System.Windows.Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.DataContext is ExternalContextProjection model && model.Location.Kind == kind && model.Page is not null && !model.IsBusy)) is not null);
            return result!;
        }
        static T appWindow<T>(Window owner) where T : Window => System.Windows.Application.Current.Windows.OfType<T>().Single(w => w.Owner == owner);
    }
    private static async Task ClickAsync(Window window, string id, Func<bool> completed)
    {
        var button = Find<Button>(window, id); Require(button.IsEnabled, id + "Enabled");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await WaitAsync(completed);
    }
    private static async Task CloseAsync(Window window)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); window.Closed += (_, _) => closed.TrySetResult(); window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
    private static async Task WaitAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (!condition()) { if (DateTime.UtcNow >= deadline) throw new TimeoutException("Proof observation expired"); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); }
    }
    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T value && AutomationProperties.GetAutomationId(value) == id) return value;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            try { return Find<T>(VisualTreeHelper.GetChild(root, index), id); } catch (KeyNotFoundException) { }
        // Menu children are not necessarily connected to the visual tree until the popup opens.
        if (root is ItemsControl items) foreach (var child in items.Items.OfType<DependencyObject>())
            try { return Find<T>(child, id); } catch (KeyNotFoundException) { }
        throw new KeyNotFoundException(id);
    }
    private static void Require(bool condition, string code) { if (!condition) throw new InvalidOperationException(code); checks.Add(code); }
    private sealed class Noop : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class NeverSave : IAcquisitionSaveConsumer
    {
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        { forbiddenEffects++; throw new InvalidOperationException("SaveMustNotRun"); }
    }
    private sealed class Ports : IAuthorizedFaxFolderReader, IExternalArchiveServerReader
    {
        internal readonly List<AuthorizedFaxFolder> Rows = [];
        public Task<AuthorizedFaxFolderPage> ReadAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token)
            => Task.FromResult(new AuthorizedFaxFolderPage(Rows.Where(row => row.Direction == direction).Skip(offset).Take(100).ToImmutableArray(), false));
        public Task<AuthorizedFaxFolder?> FindAsync(int actor, int folder, FaxDirection direction, bool russian, CancellationToken token)
            => Task.FromResult(Rows.SingleOrDefault(row => row.Id == folder && row.Direction == direction));
        public Task<IReadOnlyList<ExternalArchiveServer>> ReadAsync(int actor, CancellationToken token) => throw new InvalidOperationException("ConfiguredAbsoluteFoldersMustNotDiscover");
    }
    private sealed class FaxPorts(int folder, FaxDirection direction) : IFaxWorkspaceStore, IFaxFileLocator
    {
        public ValueTask<FaxPage> ListAsync(FaxPageRequest request, CancellationToken token)
        { if (request.FolderId != folder || request.Direction != direction) throw new InvalidOperationException("FaxChildRetargeted"); return ValueTask.FromResult(new FaxPage([], false)); }
        public ValueTask<FaxSummary?> ReadAsync(int actorId, int faxId, CancellationToken token) => ValueTask.FromResult<FaxSummary?>(null);
        public ValueTask<DeliveryReceipt> MutateAsync(FaxMutation mutation, CancellationToken token) { forbiddenEffects++; throw new InvalidOperationException("MutationMustNotRun"); }
        public ValueTask<IIncomingFileRead?> OpenAsync(int actorId, FaxSummary fax, CancellationToken token) => ValueTask.FromResult<IIncomingFileRead?>(null);
    }
}
