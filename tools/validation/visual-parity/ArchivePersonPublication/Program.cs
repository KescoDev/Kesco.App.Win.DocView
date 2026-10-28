using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Headless STA verification of the actual Save WPF adapter with controlled recent-history providers.</summary>
internal static class Program
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly List<object> results = [];
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]) || File.Exists(args[0]))
            throw new ArgumentException("One fresh absolute JSON receipt path is required.");
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exit = 1;
        app.Dispatcher.BeginInvoke(new Action(async () =>
        {
            string? failure = null;
            try
            {
                Check(typeof(ImageOutputWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .Any(value => value.Key == "DocViewTiffBackend" && value.Value == "Native"), "Explicit Native product assembly required.");
                foreach (string route in new[] { "Hint", "SingleFind", "ChooserAcceptanceStage" }) await FastReviewAsync(route);
                await DelayedFailureAsync();
                await ReusedConsumerAsync();
                await DuplicateAndOrderAsync();
                await CancelChooserAsync();
                await CloseBeforePublicationAsync();
                await CloseDuringHistoryAsync();
                exit = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(args[0])!);
                File.WriteAllText(args[0], JsonSerializer.Serialize(new
                {
                    Task = "R66-C01", Passed = exit == 0, Failure = failure, Cases = results,
                    ProductAssemblySha256 = Hash(typeof(ImageOutputWindow).Assembly.Location),
                    HelperAssemblySha256 = Hash(Assembly.GetExecutingAssembly().Location),
                    Backend = "Native", SqlCalls = 0, ActualWrites = 0, WindowShown = false, DesktopInputUsed = false,
                    Coverage = "Actual DocumentSaveWindow/Save VM/Core person VM; actual hint/Find/accept Click handlers. Chooser case supplies its returned rows to the actual common acceptance stage under the real intent gate; child GUI/focus remains a separate root check."
                }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        }));
        app.Run(); return exit;
    }

    private static string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition()) { if (watch.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("Deterministic adapter condition did not complete."); await Task.Delay(1); }
    }

    private static async Task FastReviewAsync(string route)
    {
        await using var scope = await Scope.CreateAsync();
        scope.Ports.OnHistoryEnter = scope.ClickAccept;
        LookupEntry[] selected = route == "ChooserAcceptanceStage" ? [new(1, "Author person 1"), new(2, "Author person 2")] : [new(2, "Author person 2")];
        Task choice = await scope.BeginAsync(route, selected);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]), route + " did not publish before history completion.");
        Check(!choice.IsCompleted && !scope.Ports.History.Task.IsCompleted, "History was not suspended.");
        Check(scope.Accept.IsEnabled, "Review stayed gated on history after IDs were committed.");
        if (!scope.Model.RequisitesAccepted) scope.ClickAccept();
        await UntilAsync(() => scope.Model.RequisitesAccepted);
        Check(scope.Ports.ReviewInputs.All(ids => ids.SequenceEqual([1, 2])), route + " reviewed the old person set.");
        scope.Ports.History.TrySetResult(true); await choice;
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]), "History completion changed a reviewed choice.");
        scope.Headless();
        results.Add(new { Case = route + "_DelayedHistoryFastOK", Passed = true, ReviewIds = scope.Ports.ReviewInputs, HistoryIds = scope.Ports.HistoryIds.ToArray() });
    }

    private static async Task DelayedFailureAsync()
    {
        await using var scope = await Scope.CreateAsync();
        Task choice = await scope.BeginAsync("Hint", [new(2, "Author person 2")]);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]), "Failure case did not first commit the choice.");
        scope.Ports.History.TrySetException(new InvalidOperationException("Authored history failure")); await choice;
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]) && scope.Accept.IsEnabled, "History failure removed or gated the accepted choice.");
        scope.ClickAccept(); await UntilAsync(() => scope.Model.RequisitesAccepted);
        Check(scope.Ports.ReviewInputs.All(ids => ids.SequenceEqual([1, 2])), "History failure allowed a stale review.");
        results.Add(new { Case = "HistoryFailureRetainsChoice", Passed = true, HistoryCalls = scope.Ports.HistoryIds.Count });
    }

    private static async Task ReusedConsumerAsync()
    {
        await using var scope = await Scope.CreateAsync();
        Task first = await scope.BeginAsync("Hint", [new(2, "Author person 2")]);
        scope.Ports.History.TrySetResult(true); await first;
        scope.Ports.NewHistory();
        Task second = await scope.BeginAsync("Hint", [new(3, "Author person 3")]);
        // The Core channel consumer already exists, so admission/publication must not rely on it resuming inline.
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2, 3]), "Queued second choice awaited history before publication.");
        scope.ClickAccept(); await UntilAsync(() => scope.Model.RequisitesAccepted);
        Check(scope.Ports.ReviewInputs.All(ids => ids.SequenceEqual([1, 2, 3])), "Second queued choice reviewed old IDs.");
        scope.Ports.History.TrySetResult(true); await second;
        Check(scope.Ports.HistoryIds.SequenceEqual([2, 3]), "Second choice duplicated or lost history.");
        results.Add(new { Case = "ReusedConsumerPublicationBeforeHistory", Passed = true });
    }

    private static async Task DuplicateAndOrderAsync()
    {
        await using var scope = await Scope.CreateAsync([3, 1]);
        Task duplicate = await scope.BeginAsync("Hint", [new(1, "Author person 1")]); await duplicate;
        Check(scope.Ports.HistoryIds.Count == 0 && scope.Model.Input.EditablePersonIds.SequenceEqual([3, 1]), "Duplicate hint wrote history or reordered IDs.");
        Task choice = await scope.BeginAsync("ChooserAcceptanceStage", [new(1, "Author person 1"), new(2, "Author person 2"), new(2, "Author person 2"), new(3, "Author person 3")]);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([3, 1, 2]), "Chooser did not retain existing order and append unique new IDs.");
        scope.Ports.History.TrySetResult(true); await choice;
        Check(scope.Ports.HistoryIds.SequenceEqual([2]), "Chooser duplicated history for an old or repeated ID.");
        results.Add(new { Case = "DuplicateHistoryAndStableOrder", Passed = true });
    }

    private static async Task CancelChooserAsync()
    {
        await using var scope = await Scope.CreateAsync();
        var picked = new TaskCompletionSource<IReadOnlyList<LookupEntry>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task intent = scope.Track(async () => { var rows = await picked.Task; if (rows is not null) await scope.AcceptRows(rows); });
        Check(!scope.Accept.IsEnabled, "Chooser intent did not synchronously gate OK.");
        scope.ClickAccept(); Check(scope.Ports.ReviewInputs.Count == 0, "Unresolved chooser intent reviewed old IDs.");
        picked.SetResult(null); await intent;
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1]) && scope.Accept.IsEnabled && scope.Ports.HistoryIds.Count == 0, "Chooser Cancel changed the draft/history or retained the gate.");
        results.Add(new { Case = "ChooserCancelReleasesPublicationGate", Passed = true });
    }

    private static async Task CloseBeforePublicationAsync()
    {
        await using var scope = await Scope.CreateAsync();
        scope.Ports.Hints = new(TaskCreationOptions.RunContinuationsAsynchronously);
        scope.Input.Text = "Author person 2";
        Task intent = scope.InvokeTask("FindPersonsAsync");
        Check(!scope.Accept.IsEnabled, "Find lookup did not gate OK before its await.");
        scope.ClickAccept(); Check(scope.Ports.ReviewInputs.Count == 0, "Pending lookup reviewed old IDs.");
        await scope.CloseAsync(); await intent;
        scope.Ports.Hints.TrySetResult(new([new(2, "Author person 2")], false));
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1]) && scope.Ports.HistoryIds.Count == 0, "A canceled lookup published after owner close.");
        results.Add(new { Case = "OwnerCloseBeforeAcceptanceNoLatePublication", Passed = true });
    }

    private static async Task CloseDuringHistoryAsync()
    {
        await using var scope = await Scope.CreateAsync();
        Task intent = await scope.BeginAsync("Hint", [new(2, "Author person 2")]);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]), "Owner-close case did not commit before history.");
        await scope.CloseAsync(); await intent;
        scope.Ports.History.TrySetResult(true); await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        Check(scope.Model.Input.EditablePersonIds.SequenceEqual([1, 2]), "History completion published/reverted IDs after owner close.");
        results.Add(new { Case = "OwnerCloseDuringHistoryDrainsWithoutLatePublication", Passed = true });
    }

    private sealed class Scope : IAsyncDisposable
    {
        internal readonly Ports Ports = new();
        internal DocumentSaveCoordinator Saves = null!;
        internal DocumentSaveViewModel Model = null!;
        internal Window Window = null!;
        internal Button Accept => Field<Button>("accept");
        internal TextBox Input => Field<TextBox>("personInput");
        internal SearchPersonEditorViewModel Person => Field<SearchPersonEditorViewModel>("personEditor");
        private bool closed;
        internal static async Task<Scope> CreateAsync(ImmutableArray<int> selected = default)
        {
            var scope = new Scope(); if (selected.IsDefault) selected = [1];
            scope.Saves = new(scope.Ports, scope.Ports, scope.Ports, scope.Ports, scope.Ports, scope.Ports, scope.Ports, NullLogger<DocumentSaveCoordinator>.Instance);
            var services = new DocumentSaveDialogServices(new(scope.Ports, NullLogger<DocumentCreationTypeService>.Instance))
            { InitialSource = new(new Registration(), EditingOutputFormat.Tiff) };
            scope.Model = new(new(scope.Ports, NullLogger<DocumentCreationReviewService>.Instance), scope.Saves, scope.Ports,
                1, 1, new WorkDocumentContext(new(1)), DocumentSaveBackend.NativeArchive,
                new(new(10, "", "", new(2026, 10, 25), false, ""), false, true, selected), services, NullLogger<DocumentSaveViewModel>.Instance);
            await scope.Model.LoadDefaultsCommand.ExecuteAsync(); await scope.Model.RefreshTypeCommand.ExecuteAsync();
            var browser = new CatalogBrowser(scope.Ports, scope.Ports, scope.Ports, scope.Ports, NullLogger<CatalogBrowser>.Instance);
            var type = typeof(ImageOutputWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentSaveWindow", true)!;
            scope.Window = (Window)Activator.CreateInstance(type, Instance, null,
                [scope.Model, NullLoggerFactory.Instance, new LookupEntry[] { new(10, "Author type") }, selected.Select(id => new LookupEntry(id, "Author person " + id)).ToArray(), Array.Empty<LookupEntry>(), true, new PagedSaveDirectoryViewModel(browser)], null)!;
            scope.Headless(); Check(scope.Model.CanEditRequisites && scope.Accept.IsEnabled, "Valid initial draft did not permit Review.");
            return scope;
        }
        internal void Headless() => Check(!Window.IsVisible && PresentationSource.FromVisual(Window) is null, "Verifier must never Show or create the tested Window HWND.");
        internal T Field<T>(string name) => (T)Window.GetType().GetField(name, Instance)!.GetValue(Window)!;
        internal Task InvokeTask(string name, params object[] parameters) => (Task)Window.GetType().GetMethod(name, Instance)!.Invoke(Window, parameters)!;
        internal Task Track(Func<Task> action) => InvokeTask("TrackPersonAsync", action);
        internal Task AcceptRows(IReadOnlyList<LookupEntry> rows) => InvokeTask("AcceptPersonsAsync", rows, true, false);
        internal void ClickAccept()
        {
            if (!Window.Dispatcher.CheckAccess()) { Window.Dispatcher.Invoke(ClickAccept); return; }
            Headless(); Accept.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, Accept));
        }
        internal async Task<Task> BeginAsync(string route, IReadOnlyList<LookupEntry> rows)
        {
            Ports.Candidates = rows;
            if (route == "ChooserAcceptanceStage") return Track(() => AcceptRows(rows));
            if (route == "SingleFind")
            {
                Input.Text = "Author person 2"; await UntilAsync(() => !Person.HintsBusy);
                return InvokeTask("FindPersonsAsync");
            }
            await Person.InputAsync("Author person");
            Field<ListBox>("personHints").SelectedItem = rows[0];
            return InvokeTask("ChoosePersonHintAsync");
        }
        internal async Task CloseAsync()
        {
            if (closed) return;
            await InvokeTask("CloseOwnedAsync"); closed = true;
            Check(!Window.IsVisible && Ports.Forbidden == 0, "Owned close caused effects or retained a visible view.");
        }
        public async ValueTask DisposeAsync() { await CloseAsync(); await Saves.DisposeAsync(); }
    }

    private sealed class Registration : IEditingImportRegistration
    { public EditingImportSelection Selection { get; } = new(Guid.NewGuid()); public void Dispose() { } }

    private sealed class Ports : IDocumentCreationTypeReader, IDocumentCreationFactsReader, IDocumentSaveInteraction,
        IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveJournal, IDocumentSaveServer,
        IDocumentSaveFinalization, IDocumentSaveFollowUps, ICatalogReader, ILookupReader, ICatalogSettingsStore,
        ICatalogShareStore, ISearchPersonDirectory, ITypeLookupReader
    {
        internal TaskCompletionSource<bool> History = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<LookupPage>? Hints;
        internal IReadOnlyList<LookupEntry> Candidates = [new(2, "Author person 2")];
        internal readonly List<int> HistoryIds = [];
        internal readonly List<int[]> ReviewInputs = [];
        internal Action? OnHistoryEnter;
        internal int Forbidden;
        internal void NewHistory() => History = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task<T> Denied<T>() { Forbidden++; return Task.FromException<T>(new InvalidOperationException("No persistence/provider authority in headless adapter verification.")); }
        private Task Denied() => Denied<bool>();
        public Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token) => Task.FromResult<DocumentCreationTypeOptions?>(new(10, false, false, false));
        public Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token)
        { ReviewInputs.Add(input.EditablePersonIds.ToArray()); return Task.FromResult<DocumentCreationFacts?>(new(10, false, input.EditablePersonIds.Length > 0, false)); }
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => Denied<DocumentSavePickedSource?>();
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token) =>
            Hints is { } pending ? pending.Task.WaitAsync(token) : Task.FromResult(new LookupPage(Candidates, false));
        public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<LookupEntry>>(ids.Select(id => new LookupEntry(id, "Author person " + id)).ToArray());
        public async Task<bool> RememberSearchPersonAsync(int id, CancellationToken token)
        { HistoryIds.Add(id); OnHistoryEnter?.Invoke(); return await History.Task.WaitAsync(token); }
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => Task.FromResult(new LookupPage(Candidates, false));
        public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section, int? parentId, string text, PageRequest page, CancellationToken token) => Denied<LookupPage>();
        public Task<bool> HasTypeChildrenAsync(int typeId, CancellationToken token) => Denied<bool>();
        public Task<int?> LocateTypeLookupAsync(int typeId, CancellationToken token) => Denied<int?>();
        public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Task.FromResult<IReadOnlyList<LookupEntry>>([new(10, "Author type")]);
        public Task<CatalogSession?> ReadSessionAsync(CancellationToken token) => Denied<CatalogSession?>();
        public Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Denied<CatalogNodePage>();
        public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences preferences, CancellationToken token) => Denied<int?>();
        public Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Denied<IReadOnlyList<CatalogPath>>();
        public Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Denied<CatalogDocumentPage>();
        public Task<CatalogResolution> ResolveAsync(int documentId, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token) => Denied<CatalogResolution>();
        public Task<DocumentDetails?> ReadDetailsAsync(int documentId, CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Denied<DocumentDetails?>();
        public Task<CatalogDocumentPage> ReadLinkedAsync(int documentId, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => Denied<CatalogDocumentPage>();
        public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Denied<CatalogWriteReceipt>();
        public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Denied<CatalogWriteReceipt>();
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => Denied<DocumentSaveAdmission>();
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => Denied<DocumentSaveArtifact>();
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Denied();
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) => Denied<DocumentSaveStage>();
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Denied<DocumentSaveJournalEntry?>();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => Denied();
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Denied<ImmutableArray<DocumentSaveJournalEntry>>();
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) => Denied<DocumentSaveDispatchResult>();
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) => Denied<DocumentSaveProbe?>();
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => Denied<DocumentSaveRequiredSteps>();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => Denied<ImmutableArray<DocumentSaveIssue>>();
    }
}
