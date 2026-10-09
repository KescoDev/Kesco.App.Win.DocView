using System.IO;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using PageRequest = DocView.Domain.PageRequest;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Assembly Views = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly List<string> checks = [];
    private static readonly Fixture fixture = new();
    private static Window main = null!;
    private static SimulatedArchiveReader work = null!;
    private static SimulatedCatalogStore catalog = null!;
    private static MessageComposeService compose = null!;
    private static MessageSendService sender = null!;
    private static MailingListService mailing = null!;
    private static OperatorLanguageViewModel language = null!;
    private static IDisposable? languageScope;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (2 or 5) || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1])) return 2;
        var admission = System.Diagnostics.Stopwatch.StartNew();
        while (!File.Exists(args[0])) { if (admission.Elapsed.TotalSeconds > 30) return 2; Thread.Sleep(20); }
        if (args.Length == 5) return args[2] == "HostName" ? CheckAppHostAsync(args[1],args[3],args[4]).GetAwaiter().GetResult() : 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(args[1]); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error is InvalidOperationException ? error.Message : failure); }
            finally
            {
                foreach (Window own in app.Windows.Cast<Window>().Reverse().ToArray()) own.Close();
                await WaitAsync(() => app.Windows.Count == 0);
                File.WriteAllText(Path.Combine(args[1], "merge-only-smoke.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0, Scope = "ExactMergedMainChildPreferencesCapturedSyntheticMessageAndInitialCloseNoLiveSqlOrExternalSend",
                    Checks = checks, FailureType = failure, RemainingOwnWindows = app.Windows.Count,
                    WpfAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Views.Location)))
                }, new JsonSerializerOptions { WriteIndented = true }));
                languageScope?.Dispose(); if (language is not null) await language.DisposeAsync();
                catalog?.Dispose(); app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private static async Task RunAsync(string evidence)
    {
        work = new(); catalog = CatalogDemo.Create(work); compose = new(fixture);
        sender = new(fixture, new(work, NullLogger<WorkBatchService>.Instance), NullLogger<MessageSendService>.Instance);
        mailing = new(new SimulatedMailingListStore(), NullLogger<MailingListService>.Instance);
        var reads = new MessageReadService(work, NullLogger<MessageReadService>.Instance);
        var history = new WorkHistoryViewModel(new(new(work, NullLogger<WorkBatchService>.Instance), messages: reads));
        ArchiveViewModel? archive = null;
        var marks = new MessageReadViewModel(reads, history, () => archive!.ReconcileReadAsync());
        archive = new(new(work, NullLogger<ArchiveBrowser>.Instance), readMarks: marks);
        var browser = new CatalogBrowser(catalog, catalog, catalog, catalog, NullLogger<CatalogBrowser>.Instance);
        var mainType = Views.GetType("DocView.Presentation.Wpf.MainWindow", true)!;
        language = new(new SimulatedOperatorLanguageStore(), NullLogger.Instance);
        languageScope = (IDisposable)Views.GetType("DocView.Presentation.Wpf.DesktopLanguagePresentation",true)!
            .GetConstructors(Private).Single().Invoke([System.Windows.Application.Current.Dispatcher,language]);
        var constructor = mainType.GetConstructors(Private).Single();
        var values = new Dictionary<string, object?>
        {
            ["model"] = archive, ["demo"] = true, ["logs"] = new Noop(), ["logger"] = NullLogger.Instance,
            ["history"] = history, ["catalog"] = new CatalogViewModel(browser),
            ["mailingFactory"] = (Func<MailingListViewModel>)(() => new(mailing)),
            ["lookupFactory"] = (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, value, format, multiple) => new(browser, kind, value, format, multiple)),
            ["contextSendFactory"] = (Func<CapturedMessageDocumentSelection, MessageSendViewModel>)CreateModel,
            ["messageSelectionAuthority"] = new MessageDocumentSelectionController(compose, fixture.Read),
            ["language"] = language, ["displayStore"] = new Profiles()
        };
        var childFactoryType = constructor.GetParameters().Single(parameter => parameter.Name == "documentWindowFactory").ParameterType;
        var childParameters = childFactoryType.GetMethod("Invoke")!.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
        values["documentWindowFactory"] = Expression.Lambda(childFactoryType,
            Expression.Convert(Expression.Call(typeof(Program).GetMethod(nameof(CreateChild), BindingFlags.Static | BindingFlags.NonPublic)!, childParameters), childFactoryType.GetGenericArguments()[^1]), childParameters).Compile();
        main = (Window)constructor.Invoke(constructor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
        main.Show(); main.WindowState = WindowState.Normal;
        var workspace = (ArchiveWorkspaceViewModel)mainType.GetField("workspace", Private)!.GetValue(main)!;
        await WaitAsync(() => !(bool)mainType.GetField("initializingWorkspace", Private)!.GetValue(main)! && archive.Documents.Count > 0);
        Require(new WindowInteropHelper(main).Handle != 0, "ActualMainHwnd");
        Require(language.Current == "ru", "MergedLanguageStartupAndContextSendConstructorCoexist");
        var preferences = (WorkspaceDisplayViewModel)mainType.GetProperty("LocalDisplayPreferences",Private)!.GetValue(main)!;
        Require(preferences.Current.Layout.LoadMessagesFirst && !preferences.Current.Layout.ShowPagesPanel, "MainLoadsSyntheticPreferencesBeforeNavigation");
        var send = Find<Button>(main, "Archive.SendMessage");
        Require(!send.IsEnabled, "EmptySelectionDisablesRootSend");
        await workspace.SelectDocumentsAsync([workspace.Documents[0]]);
        Require(send.IsEnabled, "WorkSelectionEnablesRootSend");
        await ((AsyncUiCommand)send.Command).ExecuteAsync(); var workComposer = await ComposerAsync(main);
        Require(Find<Button>(workComposer, "Send.SendRemove").IsEnabled, "ManageableWorkRetainsSendAndDel");
        await CloseAsync(workComposer); await WaitAsync(() => send.IsEnabled);
        await workspace.GoToCatalogAsync(1001); await WaitAsync(() => workspace.Details?.DocumentId == 1001 && !workspace.IsBusy);
        Require(!workspace.IsWork && send.IsEnabled, "CatalogSelectionEnablesSameRootSend");
        await ((AsyncUiCommand)send.Command).ExecuteAsync(); var catalogComposer = await ComposerAsync(main);
        Require(!Find<Button>(catalogComposer, "Send.SendRemove").IsEnabled && Find<Button>(catalogComposer, "Send.Send").IsEnabled, "CatalogSendAndDelDisabledWhileSendEnabled");
        Require(fixture.Reads.Any(origin => origin is CatalogDocumentContext or DocumentNodeContext), "ActualCatalogContextReachesSourceAuthority");
        Find<TextBox>(catalogComposer, "Send.Common").Text = "Synthetic proof";
        var model = Controller(catalogComposer); model.CheckAll(true);
        Find<Button>(catalogComposer, "Send.Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => model.Result?.Status == MessageSendStatus.Completed);
        Require(fixture.Writes == 1 && !Find<Button>(catalogComposer, "Send.Send").IsEnabled, "ConfirmedSyntheticSendCannotRepeatFromActualWindow");
        await ScreenshotAsync(catalogComposer, Path.Combine(evidence, "catalog-composer.png"));
        await CloseAsync(catalogComposer);
        await (Task)mainType.GetMethod("OpenDocumentAsync", Private)!.Invoke(main, [new DocumentNodeContext(1001), 1001, CancellationToken.None])!;
        var child = main.OwnedWindows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Document.Window");
        await WaitAsync(() => Find<Button>(child, "Document.SendMessage").IsEnabled);
        var childModel = (DocumentWindowViewModel)child.GetType().GetField("controller",Private)!.GetValue(child)!;
        Require(childModel.MessagePosition == 2 && Find<ComboBox>(child,"Document.MessagePlacement").SelectedIndex == 2,
            "MergedChildPreferencesRestoreBeforeInitialAndCapturedAction");
        Require((bool)typeof(PreviewViewModel).GetField("loadMessagesFirst",Private)!.GetValue(childModel.Preview)! && !childModel.Preview.ThumbnailsVisible,
            "ChildLoadAndThumbnailBindingsRetained");
        var barrier = (TaskCompletionSource)child.GetType().GetField("loaded",Private)!.GetValue(child)!;
        Require(barrier.Task.IsCompletedSuccessfully,"MergedLoadedBarrierSignalsActualLoaded");
        Find<Button>(child, "Document.SendMessage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var childComposer = await ComposerAsync(child);
        Require(new WindowInteropHelper(child).Handle != 0 && childComposer.Owner == child, "ActualChildDocumentOwnsCapturedComposer");
        Require(!Find<Button>(childComposer, "Send.SendRemove").IsEnabled, "ChildDocumentDoesNotAcquireWorkRemoval");
        await CloseAsync(child);
        Require(!child.IsVisible && !childComposer.IsVisible, "ParentCloseCancelsAndDrainsActualComposerBeforeChildCloses");
        Require(child.GetType().GetField("loadPreferences",Private)!.GetValue(child) is null,"ClosedChildDetachesPreferenceBinding");
        fixture.DelayId = 1002;
        await (Task)mainType.GetMethod("OpenDocumentAsync",Private)!.Invoke(main,[new DocumentNodeContext(1002),1002,CancellationToken.None])!;
        var pending = main.OwnedWindows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window)=="Document.Window");
        await fixture.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var initial = (Task)pending.GetType().GetField("initial",Private)!.GetValue(pending)!;
        Require(!initial.IsCompleted,"ActualInitialReadPendingBeforeClose");
        var launch = (Task)pending.GetType().GetMethod("ApplyLaunchSelectionAsync",Private)!.Invoke(pending,[new OpenDocumentLaunch(1002,null),CancellationToken.None])!;
        Require(!launch.IsCompleted,"LaunchWaitsForInitialNotOnlyLoaded");
        await CloseAsync(pending);
        Require(initial.IsCompleted && fixture.CancelledReads==1 && !pending.IsVisible,"CloseBeforeInitialCancelsAndJoinsOwnedRead");
        try { await launch; throw new InvalidOperationException("ClosedLaunchAccepted"); }
        catch (LegacyLaunchException) { checks.Add("ClosedLaunchRejectedAfterInitialDrain"); }
        await CloseAsync(main); Require(!main.IsVisible, "RootOwnShutdownCompletes");
    }
    private static MessageSendViewModel CreateModel(CapturedMessageDocumentSelection capture) => new(capture, new(compose, fixture.Read), compose, sender, mailing);
    private static Window CreateChild(DocumentReadContext origin, int id, Action<DatabaseNotification> publish)
    {
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentWindow", true)!;
        var constructor = type.GetConstructors(Private).Single();
        var controller = new DocumentWindowViewModel(origin, id, new PreviewViewModel(new DocumentPreview(new EmptyImages(), new Renderer(), NullLogger<DocumentPreview>.Instance)), fixture.Read,
            () => new MessageViewModel(new MessageBrowser(new PassiveMessages(),NullLogger<MessageBrowser>.Instance),()=>3));
        var messageType = constructor.GetParameters().Single(parameter => parameter.Name == "messageFactory").ParameterType;
        var parameters = messageType.GetMethod("Invoke")!.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
        var call = Expression.Call(Expression.Constant(main, main.GetType()), main.GetType().GetMethod("CreateCapturedComposerAsync", Private)!,
            parameters[0], Expression.NewArrayInit(typeof(int), parameters[1]), parameters[2], parameters[3], Expression.Constant(null, typeof(ComposeMessageLaunch)));
        // IReadOnlyList<int> is implemented by the captured one-element array; no mutable root selection is borrowed.
        var factory = Expression.Lambda(messageType, call, parameters).Compile();
        var values = new Dictionary<string, object?> { ["controller"] = controller, ["forms"] = null, ["configuration"] = null, ["logger"] = NullLogger.Instance, ["messageFactory"] = factory };
        return (Window)constructor.Invoke(constructor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
    }
    private static MessageSendViewModel Controller(Window window) => (MessageSendViewModel)window.GetType().GetField("controller", Private)!.GetValue(window)!;
    private static async Task<Window> ComposerAsync(Window owner)
    {
        await WaitAsync(() => owner.OwnedWindows.Cast<Window>().Any(window => AutomationProperties.GetAutomationId(window) == "Send.Window"));
        var window = owner.OwnedWindows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Send.Window");
        await WaitAsync(() => Controller(window).CanEdit); Require(new WindowInteropHelper(window).Handle != 0, "ActualComposerHwnd"); return window;
    }
    private static async Task CloseAsync(Window window)
    {
        var method = window.GetType().GetMethod("CloseOwnedAsync", Private);
        if (method is not null) await ((Task)method.Invoke(window, null)!).WaitAsync(TimeSpan.FromSeconds(10));
        else { window.Close(); await WaitAsync(() => !window.IsVisible); }
    }
    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement
    {
        if (root is T value && AutomationProperties.GetAutomationId(value) == id) return value;
        foreach (var child in Children(root)) { var found = FindOrNull<T>(child, id); if (found is not null) return found; }
        throw new InvalidOperationException("Missing " + id);
    }
    private static T? FindOrNull<T>(DependencyObject root, string id) where T : FrameworkElement
    { if (root is T value && AutomationProperties.GetAutomationId(value) == id) return value; foreach (var child in Children(root)) { var found = FindOrNull<T>(child, id); if (found is not null) return found; } return null; }
    private static IEnumerable<DependencyObject> Children(DependencyObject root)
    { for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) yield return VisualTreeHelper.GetChild(root, index); }
    private static async Task WaitAsync(Func<bool> ready)
    { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)); while (!ready()) { timeout.Token.ThrowIfCancellationRequested(); await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); } }
    private static void Require(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }
    private static async Task ScreenshotAsync(Window window, string file)
    {
        await Dispatcher.Yield(DispatcherPriority.Render); var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(file); encoder.Save(stream);
    }
    private sealed class Noop : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class Fixture : IMessageComposeReader, IMessageSendStore
    {
        internal int Writes; internal readonly List<DocumentReadContext> Reads = [];
        internal int DelayId, CancelledReads;
        internal readonly TaskCompletionSource ReadEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents, CancellationToken token) => Task.FromResult<MessageComposeContext?>(new(1, [new(1, "Self"), new(2, "Synthetic recipient")]));
        internal async Task<DocumentDetails?> Read(DocumentReadContext origin, int id, CancellationToken token)
        {
            Reads.Add(origin);
            if(id==DelayId)
            {
                ReadEntered.TrySetResult();
                try { await new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task.WaitAsync(token); }
                catch(OperationCanceledException) { CancelledReads++; throw; }
            }
            return new(id,"Synthetic","PDF","",null,"",0,null,default,default);
        }
        public Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message, CancellationToken token) { Writes++; return Task.FromResult<MessageQueuedReceipt?>(new(Writes, message.DocumentId)); }
        public Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token) => Task.FromResult(true);
    }
    private sealed class Profiles : IWorkspaceDisplayStore
    {
        private WorkspaceDisplayPreferences value = new(new(SubWindowMessagePlacement:2,ShowPagesPanel:false){LoadMessagesFirst=true},[]);
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token)=>Task.FromResult(value);
        public Task WriteAsync(WorkspaceDisplayPreferences snapshot,CancellationToken token){value=snapshot;return Task.CompletedTask;}
    }
    private sealed class PassiveMessages : IMessageReader
    {
        public Task<MessagePage?> ReadAsync(WorkFolderKey folder,int id,PageRequest page,CancellationToken token)=>Task.FromResult<MessagePage?>(new([],false));
        public Task<MessagePage?> ReadInContextAsync(DocumentReadContext origin,int id,PageRequest page,CancellationToken token)=>Task.FromResult<MessagePage?>(new([],false));
    }
    private sealed class EmptyImages : IDocumentImageCatalog
    {
        public Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int id, int page, CancellationToken token) => Task.FromResult<DocumentImage?>(null);
        public Task<DocumentImage?> FindMainImageInContextAsync(DocumentReadContext origin, int id, int page, CancellationToken token) => Task.FromResult<DocumentImage?>(null);
    }
    private sealed class Renderer : IImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token) => throw new InvalidOperationException("NoImageMustRender");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
