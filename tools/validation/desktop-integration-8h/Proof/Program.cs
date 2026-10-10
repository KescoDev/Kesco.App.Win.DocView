using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Expression = System.Linq.Expressions.Expression;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Assembly Views = typeof(PrintWindow).Assembly;
    private static readonly List<string> checks = [];
    private static readonly List<MutationPorts> mutations = [];
    private static TaskCompletionSource? constructionStarted, constructionGate;
    private static bool revoked;
    private static Guid recoveredId;
    private static int imagePrints, formRenders, catalogReleases, printAdapterReleases, submissions;
    private static FormPorts? formPorts;
    private static ElectronicFormPrintPreparation? formPreparation;
    private static ProcessEditingArtifactProvider? artifacts;
    private static string? artifactRoot;
    private static CopySourceProof? copySource;
    private static int copies, imageDeletes;
    private static int copyDestination;
    private static EditorArchiveSaveIntent? copiedIntent;
    private static readonly List<DocumentImageDeletionService> imageServices = [];
    private static ArchiveWorkspaceViewModel? copyWorkspace;
    private static Window? copyPeer;
    private static string evidence = "";
    private static SimulatedDocumentContent? childContent;
    private static DocumentDetails? childDetails;
    private static DocumentSaveIssue? recoveryRefused;
    private static bool unsupportedHtml;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--native-print-worker", var pipe]) return ControlledReportWorker.Worker(pipe);
        if (args.Length != 1) return 2;
        evidence = args[0];
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int result = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(); result = 0; }
            catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error); }
            finally
            {
                try
                {
                    foreach (Window window in app.Windows.Cast<Window>().Reverse().ToArray()) window.Close();
                    await WaitAsync(() => app.Windows.Count == 0);
                    foreach (var mutation in mutations) await mutation.Boundary.DisposeAsync();
                    foreach (var service in imageServices) await service.DisposeAsync();
                    if (copySource is not null) await copySource.DisposeAsync();
                    if (artifacts is not null) await artifacts.DisposeAsync();
                    if (artifactRoot is not null)
                    {
                        foreach (string directory in Directory.EnumerateDirectories(artifactRoot))
                        {
                            Require(!Directory.EnumerateFileSystemEntries(directory).Any(), "OwnedArtifactDirectoryEmpty"); Directory.Delete(directory);
                        }
                        Require(!Directory.EnumerateFileSystemEntries(artifactRoot).Any(), "OwnedArtifactRootEmpty"); Directory.Delete(artifactRoot);
                    }
                }
                catch (Exception error) { failure ??= error.GetType().Name; Console.Error.WriteLine(error); result = 1; }
                File.WriteAllText(Path.Combine(args[0], "desktop.json"), JsonSerializer.Serialize(new
                {
                    Success = result == 0, Scope = "ActualMainMenuOwnedWpfWindowsControlledMutationJournalAndSoapActualReportWorkerAndTiffImagingNoDatabaseOrPhysicalDeviceWrites",
                    Checks = checks, FailureType = failure, MutationWrites = mutations.Sum(port => port.Writes), PhysicalSubmissions = submissions,
                    FormRenders = formRenders, CatalogReleases = catalogReleases, PrintAdapterReleases = printAdapterReleases,
                    Copies = copies, ImageDeletes = imageDeletes,
                    RemainingOwnWindows = app.Windows.Count, WpfSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Views.Location))),
                    CoreSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(DocumentEditorViewModel).Assembly.Location)))
                }, new JsonSerializerOptions { WriteIndented = true })); app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }

    private static async Task RunAsync()
    {
        var archiveReader = new SimulatedArchiveReader(); using var catalogStore = CatalogDemo.Create(archiveReader);
        var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
        var content = new SimulatedDocumentContent((_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        var preview = new PreviewViewModel(new DocumentContentCatalog(content, content, new NoImageRenderer(), NullLogger<DocumentContentCatalog>.Instance));
        var archive = new ArchiveViewModel(new(archiveReader, NullLogger<ArchiveBrowser>.Instance), preview);
        var mainType = Views.GetType("DocView.Presentation.Wpf.MainWindow", true)!;
        var entriesType = Views.GetType("DocView.Presentation.Wpf.FeatureEntryPoints", true)!;
        var entriesCtor = entriesType.GetConstructors().Single();
        var methods = new Dictionary<string, string> { ["NativeArchiveMutation"] = nameof(MutationWindowAsync),
            ["NativeArchiveMutationRecovery"] = nameof(RecoveryWindowAsync), ["NativeImageDeleteRecovery"] = nameof(RecoveryWindowAsync),
            ["NativePrint"] = nameof(ImagePrintWindowAsync), ["NativeElectronicFormPrint"] = nameof(FormPrintWindowAsync) };
        methods.Add("NativeImageDelete", nameof(ImageDeleteWindowAsync));
        methods.Add("NativeCopySelection", nameof(CopyAsync)); methods.Add("NativeCopySource", nameof(CopyEditor));
        var entries = entriesCtor.Invoke(entriesCtor.GetParameters().Select(parameter => methods.TryGetValue(parameter.Name!, out var method)
            ? Delegate.CreateDelegate(parameter.ParameterType, typeof(Program).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!) : parameter.DefaultValue).ToArray());
        var language = new OperatorLanguageViewModel(new SimulatedOperatorLanguageStore(), NullLogger.Instance);
        using var languageScope = (IDisposable)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DesktopLanguagePresentation", true)!, Private,
            null, [System.Windows.Application.Current.Dispatcher, language], null)!;
        var values = new Dictionary<string, object?> { ["model"] = archive, ["demo"] = true, ["logs"] = new Noop(), ["logger"] = NullLogger.Instance,
            ["catalog"] = new CatalogViewModel(catalog), ["featureEntries"] = entries, ["language"] = language,
            ["lookupFactory"] = (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, value, format, multiple) => new(catalog, kind, value, format, multiple)) };
        var ctor = mainType.GetConstructors(Private).Single();
        var documentFactoryType = ctor.GetParameters().Single(parameter => parameter.Name == "documentWindowFactory").ParameterType;
        var factoryParameters = documentFactoryType.GetGenericArguments().Take(3).Select(Expression.Parameter).ToArray();
        values.Add("documentWindowFactory", Expression.Lambda(documentFactoryType, Expression.Convert(Expression.Call(typeof(Program).GetMethod(nameof(DocumentWindow), BindingFlags.Static | BindingFlags.NonPublic)!, factoryParameters),
            documentFactoryType.GetGenericArguments()[3]), factoryParameters).Compile());
        childContent = content;
        var main = (Window)ctor.Invoke(ctor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray()); main.Show();
        await WaitAsync(() => !(bool)mainType.GetField("initializingWorkspace", Private)!.GetValue(main)!);
        Require(new WindowInteropHelper(main).Handle != 0, "ActualMainHwnd");
        var workspace = (ArchiveWorkspaceViewModel)mainType.GetField("workspace", Private)!.GetValue(main)!;
        var shell = (ArchiveShellViewModel)mainType.GetField("shell", Private)!.GetValue(main)!;
        var rows = workspace.Documents.Take(3).ToArray(); Require(rows.Length == 3, "ControlledWorkspaceRows");
        async Task Select(params ArchiveDocumentRow[] selected) { await workspace.SelectDocumentsAsync(selected); mainType.GetMethod("UpdateState", Private)!.Invoke(main, null); }
        AsyncUiCommand Command(string id)
        {
            var menu = Find<MenuItem>(main, id); Require(ReferenceEquals(menu.Command, shell.Commands[id]), "ActualMenuBorrowsShell_" + id);
            return (AsyncUiCommand)menu.Command!;
        }

        await Select(rows[0]); var delete = Command("Menu.NativeDocumentDelete");
        childDetails = workspace.Details;
        constructionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously); constructionGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var admitted = delete.ExecuteAsync(); await constructionStarted.Task;
        var duplicate = delete.ExecuteAsync(); Require(!delete.CanExecute(null) && !Command("Menu.NativeMerge").CanExecute(null), "PendingNativeAdmissionRejectsDuplicateAndConflict");
        await Select(rows[1]); constructionGate.TrySetResult(); await admitted; await duplicate; constructionGate = constructionStarted = null;
        var first = mutations.Single(); Require(first.First.Properties.DocumentId == rows[0].DocumentId, "SelectionSwitchCannotRedirectCapturedDelete");
        await first.Model!.ConfirmCommand.ExecuteAsync(); await first.Model.ConfirmCommand.ExecuteAsync();
        Require(first.Writes == 1 && first.Model.Outcome == DocumentArchiveReviewOutcome.ServerConfirmed, "ActualMenuDeleteConfirmedOnce");
        first.View!.Close(); await WaitAsync(() => !first.View.IsVisible);
        Require(workspace.Details?.DocumentId == rows[1].DocumentId, "MutationClosePreservesUnrelatedSelection");

        await Select(rows[0], rows[1]); var merge = Command("Menu.NativeMerge"); Require(merge.CanExecute(null), "ExactlyTwoRowsEnableActualMerge");
        await merge.ExecuteAsync(); var merged = mutations.Last();
        Require(merged.First.Properties.DocumentId == rows[0].DocumentId && merged.Second!.Properties.DocumentId == rows[1].DocumentId, "MergeCapturesActualFirstSecondOrder");
        await merged.Model!.ConfirmCommand.ExecuteAsync(); Require(merged.Writes == 1, "ActualMenuMergeOneDispatch"); merged.View!.Close(); await WaitAsync(() => !merged.View.IsVisible);

        await Select(rows[0]); revoked = true; await delete.ExecuteAsync(); revoked = false;
        Require(mutations.Count == 2 && archive.Error.Length > 0, "RevokedFactoryHasVisibleRefusalAndNoWrite");
        await delete.ExecuteAsync(); var unknown = mutations.Last(); unknown.LoseReply = true;
        await unknown.Model!.ConfirmCommand.ExecuteAsync(); Require(unknown.Model.Outcome == DocumentArchiveReviewOutcome.OutcomeUnknown && unknown.Writes == 1, "ActualMenuUnknownIsNotSuccess");
        unknown.View!.Close(); await WaitAsync(() => !unknown.View.IsVisible);
        var feedback = (TextBlock)mainType.GetField("nativeSaveFeedback", Private)!.GetValue(main)!;
        Require(feedback.Text.Contains(unknown.Last!.OperationId.ToString("D")) && feedback.Text.Contains("не подтверждён"), "UnknownShowsExactRecoveryGuid");
        await Select(rows[2]); var operation = unknown.Last.OperationId;
        var promptInteraction = main.Dispatcher.InvokeAsync(() =>
        {
            var prompt = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "NativeRecovery.Window");
            try
            {
                var id = Find<TextBox>(prompt, "NativeRecovery.OperationId"); id.Text = "invalid";
                Find<Button>(prompt, "NativeRecovery.Open").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(prompt.IsVisible && Find<TextBlock>(prompt, "NativeRecovery.Status").Text.Length > 0, "ActualRecoveryRejectsInvalidGuid");
                Find<ComboBox>(prompt, "NativeRecovery.Kind").SelectedIndex = 1; id.Text = operation.ToString("D");
                Find<Button>(prompt, "NativeRecovery.Open").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            catch { prompt.Close(); throw; }
        });
        await Command("Menu.NativeExactRecovery").ExecuteAsync(); await promptInteraction.Task;
        Require(recoveredId == operation && unknown.Writes == 1, "ActualRecoveryUsesHistoricalGuidWithoutResend");
        var recovery = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Controlled.Recovery");
        Require(workspace.Details?.DocumentId == rows[2].DocumentId, "RecoveryDoesNotBorrowCurrentSelectionAuthority"); recovery.Close();
        foreach (var failure in new[] { (DocumentSaveIssue.Denied, "недоступна текущему оператору", "ForeignActor"),
            (DocumentSaveIssue.ReconciliationRequired, "отсутствует", "MissingRecord") })
        {
            recoveryRefused = failure.Item1;
            var refusedPrompt = main.Dispatcher.InvokeAsync(() =>
            {
                var prompt = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "NativeRecovery.Window");
                try
                {
                    Find<ComboBox>(prompt, "NativeRecovery.Kind").SelectedIndex = 1;
                    Find<TextBox>(prompt, "NativeRecovery.OperationId").Text = operation.ToString("D");
                    Find<Button>(prompt, "NativeRecovery.Open").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                catch { prompt.Close(); throw; }
            });
            await Command("Menu.NativeExactRecovery").ExecuteAsync(); await refusedPrompt.Task;
            Require(feedback.Text.Contains(failure.Item2) && unknown.Writes == 1 && workspace.Details?.DocumentId == rows[2].DocumentId,
                "ActualRecoveryNamedRefusalNoReplay_" + failure.Item3);
        }
        recoveryRefused = null;

        await Select(rows[0]); await Command("Menu.Print").ExecuteAsync();
        var imagePrint = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Controlled.ImagePrint"); imagePrint.Close();
        Require(imagePrints == 1, "ActualMenuImagePrintRegression");
        copySource = new(workspace.ReadContext!, preview.SelectedImage!, content); await copySource.OpenAsync();
        copyWorkspace = workspace; copyPeer = new Window { Owner = main, Width = 300, Height = 120, Content = new TextBox { Text = "Owned shared draft input" } }; copyPeer.Show();
        mainType.GetMethod("UpdateState", Private)!.Invoke(main, null);
        var copy = Command("Menu.NativeCopy"); Require(copy.CanExecute(null), "ActualCopyMenuRequiresExactOwnedEditor");
        var copyPrompt = main.Dispatcher.InvokeAsync(() =>
        {
            var prompt = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "NativeCopy.Window");
            try
            {
                var target = Find<ComboBox>(prompt, "NativeCopy.Destination");
                target.SelectedItem = target.Items.Cast<ArchiveDocumentRow>().Single(row => row.DocumentId == rows[2].DocumentId);
                Find<CheckBox>(prompt, "NativeCopy.SelectedPages").IsChecked = true;
                Find<Button>(prompt, "NativeCopy.Continue").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            catch { prompt.Close(); throw; }
        });
        await copy.ExecuteAsync(); await copyPrompt.Task;
        Require(copies == 1 && copyDestination == rows[2].DocumentId && copiedIntent!.Selection.EditingPages.Length == 1 && copySource.Editor!.IsDirty,
            "ActualCopyMenuCapturesExplicitDestinationAndSelectedPagesPreservingDirtyDraft");
        Require(copyPeer.IsEnabled, "CopyRestoresOwnedPeerInputAfterCapturedDispatch"); copyPeer.Close(); copyPeer = null;
        var copyCancel = main.Dispatcher.InvokeAsync(() =>
        {
            var prompt = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "NativeCopy.Window");
            Find<Button>(prompt, "NativeCopy.Cancel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        });
        await copy.ExecuteAsync(); await copyCancel.Task; Require(copies == 1, "ActualCopyCancelHasNoDispatch");
        await Command("Menu.NativeImageDelete").ExecuteAsync();
        var imageDelete = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => window.DataContext is DocumentImageDeletionViewModel);
        var imageModel = (DocumentImageDeletionViewModel)imageDelete.DataContext; await imageModel.DeleteCommand.ExecuteAsync(); await imageModel.DeleteCommand.ExecuteAsync();
        Require(imageDeletes == 1 && imageModel.Result?.Outcome == DocumentImageDeletionOutcome.OutcomeUnknown, "ActualImageDeleteMenuOneDispatchUnknownNoRetry");
        imageDelete.Close(); await WaitAsync(() => !imageDelete.IsVisible);
        foreach (string locale in new[] { "en", "et", "ru" })
        {
            await language.SaveAsync(locale);
            Require(Find<MenuItem>(main, "Menu.NativeDocumentDelete").Header?.ToString() == UiTextCatalog.Translate("Удалить документ…", locale), "ActualNativeMenuLiveLocale_" + locale);
        }
        content.Set(new(rows[1].DocumentId, null, true, [])); await Select(rows[1]);
        Require(preview.SelectedImage is null && preview.SelectedVariant?.Kind == ContentVariantKind.ElectronicData && Command("Menu.Print").CanExecute(null), "ImagelessElectronicFormEnablesActualPrintMenuWithoutEmail");
        await Command("Menu.Print").ExecuteAsync();
        var chooser = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "ElectronicForm.Print.Window");
        var choice = (ElectronicFormPrintChoiceViewModel)chooser.DataContext; await choice.OpenAsync();
        var print = System.Windows.Application.Current.Windows.Cast<Window>().OfType<PrintWindow>().Single();
        Require(new WindowInteropHelper(print).Handle != 0 && print.Owner == chooser && formRenders == 1, "ActualMenuChooserReportWorkerOwnedPrintChild");
        var printModel = (PrintViewModel)print.DataContext;
        Require(printModel.Draft.Form is null && printModel.Draft.Scale == PrintScale.Original && printModel.Draft.Selection.Items.Single().CapturedFacts.Source is LocalOutputSource &&
            !printModel.Draft.Selection.Items.Single().CapturedFacts.Rights.Email, "ActualPreparedRenditionNoFakeArchiveImageOrEmail");
        var page = printModel.Draft.Selection.Items.Single().Editing!.Pages[0]; await printModel.PreviewAsync(page.Id);
        Require(printModel.Preview is { Width: > 0 }, "ActualReportTiffNativePreviewPixels");
        await choice.OpenAsync(); Require(formRenders == 1, "ChooserNeverRendersTwice");
        print.Close(); await WaitAsync(() => !print.IsVisible && printAdapterReleases == 1);
        await WaitAsync(() => formPreparation!.Selection.Items.Length == 1 && (object?)chooser.GetType().GetField("preparation", Private)!.GetValue(chooser) is null);
        Require(chooser.IsVisible && catalogReleases == 0, "PrintChildClosedReleasesPreparationBeforeChooser");
        chooser.Close(); await WaitAsync(() => !chooser.IsVisible); Require(catalogReleases == 1 && submissions == 0, "ChooserCatalogSingleReleaseNoPhysicalSubmission");
        unsupportedHtml = true; await Command("Menu.Print").ExecuteAsync(); unsupportedHtml = false;
        chooser = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "ElectronicForm.Print.Window");
        Require(!Find<Button>(chooser, "ElectronicForm.Print.Prepare").IsEnabled && formRenders == 1, "ActualHtmlChooserUnavailableWithoutWorkerOrPrinterAttempt");
        chooser.Close(); await WaitAsync(() => !chooser.IsVisible); Require(catalogReleases == 2, "UnsupportedChooserAlsoReleasesOwnedCatalogOnce");
        await Command("Menu.NativeElectronicDelete").ExecuteAsync(); var eform = mutations.Last();
        await eform.Model!.ConfirmCommand.ExecuteAsync(); Require(eform.Writes == 1 && eform.ConfirmationCount == 2, "ActualElectronicDeleteMenuSecondWholeDocumentConfirmation");
        eform.View!.Close(); await WaitAsync(() => !eform.View.IsVisible);

        await language.SaveAsync("en"); await PreferenceProof.RunAsync(main, checks); await language.SaveAsync("ru");
        mainType.GetMethod("QueueMessageNotice", Private)!.Invoke(main, [rows[0].DocumentId]);
        await WaitAsync(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(window => AutomationProperties.GetAutomationId(window) == "Messages.Notice.Window"));
        mainType.GetMethod("QueueMessageNotice", Private)!.Invoke(main, [rows[1].DocumentId]);
        var notice = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Messages.Notice.Window");
        Find<Button>(notice, "Messages.Notice.Open").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await WaitAsync(() => System.Windows.Application.Current.Windows.Cast<Window>().Any(window => AutomationProperties.GetAutomationId(window) == "Messages.Notice.Window" &&
            Find<TextBlock>(window, "Messages.Notice.DocumentId").Text == rows[1].DocumentId.ToString()));
        Require(System.Windows.Application.Current.Windows.Cast<Window>().Any(window => AutomationProperties.GetAutomationId(window) == "Document.Window"), "ActualNoticeOpenCreatesCapturedOwnedDocumentChild");
        Require(((Task)mainType.GetField("messageNoticeOperation", Private)!.GetValue(main)!).IsCompleted, "NoticeAfterOpenUsesDeferredObservedDelivery");
        notice = System.Windows.Application.Current.Windows.Cast<Window>().Single(window => AutomationProperties.GetAutomationId(window) == "Messages.Notice.Window");
        Find<Button>(notice, "Messages.Notice.Close").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await language.SaveAsync("et"); await language.SaveAsync("ru");
        await Select(rows[0]); constructionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously); constructionGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pendingClose = delete.ExecuteAsync(); await constructionStarted.Task; main.Close(); await pendingClose;
        await WaitAsync(() => !main.IsVisible); Require(mutations.Count == 4, "ParentCloseCancelsConstructionWithoutOrphan");
        Require(mainType.GetField("messageNoticeDelivery", Private)!.GetValue(main) is null, "ParentCloseAbortsOnlyOwnedDeferredNoticeDelivery");
    }

    private static async Task<Window> MutationWindowAsync(Window owner, DocumentArchiveReviewKind kind, DocumentReadContext origin, int first, int? second, CancellationToken token)
    {
        constructionStarted?.TrySetResult(); if (constructionGate is { } gate) await gate.Task.WaitAsync(token);
        token.ThrowIfCancellationRequested(); if (revoked) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var ports = new MutationPorts(origin, first, second, kind); mutations.Add(ports);
        var model = new DocumentArchiveReviewViewModel(kind, ports.First, ports.Second, null, new Confirmation(ports), NullLoggerFactory.Instance, ports.Boundary);
        var window = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentArchiveReviewWindow", true)!, Private, null, [model, NullLoggerFactory.Instance], null)!;
        ports.Model = model; ports.View = window; window.Owner = owner; return window;
    }
    private static Task<Window> RecoveryWindowAsync(Window owner, Guid operation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); recoveredId = operation;
        if (recoveryRefused is { } issue) throw new DocumentSaveOperationException(issue);
        var original = mutations.Single(port => port.Last?.OperationId == operation);
        var window = new Window { Owner = owner, Content = new TextBlock { Text = "Retained: " + original.Model!.Outcome }, Width = 400, Height = 160 };
        AutomationProperties.SetAutomationId(window, "Controlled.Recovery"); return Task.FromResult(window);
    }
    private static Task<Window> ImagePrintWindowAsync(Window owner, DocumentReadContext origin, DocumentImageMetadata image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); imagePrints++;
        var window = new Window { Owner = owner, Content = new TextBlock { Text = image.ImageId.ToString() }, Width = 400, Height = 160 };
        AutomationProperties.SetAutomationId(window, "Controlled.ImagePrint"); return Task.FromResult(window);
    }
    private static DocumentEditorViewModel? CopyEditor() => copySource?.Editor;
    private static object DocumentWindow(DocumentReadContext origin, int id, Action<DatabaseNotification> publish)
    {
        var preview = new PreviewViewModel(new DocumentContentCatalog(childContent!, childContent!, new NoImageRenderer(), NullLogger<DocumentContentCatalog>.Instance));
        var controller = new DocumentWindowViewModel(origin, id, preview, (_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentDetails?>(childDetails! with { DocumentId = id }); });
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentWindow", true)!; var ctor = type.GetConstructors(Private).Single();
        var values = new Dictionary<string, object?> { ["controller"] = controller, ["forms"] = null, ["configuration"] = null, ["logger"] = NullLogger.Instance, ["publish"] = new Action<int>(_ => { }) };
        return ctor.Invoke(ctor.GetParameters().Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : parameter.DefaultValue).ToArray());
    }
    private static async Task CopyAsync(Window owner, DocumentReadContext origin, int target, DocumentEditorViewModel editor, bool selected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); copies++; copyDestination = target;
        Require(copyPeer is { IsEnabled: false }, "CopyFreezesOtherOwnedSharedDraftInputBeforeAwait");
        int? current = copyWorkspace!.Details?.DocumentId; await copyWorkspace.ClearSelectionAsync();
        Require(copyWorkspace.Details?.DocumentId == current && editor.IsDirty, "CopyNavigationGuardPreservesCapturedDirtySource");
        copiedIntent = editor.CaptureArchiveSave(copySource!.Access, selected);
    }
    private static Task<Window> ImageDeleteWindowAsync(Window owner, DocumentReadContext origin, DocumentImageMetadata image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var facts = new DocumentMergeFacts(origin, Properties(image.DocumentId, false), [image, image with { ImageId = image.ImageId + 100 }], image.ImageId + 100);
        var ports = new ImagePorts(facts); var boundary = new NativeImageDeletionBoundary(ports, ports, 1, NullLogger<NativeImageDeletionBoundary>.Instance);
        var service = new DocumentImageDeletionService(boundary, NullLogger<DocumentImageDeletionService>.Instance); imageServices.Add(service);
        var model = new DocumentImageDeletionViewModel(service, new(Guid.NewGuid(), facts, image.ImageId), ports, NullLogger<DocumentImageDeletionViewModel>.Instance);
        var view = (Window)Activator.CreateInstance(Views.GetType("DocView.Presentation.Wpf.DocumentImageDeletionWindow", true)!, Private, null, [model, NullLoggerFactory.Instance, false], null)!;
        view.Owner = owner; return Task.FromResult(view);
    }
    private static async Task<Window> FormPrintWindowAsync(Window owner, DocumentReadContext origin, int document, CancellationToken token)
    {
        formPorts = new(origin, document, unsupportedHtml);
        var worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../../src/DocView.Imaging.Worker/bin/Debug/net10.0/win-x64/DocView.Imaging.Worker.exe"));
        if (artifacts is null)
        {
            artifactRoot = Path.Combine(Path.GetTempPath(), "DocView-desktop-form-" + Guid.NewGuid().ToString("N"));
            artifacts = new(artifactRoot, worker, new NoLocations(), NullLogger<ProcessEditingArtifactProvider>.Instance);
        }
        var renderer = new CountedRenderer(new IsolatedElectronicFormPrintRenderer(new NativePrintProcess(Environment.ProcessPath!), artifacts, formPorts,
            "https://reports.example.test/ReportExecution2005.asmx", ["https://reports.example.test"]));
        var device = new NoPrintDevice();
        var desktop = new NativeElectronicFormPrintDesktop(formPorts, renderer, artifacts, device, false, row => row.PrintType == 1,
            (parent, facts, template, preparation, ct) =>
            {
                formPreparation = preparation;
                var request = new PrintRequest(Guid.NewGuid(), 1, "controlled-printer", 1, PrintOrientation.Auto, PrintScale.Original,
                    preparation.SourceMargins!, true, [], preparation.Selection, null);
                Window print = PrintFeatureFactory.Create(parent, request, new SimulatedDeliveryAttemptStore(), preparation, device,
                    releaseAdapter: () => { printAdapterReleases++; return ValueTask.CompletedTask; }); return Task.FromResult(print);
            }, NullLoggerFactory.Instance, () => { catalogReleases++; return ValueTask.CompletedTask; });
        return await desktop.CreateAsync(owner, origin, document, 1, token);
    }
    private sealed class CountedRenderer(IElectronicFormPrintRenderer renderer) : IElectronicFormPrintRenderer
    {
        public Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token)
        { formRenders++; return renderer.RenderAsync(facts, template, token); }
    }
    private sealed class FormPorts(DocumentReadContext origin, int document, bool html) : IElectronicFormPrintFactsReader
    {
        public Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext context, int id, int actor, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); return Task.FromResult<ElectronicFormPrintFacts?>(new(origin, Properties(document, true),
                new(2026, 10, 1), 1, [new(17, "Controlled report", "/proof/ok", (byte)(html ? 3 : 1), 9)]));
        }
    }
    private sealed class NoPrintDevice : IPrinterCatalog, IPrintAdapter
    {
        public ValueTask<ImmutableArray<string>> ListAsync(CancellationToken token) => ValueTask.FromResult<ImmutableArray<string>>(["controlled-printer"]);
        public ValueTask<PrintSurface> ReadSurfaceAsync(string printer, PrintOrientation orientation, CancellationToken token) => ValueTask.FromResult(
            orientation == PrintOrientation.Landscape ? new PrintSurface(20 / 25.4 * 96, 10 / 25.4 * 96, 0, 0, 20 / 25.4 * 96, 10 / 25.4 * 96, 96, 96) :
            new PrintSurface(10 / 25.4 * 96, 20 / 25.4 * 96, 0, 0, 10 / 25.4 * 96, 20 / 25.4 * 96, 96, 96));
        public ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token) { submissions++; throw new InvalidOperationException("No physical submission permitted"); }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actor, CancellationToken token) => throw new InvalidOperationException();
        public ValueTask<bool> CancelAsync(string jobId, CancellationToken token) => throw new InvalidOperationException();
    }
    private sealed class NoImageRenderer : IImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int rotation, int width, int height, CancellationToken token) => throw new InvalidOperationException("No archive bytes are read by this proof");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class NoLocations : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext origin, int document, int image, CancellationToken token) => throw new InvalidOperationException("No synthetic archive image"); }
    private sealed class Confirmation(MutationPorts ports) : IDocumentArchiveReviewInteraction
    {
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(true); }
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token) { token.ThrowIfCancellationRequested(); ports.ConfirmationCount++; return Task.FromResult(true); }
    }
    private static DocumentPropertySnapshot Properties(int id, bool electronic) => new(id, 1, new(10, "Controlled", "1", null, false, ""), null, 1, 1,
        new(2026, 10, 1), new(2026, 10, 1), [], [], electronic, true, 0, DocumentPropertyFields.All);
    private sealed class MutationPorts : INativeArchiveMutationRepository, INativeArchiveMutationJournal
    {
        internal readonly DocumentMergeFacts First; internal readonly DocumentMergeFacts? Second;
        internal readonly NativeArchiveMutationBoundary Boundary; internal DocumentArchiveReviewViewModel? Model; internal Window? View;
        internal NativeArchiveMutationRequest? Last; internal int Writes, ConfirmationCount; internal bool LoseReply; private NativeArchiveMutationEntry? entry;
        internal MutationPorts(DocumentReadContext origin, int first, int? second, DocumentArchiveReviewKind kind)
        {
            First = new(origin, Properties(first, kind == DocumentArchiveReviewKind.ElectronicFormDelete), [], null);
            Second = second is { } id ? First with { Properties = Properties(id, false) } : null;
            Boundary = new(this, this, 1, NullLogger<NativeArchiveMutationBoundary>.Instance);
        }
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int id, CancellationToken token) => Task.FromResult<DocumentMergeFacts?>(
            Writes == 0 ? id == First.Properties.DocumentId ? First : Second : Last!.Kind == NativeArchiveMutationKind.Merge && id == Last.Merge!.SurvivingDocumentId ? First : null);
        public Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(DocumentSaveIssue.None); }
        public Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token) { Last = request; Writes++; if (LoseReply) throw new IOException("Controlled response loss"); return Task.CompletedTask; }
        public Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid id, CancellationToken token) => Task.FromResult(entry);
        public Task WriteMutationAsync(NativeArchiveMutationEntry next, long? expected, CancellationToken token)
        { if (entry?.Revision != expected) throw new InvalidDataException(); next.Validate(); entry = next; return Task.CompletedTask; }
    }
    private sealed class ImagePorts(DocumentMergeFacts facts) : INativeImageDeletionRepository, INativeImageDeletionJournal, IDocumentImageDeletionInteraction
    {
        private NativeImageDeletionEntry? entry;
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int document, CancellationToken token) => Task.FromResult<DocumentMergeFacts?>(facts);
        public Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token) => Task.FromResult(DocumentSaveIssue.None);
        public Task DeleteAsync(int image, CancellationToken token) { imageDeletes++; throw new IOException("Controlled image response loss"); }
        public Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid id, CancellationToken token) => Task.FromResult(entry);
        public Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expected, CancellationToken token)
        { if (entry?.Revision != expected) throw new InvalidDataException(); entry = next; return Task.CompletedTask; }
        public Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token) => Task.FromResult(true);
    }
    private sealed class Noop : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private static T Find<T>(DependencyObject root, string id) where T : DependencyObject
    {
        if (root is T match && AutomationProperties.GetAutomationId(root) == id) return match;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency) { try { return Find<T>(dependency, id); } catch (KeyNotFoundException) { } }
        if (root is Visual || root is System.Windows.Media.Media3D.Visual3D)
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                { try { return Find<T>(VisualTreeHelper.GetChild(root, i), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static async Task WaitAsync(Func<bool> condition)
    { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)); while (!condition()) await Task.Delay(10, deadline.Token); }
    private static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException(check); checks.Add(check);
        File.WriteAllText(Path.Combine(evidence, "progress.json"), JsonSerializer.Serialize(checks));
    }
}
