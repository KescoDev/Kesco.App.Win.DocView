using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<object> cases = [];
    private static readonly Assembly Views = typeof(PrintWindow).Assembly;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2) return 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try
            {
                if (args.Length == 2 && args[1] == "commands") await RunCommandsAsync();
                else if (args.Length == 2 && args[1] == "modal") await RunCommandsAsync(modal: true);
                else if (args.Length == 2 && args[1] == "editor-ui") { await RunEditorUiAsync(); await RunImagelessWindowAsync(); }
                else foreach (var name in new[] { "StaleDuringAccess", "StaleDuringActor", "SelectionDuringAccess", "UnchangedAll", "UnchangedSubset", "CancelRead", "ChangeAfterCapture" })
                    await RunCaseAsync(name, args.Length == 2 && args[1] == "copy");
                if (args.Length == 1)
                    // Native retention is covered by the real worker/journal tests, not the former
                    // unconditional CapabilityUnavailable assertion from before R2 implemented it.
                    foreach (var name in new[] { "Fragment", "StaleFragment" }) await RunCaseAsync(name, false);
                exit = 0;
            }
            catch (Exception error) { failure = error.ToString(); Console.Error.WriteLine(error); }
            finally
            {
                foreach (Window window in app.Windows.Cast<Window>().ToArray()) window.Close();
                Directory.CreateDirectory(args[0]);
                File.WriteAllText(Path.Combine(args[0], "editor-save-capture.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0,
                    Entry = args.Length == 2 ? args[1] == "modal" ? "ActualMainNativeModalForegroundPrecondition" : args[1] == "commands" ? "ActualMainWindowScannerAddAndHelpControlledPorts" : args[1] == "editor-ui" ? "ActualEditorWindowMenusAndEscape" : "ShowCopyAsync" : "ShowNewAsync",
                    Scope = args.Length == 2 && args[1] == "editor-ui" ? "ActualRegisteredEditorMenuAndPopupRoutingControlledSelectionDelegate" : args.Length == 2 && args[1] is "commands" or "modal"
                        ? "ActualRegisteredMainMenuAutomationInvokeScannerHelpResetControlledFactoriesNoBrowserAddressOrDeviceActivation"
                        : "ActualProductionEditorEntryAndShowOwnedCaptureWithRealSharedEditorPublicationAndSoleConsumerPreparationControlledFreshReadsSyntheticOutputAndArchiveWriter",
                    Cases = cases,
                    Failure = failure,
                    RealSqlWrites = 0,
                    PhysicalOutput = 0,
                    RemainingOwnWindows = app.Windows.Count,
                    WpfSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Views.Location))),
                    CoreSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(DocumentEditorViewModel).Assembly.Location))),
                    ApplicationSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(DocumentSaveCoordinator).Assembly.Location)))
                }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }

    private static async Task RunCaseAsync(string name, bool copy)
    {
        // Reuse the existing synthetic editor ports; no protected-host source is read, copied or changed.
        var fixtureType = typeof(DocView.Tests.DocumentSaveSubsetDesktopTests).Assembly.GetType("DocView.Tests.EditingFixture", true)!;
        var data = Activator.CreateInstance(fixtureType, Internal, null, [null], null)!;
        T Field<T>(string key) => (T)fixtureType.GetField(key, Internal)!.GetValue(data)!;
        var origin = Field<DocumentReadContext>("Origin"); var image = Field<DocumentImageMetadata>("Image");
        var originalStore = Field<IDocumentPropertyStore>("Properties");
        var currentPropertyField = originalStore.GetType().GetField("Current", Internal)!;
        var current = (DocumentPropertySnapshot)currentPropertyField.GetValue(originalStore)!;
        var content = Field<IDocumentContentReader>("Content");
        await using var registry = new DocumentEditingOwnerRegistry(Field<DocumentEditingSessionFactory>("Factory"), NullLogger<DocumentEditingOwnerRegistry>.Instance);
        await using var host = new DocumentEditingHostService(registry, new DiscardFixture(), NullLogger<DocumentEditingHostService>.Instance);
        await using var editor = new DocumentEditorViewModel(await host.AcquireAsync(new(origin, image), default), NullLogger<DocumentEditorViewModel>.Instance);
        await using var shared = new DocumentEditorViewModel(await host.AcquireAsync(new(origin, image), default), NullLogger<DocumentEditorViewModel>.Instance);
        await ReadyAsync(editor, () => editor.CanEdit); await ReadyAsync(shared, () => shared.CanEdit);
        var first = editor.Pages[0].Id; var second = editor.Pages[1].Id;
        editor.SetSelection([first]); shared.SetSelection([first]);
        bool racing = name is "StaleDuringAccess" or "StaleDuringActor";
        var editingEntered = Signal(); var editingRelease = Signal();
        Task? alreadyRunning = null;
        var beforeRead = originalStore.GetType().GetField("BeforeRead", Internal)!;
        if (racing)
        {
            beforeRead.SetValue(originalStore, (Func<CancellationToken, Task>)(async token =>
            { editingEntered.TrySetResult(); await editingRelease.Task.WaitAsync(token); }));
            alreadyRunning = shared.RotateClockwiseCommand.ExecuteAsync();
            await editingEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (!editor.CanEdit || alreadyRunning.IsCompleted) throw new InvalidOperationException("Shared action must be running before Copy entry.");
        }
        else
        {
            await shared.RotateClockwiseCommand.ExecuteAsync();
            await ReadyAsync(editor, () => editor.CanEdit && editor.IsDirty);
        }
        long revision = editor.State!.Graph.Revision;
        var readEntered = Signal(); var readRelease = Signal();
        bool heldRead = racing || name is "SelectionDuringAccess" or "CancelRead" or "StaleFragment";
        var properties = new FreshProperties(current, name != "StaleDuringActor" && heldRead ? readEntered : null, readRelease);
        var access = new DocumentEditingAccessService(new(properties, NullLogger<DocumentPropertyService>.Instance), content, NullLogger<DocumentEditingAccessService>.Instance);
        int captures = 0, preparations = 0, writes = 0, pages = 0, actorReads = 0; long? capturedRevision = null; ImmutableArray<Guid> capturedPages = [];
        var preparation = new DocumentSavePreparation((IEditingArtifactProvider)data, (IEditingArtifactOutputPreparer)data, NullLogger<DocumentSavePreparation>.Instance, registry);
        var targetOrigin = new WorkDocumentContext(new(1)); var target = current with { DocumentId = 41 };
        async Task ConsumeAsync(EditorArchiveSaveIntent intent, CancellationToken token)
        {
            captures++; capturedRevision = intent.Source.GraphRevision; capturedPages = intent.Selection.EditingPages;
            if (name == "ChangeAfterCapture")
            {
                await shared.RotateClockwiseCommand.ExecuteAsync();
                await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > revision);
            }
            var input = new DocumentPropertyDraft(target.Values, true, false, [1]);
            var request = new DocumentSaveRequest(Guid.NewGuid(), 1, targetOrigin, copy ? target : null, intent.Source,
                new(copy ? DocumentSaveMode.CopyImage : DocumentSaveMode.NewDocument, 1, copy ? 41 : null, null, null, false, null, input), intent.Selection, [], null, []);
            if (request.Intent.Mode != (copy ? DocumentSaveMode.CopyImage : DocumentSaveMode.NewDocument) ||
                request.Intent.DocumentId != (copy ? 41 : null) || request.Intent.ImageId is not null || request.Selection.RetainPageRemainder)
                throw new InvalidOperationException("Editor save must retain new-document intent.");
            try
            {
                preparations++; var artifact = await preparation.PrepareAsync(request, token); pages = artifact.Pages;
                token.ThrowIfCancellationRequested(); writes++; // Explicit recording archive writer; no DB is connected.
            }
            finally { await preparation.ReleaseAsync(request.OperationId, CancellationToken.None); }
        }
        async Task<int> ActorAsync(CancellationToken token)
        {
            actorReads++;
            if (name == "StaleDuringActor") { readEntered.TrySetResult(); await readRelease.Task.WaitAsync(token); }
            token.ThrowIfCancellationRequested(); return 1;
        }
        var providersType = Views.GetType("DocView.Presentation.Wpf.NativeCopyCaptureProviders", true)!;
        var providers = Activator.CreateInstance(providersType, Internal, null,
            [(Func<CancellationToken, Task<int>>)ActorAsync, access, (Func<EditorArchiveSaveIntent, CancellationToken, Task>)ConsumeAsync], null)!;
        providersType.GetProperty("IncludeNewSave", Internal)!.SetValue(providers, true);
        var desktopType = Views.GetType("DocView.Presentation.Wpf.NativeDocumentSaveDesktop", true)!;
        var database = new SqlDatabaseExecutor("", NullLogger<SqlDatabaseExecutor>.Instance);
        var archive = new SimulatedArchiveReader(); using var catalogStore = CatalogDemo.Create(archive);
        var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
        var desktop = (IAsyncDisposable)Activator.CreateInstance(desktopType, Internal, null,
            [database, (IEditingAnnotationAuthorReader)data, catalog, null, NullLoggerFactory.Instance,
             (Func<int, IDocumentSavePostSaveActions>)(_ => throw new InvalidOperationException("No post-save side effect is allowed")), providers], null)!;
        var owner = new Window { Title = "DocView owned editor Save capture proof", Width = 280, Height = 160 }; owner.Show();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        string? issue = null; Exception? observed = null;
        try
        {
            bool selected = name == "UnchangedSubset" || name == "SelectionDuringAccess";
            bool fragment = name is "Fragment" or "StaleFragment";
            var expected = fragment ? editor.CaptureArchiveCopy(false) : null;
            var chosen = new DocumentSaveSelection(editor.State!.Graph.Format, [first], [], Fragment: new(0, 0, 1, 1));
            Task InvokeEntry(string method, object?[] arguments)
            {
                try { return (Task)desktopType.GetMethod(method, Internal)!.Invoke(desktop, arguments)!; }
                catch (TargetInvocationException error) { return Task.FromException(error.InnerException ?? error); }
            }
            var show = fragment ? InvokeEntry("ShowSelectionAsync", [owner, editor, expected, chosen, cancellation.Token]) :
                InvokeEntry(copy ? "ShowCopyAsync" : "ShowNewAsync",
                copy ? [owner, targetOrigin, 41, editor, cancellation.Token, selected]
                    : [owner, origin, cancellation.Token, null, editor, selected]);
            if (heldRead)
            {
                await readEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                if (racing)
                {
                    editingRelease.TrySetResult(); await alreadyRunning!;
                    await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > revision);
                }
                if (name == "SelectionDuringAccess") editor.SetSelection([second]);
                if (name == "StaleFragment")
                {
                    await shared.RotateClockwiseCommand.ExecuteAsync();
                    await ReadyAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > revision);
                }
                if (name == "CancelRead") cancellation.Cancel(); else readRelease.TrySetResult();
            }
            try { await show.WaitAsync(TimeSpan.FromSeconds(15)); }
            catch (Exception error) { observed = error; issue = error is DocumentSaveOperationException known ? known.Issue.ToString() : error.GetType().Name; }
            bool refused = racing || name is "SelectionDuringAccess" or "StaleFragment";
            bool cancelled = name == "CancelRead";
            bool consumerRefusal = name == "ChangeAfterCapture";
            bool correct = refused ? observed is DocumentSaveOperationException { Issue: DocumentSaveIssue.Conflict } && captures == 0 && preparations == 0 && writes == 0
                : cancelled ? observed is OperationCanceledException && captures == 0 && preparations == 0 && writes == 0
                : consumerRefusal ? observed is DocumentSaveOperationException { Issue: DocumentSaveIssue.Conflict } && captures == 1 && preparations == 1 && writes == 0
                : observed is null && captures == 1 && preparations == 1 && writes == 1 && capturedRevision == revision &&
                    pages == (name is "UnchangedSubset" or "Fragment" ? 1 : 2) && (name is not ("UnchangedSubset" or "Fragment") || capturedPages.SequenceEqual([first]));
            bool extraRotation = consumerRefusal || name == "StaleFragment";
            bool draft = editor.IsDirty && editor.Pages[0].Transform.QuarterTurns == (extraRotation ? 2 : 1) && editor.State!.Graph.Revision == (racing || extraRotation ? revision + 1 : revision);
            correct &= draft && new WindowInteropHelper(owner).Handle != 0;
            cases.Add(new
            {
                Name = name,
                Correct = correct,
                OriginalRevision = revision,
                PublishedRevision = editor.State!.Graph.Revision,
                CapturedRevision = capturedRevision,
                Captures = captures,
                Preparations = preparations,
                ControlledArchiveWrites = writes,
                ArtifactPages = pages,
                ActorReads = actorReads,
                Issue = issue,
                AlreadyRunningSharedAction = racing,
                DraftRetained = draft,
                Mode = copy ? "CopyImage" : "NewDocument",
                DestinationId = copy ? 41 : (int?)null
            });
            if (!correct) throw new InvalidOperationException("Production editor Save capture regression: " + name);
        }
        finally
        {
            editingRelease.TrySetResult(); readRelease.TrySetResult(); beforeRead.SetValue(originalStore, null);
            await desktop.DisposeAsync(); owner.Close();
            if (!(await host.PrepareShutdownAsync(CancellationToken.None)).Allowed)
                throw new InvalidOperationException("Owned synthetic draft cleanup was refused.");
        }
    }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static async Task ReadyAsync(DocumentEditorViewModel editor, Func<bool> ready)
    {
        var done = Signal(); void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args) { if (ready()) done.TrySetResult(); }
        editor.PropertyChanged += Changed;
        try { if (!ready()) await done.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { editor.PropertyChanged -= Changed; }
    }
    private sealed class DiscardFixture : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }
    private sealed class FreshProperties(DocumentPropertySnapshot current, TaskCompletionSource? entered, TaskCompletionSource release) : IDocumentPropertyStore
    {
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token)
        { if (entered is not null) { entered.TrySetResult(); await release.Task.WaitAsync(token); } token.ThrowIfCancellationRequested(); return current; }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new InvalidOperationException("Read-only authority seam");
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("No SQL writes");
    }
}
