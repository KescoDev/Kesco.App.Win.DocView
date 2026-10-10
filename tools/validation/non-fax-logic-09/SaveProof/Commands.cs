using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static TaskCompletionSource? scannerEntered, scannerRelease;
    private static DocumentReadContext? scannerOrigin;
    private static int scannerDocument, scannerFactories, scannerReleases, scannerLists, scannerCaptures, helpFactories;

    private static async Task RunCommandsAsync(bool modal = false)
    {
        var reader = new SimulatedArchiveReader();
        using var catalogStore = CatalogDemo.Create(reader);
        var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
        var content = new SimulatedDocumentContent((_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        var preview = new PreviewViewModel(new DocumentContentCatalog(content, content, new NoCommandPixels(), NullLogger<DocumentContentCatalog>.Instance));
        var archive = new ArchiveViewModel(new(reader, NullLogger<ArchiveBrowser>.Instance), preview);
        var type = Views.GetType("DocView.Presentation.Wpf.MainWindow", true)!;
        var entryType = Views.GetType("DocView.Presentation.Wpf.FeatureEntryPoints", true)!;
        var entryConstructor = entryType.GetConstructors().Single();
        var methods = new Dictionary<string, string> { ["ScannerAdd"] = nameof(ScannerCommandWindowAsync), ["NativeHelp"] = nameof(HelpCommandWindowAsync), ["ExternalFolders"] = nameof(NoExternalFolderFactory) };
        var entries = entryConstructor.Invoke(entryConstructor.GetParameters().Select(parameter => methods.TryGetValue(parameter.Name!, out var method)
            ? Delegate.CreateDelegate(parameter.ParameterType, typeof(Program).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!) : parameter.DefaultValue).ToArray());
        var values = new Dictionary<string, object?>
        {
            ["model"] = archive,
            ["demo"] = true,
            ["logs"] = new CommandNoop(),
            ["logger"] = NullLogger.Instance,
            ["catalog"] = new CatalogViewModel(catalog),
            ["featureEntries"] = entries,
            ["lookupFactory"] = (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, value, format, multiple) => new(catalog, kind, value, format, multiple))
        };
        var constructor = type.GetConstructors(Internal).Single();
        var main = (Window)constructor.Invoke(constructor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
        try
        {
            main.Show();
            await CommandReadyAsync(() => !(bool)type.GetField("initializingWorkspace", Internal)!.GetValue(main)!);
            CheckCommand(new WindowInteropHelper(main).Handle != 0, "ActualMainHwnd");
            var workspace = (ArchiveWorkspaceViewModel)type.GetField("workspace", Internal)!.GetValue(main)!;
            var rows = workspace.Documents.Take(2).ToArray(); CheckCommand(rows.Length == 2, "ControlledRows");
            Task Invoke(string name) => (Task)type.GetMethod(name, Internal)!.Invoke(main, null)!;

            var display = (WorkspaceDisplayViewModel)type.GetField("display", Internal)!.GetValue(main)!;
            foreach (var style in new[] { DocumentListStyle.Work, DocumentListStyle.Found })
            {
                var profile = display.Profile(style);
                display.SetProfile(profile with { Columns = profile.Columns.Select(column => column with { Width = 300 }).ToArray() });
            }
            await InvokeRegisteredMenuAsync(main, "Menu.ResetColumns");
            CheckCommand(display.Profile(DocumentListStyle.Work).Columns.Single(column => column.Field == DocumentSortField.Title).Width == 210 &&
                display.Profile(DocumentListStyle.Found).Columns.Single(column => column.Field == DocumentSortField.Title).Width == 210,
                "ActualResetCommandClearsMultipleNonFaxProfiles");
            rows = workspace.Documents.Take(2).ToArray();

            await workspace.SelectDocumentsAsync([rows[0]]);
            var capturedOrigin = workspace.ReadContext;
            scannerEntered = Signal(); scannerRelease = Signal();
            var menuOpen = InvokeRegisteredMenuAsync(main, "Menu.ScannerAdd"); await scannerEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var open = Invoke("OpenNativeScannerAddAsync");
            var duplicate = Invoke("OpenNativeScannerAddAsync"); CheckCommand(ReferenceEquals(open, duplicate), "DuplicateScannerAdmissionBorrowsOwnedTask");
            await workspace.SelectDocumentsAsync([rows[1]]); scannerRelease.TrySetResult(); await Task.WhenAll(open, menuOpen);
            scannerEntered = scannerRelease = null;
            CheckCommand(scannerFactories == 1 && scannerDocument == rows[0].DocumentId && scannerOrigin == capturedOrigin,
                "ScannerTargetCapturedBeforeFactoryAwait");
            var scanner = System.Windows.Application.Current.Windows.Cast<Window>().OfType<ScannerWindow>().Single();
            CheckCommand(scanner.Owner == main && scanner.IsVisible, "ActualOwnedScannerView");
            scanner.Close(); await CommandReadyAsync(() => !scanner.IsVisible);
            CheckCommand(scannerReleases == 1 && scannerCaptures == 0, "ScannerCloseReleasesAdapterWithoutDeviceCapture");
            CheckCommand(workspace.Details?.DocumentId == rows[1].DocumentId, "ScannerCloseKeepsIndependentShellSelection");

            await InvokeRegisteredMenuAsync(main, "Menu.LegacyHelp"); await Invoke("OpenNativeHelpAsync");
            CheckCommand(helpFactories == 1, "ExplicitHelpSingleOwnedViewWithoutShowNewsPreference");
            var help = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => window != main);
            CheckCommand(help.Owner == main && help.IsVisible, "ActualOwnedReadOnlyBrowserViewUnavailableSource");
            help.Close(); await CommandReadyAsync(() => !help.IsVisible);

            if (modal) await RunOwnedModalActivationAsync(main);
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), Environment.TickCount, Key.F1)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            main.RaiseEvent(key);
            await CommandReadyAsync(() => helpFactories == 2);
            help = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => window != main);
            CheckCommand(key.Handled && help.Owner == main && help.IsVisible, "ActualMainF1OpensOwnedHelp");
            help.Close(); await CommandReadyAsync(() => !help.IsVisible);

            scannerEntered = Signal(); scannerRelease = Signal();
            var pending = Invoke("OpenNativeScannerAddAsync"); await scannerEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            main.Close(); await CommandReadyAsync(() => !main.IsVisible);
            try { await pending; throw new InvalidOperationException("Pending scanner did not cancel"); }
            catch (OperationCanceledException) { }
            CheckCommand(System.Windows.Application.Current.Windows.Count == 0 && scannerFactories == 2 && scannerReleases == 1,
                "ParentCloseCancelsPendingFactoryAndJoinsAllOwnedWindows");
            CheckCommand((int)type.GetProperty("ShutdownExitCode", Internal)!.GetValue(main)! == 0, "NormalMainResourceDrain");
        }
        finally
        {
            scannerRelease?.TrySetResult();
            main.Close();
            // Cleanup must not replace the original proof failure.
            try { await CommandReadyAsync(() => !main.IsVisible); }
            catch (OperationCanceledException) { }
        }
    }

    private static async Task InvokeRegisteredMenuAsync(Window main, string id)
    {
        IEnumerable<DependencyObject> Children(DependencyObject root)
        {
            yield return root;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
                if (child is DependencyObject dependency)
                    foreach (var descendant in Children(dependency)) yield return descendant;
        }
        var item = Children(main).OfType<MenuItem>().Single(menu => AutomationProperties.GetAutomationId(menu) == id);
        if (item.Command is not AsyncUiCommand command || !command.CanExecute(null) || !item.IsEnabled)
            throw new InvalidOperationException("RegisteredMenuCapabilityUnavailable:" + id);
        var peer = FrameworkElementAutomationPeer.CreatePeerForElement(item) ?? new MenuItemAutomationPeer(item);
        var invoke = (IInvokeProvider?)peer.GetPattern(PatternInterface.Invoke)
            ?? throw new InvalidOperationException("RegisteredMenuInvokeUnavailable:" + id);
        // Invoke the actual production MenuItem automation provider; no private handler
        // call, replacement menu or synthetic business command is used for entry.
        invoke.Invoke();
        await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await command.ExecutionTask;
        CheckCommand(true, "RegisteredMenuAutomationInvoke:" + id);
    }

    private static async Task<Window> ScannerCommandWindowAsync(Window owner, DocumentReadContext origin, int documentId, CancellationToken token)
    {
        scannerFactories++; scannerOrigin = origin; scannerDocument = documentId;
        scannerEntered?.TrySetResult();
        if (scannerRelease is not null) await scannerRelease.Task.WaitAsync(token);
        token.ThrowIfCancellationRequested();
        return AcquisitionFeatureFactory.CreateScanner(owner, new NoCommandDevice(),
            (_, _) => throw new InvalidOperationException("No scanner capture authorized"),
            () => { scannerReleases++; return ValueTask.CompletedTask; });
    }

    private static Task<Window> HelpCommandWindowAsync(Window owner, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); helpFactories++;
        var type = Views.GetType("DocView.Presentation.Wpf.StartupNewsWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, Internal, null, [new NoHelpAddress(), new HashSet<string>(), NullLogger.Instance], null)!;
        window.Owner = owner; return Task.FromResult(window);
    }
    private static Task<Window> NoExternalFolderFactory(Window owner, LegacyWorkspaceContext context, string? path, CancellationToken token) =>
        throw new InvalidOperationException("Folder selection must be cancelled; no external folder operation authorized.");
    private static async Task CommandReadyAsync(Func<bool> ready)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!ready()) await Task.Delay(20, limit.Token);
    }
    private static void CheckCommand(bool passed, string name)
    {
        cases.Add(new { Name = name, Passed = passed });
        if (!passed) throw new InvalidOperationException(name);
    }
    private sealed class NoCommandPixels : IImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int rotation, int width, int height, CancellationToken token)
            => throw new InvalidOperationException("No archive pixels authorized in this command proof");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class NoCommandDevice : IScannerDeviceAdapter
    {
        public ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token)
        { token.ThrowIfCancellationRequested(); scannerLists++; return ValueTask.FromResult<IReadOnlyList<ScannerDevice>>([]); }
        public ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string deviceId, CancellationToken token)
            => throw new InvalidOperationException("No device selected");
        public ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request, CancellationToken token)
        { scannerCaptures++; throw new InvalidOperationException("No capture authorized"); }
    }
    private sealed class NoHelpAddress : IStartupNewsReader
    { public Task<string?> ReadChangesAddressAsync(CancellationToken token) => Task.FromResult<string?>(null); }
    private sealed class CommandNoop : IAsyncDisposable
    { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
