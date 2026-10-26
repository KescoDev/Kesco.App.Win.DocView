using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private const string ArchiveFixtureInput = @"C:\docView_migration\TestScan\DOCVIEW-TEST-v1-A65-342b26bacc114d878c5e041cab372449.tif";
    private const string ArchiveFixtureSha = "E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8";
    private static ArchiveInitialFixture CreateArchiveInitialFixture(string output)
    {
        var file = new FileInfo(ArchiveFixtureInput);
        if (!file.Exists || file.Length != 3796) throw new InvalidOperationException("Exact owned archive fixture required.");
        using (var stream = File.OpenRead(file.FullName))
            if (Convert.ToHexString(SHA256.HashData(stream)) != ArchiveFixtureSha) throw new InvalidOperationException("Archive fixture source pin mismatch.");
        var ports = new DeniedArchivePorts();
        // Registration only. No worker executable is supplied: this initial visual fixture cannot encode/render.
        var artifacts = new ProcessEditingArtifactProvider(Path.Combine(output, "owned-artifacts"),
            Path.Combine(output, "NO-WORKER-AUTHORITY.exe"), ports, NullLogger<ProcessEditingArtifactProvider>.Instance);
        var registration = artifacts.RegisterImport(file.FullName);
        var saves = new DocumentSaveCoordinator(ports, ports, ports, ports, ports, ports, ports, NullLogger<DocumentSaveCoordinator>.Instance);
        var defaults = new DocumentSaveDialogServices(new DocumentCreationTypeService(ports, NullLogger<DocumentCreationTypeService>.Instance),
            new DocumentSavePreferencesService(ports, NullLogger<DocumentSavePreferencesService>.Instance))
        { InitialSource = new DocumentSavePickedSource(registration, EditingOutputFormat.Tiff) };
        var model = new DocumentSaveViewModel(new DocumentCreationReviewService(ports, NullLogger<DocumentCreationReviewService>.Instance),
            saves, ports, 1, 1, new WorkDocumentContext(new WorkFolderKey(1)), DocumentSaveBackend.NativeArchive,
            new DocumentPropertyDraft(new DocumentPropertyValues(0, "", "", null, false, ""), false, false, []), defaults,
            NullLogger<DocumentSaveViewModel>.Instance);
        var browser = new CatalogBrowser(ports, ports, ports, ports, NullLogger<CatalogBrowser>.Instance);
        var directories = new PagedSaveDirectoryViewModel(browser);
        var type = typeof(ImageOutputWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentSaveWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [model, NullLoggerFactory.Instance, Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), true, directories], null)!;
        return new(window, model, saves, artifacts, ports);
    }

    private sealed record ArchiveInitialFixture(Window Window, DocumentSaveViewModel Model,
        DocumentSaveCoordinator Saves, ProcessEditingArtifactProvider Artifacts, DeniedArchivePorts Ports)
    {
        internal Task? ShowTask;
        internal bool OwnersReleased;
        internal void Show() => ShowTask = (Task)Window.GetType().GetMethod("ShowAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, null)!;
        internal async Task WaitReadyAsync()
        {
            var elapsed = Stopwatch.StartNew();
            while (!Model.DefaultsLoaded || Model.IsBusy)
            {
                if (ShowTask!.IsFaulted) await ShowTask;
                if (!Window.IsVisible || elapsed.Elapsed > TimeSpan.FromSeconds(10)) throw new InvalidOperationException("Archive initial defaults did not stabilize.");
                await Task.Delay(20);
            }
            if (!Model.HasSource || Model.Format != EditingOutputFormat.Tiff || Model.RequisitesAccepted || Model.Result is not null ||
                Ports.PreferenceReads != 1 || Ports.ForbiddenCalls != 0) throw new InvalidOperationException("Archive initial fixture escaped its read-only state.");
        }
        internal async Task ReleaseAsync()
        {
            await ShowTask!; // Actual DocumentSaveWindow close drains and disposes its model/registration first.
            await Saves.DisposeAsync(); await Artifacts.DisposeAsync(); OwnersReleased = true;
            using var source = File.OpenRead(ArchiveFixtureInput);
            if (source.Length != 3796 || Convert.ToHexString(SHA256.HashData(source)) != ArchiveFixtureSha)
                throw new InvalidOperationException("Archive fixture source changed.");
        }
        internal object Facts() => new {
            BackendShape = "NativeArchive with actual native directory controls; no native boundary or SQL composition",
            SourcePath = ArchiveFixtureInput, SourceSha256 = ArchiveFixtureSha, SourceBytes = 3796, SourcePagesRootDeclared = 3,
            SourceVerification = "Exact readonly SHA/length; no decode/admission/worker operation in initial fixture",
            LegacyImageModelName = "DOCVIEW-TEST-v1-A66-ARCHIVE-INITIAL", LegacyScanDateUtc = "2026-10-25T00:00:00Z",
            SourceDisplayDifference = "WPF opaque registration retains original file name; no alias or scan-date injection. WPF received-date label is fax-only. Fixture-data/API difference, not a measured layout verdict.",
            PreferencesProvenance = "Authored fixture defaults AddToWork=true/OpenSaved=false/SendMessage=false; not a read of legacy or actual DB preferences",
            NoTemplate = true, Model.DefaultsLoaded, Model.HasSource, Format = Model.Format.ToString(), Model.RequisitesAccepted,
            State = Model.State.ToString(), Model.IsBusy, HasResult = Model.Result is not null, Ports.PreferenceReads,
            ForbiddenEffectsAttempted = Ports.ForbiddenCalls, SqlCalls = 0, NativeRpcCalls = 0, ActualWrites = 0,
            Ports.InteractionCancels, OwnersReleased, NormalApplicationComposition = false, BehaviorAcceptance = false,
            InitialOnly = "No action buttons are activated; directory/review/save/journal/follow-up/archive ports deny and count unexpected access"
        };
    }

    private sealed class DeniedArchivePorts : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps,
        IDocumentCreationFactsReader, IDocumentCreationTypeReader, IDocumentSavePreferencesStore, IDocumentSaveInteraction,
        ICatalogReader, ILookupReader, ICatalogSettingsStore, ICatalogShareStore, IArchiveLocationProvider
    {
        internal int PreferenceReads, ForbiddenCalls, InteractionCancels;
        private Task<T> Deny<T>() { Interlocked.Increment(ref ForbiddenCalls); return Task.FromException<T>(new InvalidOperationException("Initial archive visual fixture has no provider authority.")); }
        private Task Deny() => Deny<bool>();
        public Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token) { token.ThrowIfCancellationRequested(); PreferenceReads++; return Task.FromResult<DocumentSavePreferences?>(new(true, false, false)); }
        public Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token) => Deny<bool>();
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) { InteractionCancels++; return Task.FromResult<DocumentSavePickedSource?>(null); }
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) { InteractionCancels++; return Task.FromResult(false); }
        public Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token) => Deny<DocumentCreationFacts?>();
        public Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token) => Deny<DocumentCreationTypeOptions?>();
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => Deny<DocumentSaveAdmission>();
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => Deny<DocumentSaveArtifact>();
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Deny();
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) => Deny<DocumentSaveStage>();
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Deny<DocumentSaveJournalEntry?>();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => Deny();
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Deny<ImmutableArray<DocumentSaveJournalEntry>>();
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) => Deny<DocumentSaveDispatchResult>();
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) => Deny<DocumentSaveProbe?>();
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => Deny<DocumentSaveRequiredSteps>();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => Deny<ImmutableArray<DocumentSaveIssue>>();
        public Task<CatalogSession?> ReadSessionAsync(CancellationToken token) => Deny<CatalogSession?>();
        public Task<CatalogNodePage> ReadChildrenAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Deny<CatalogNodePage>();
        public Task<int?> LocateChildAsync(CatalogPath parent, CatalogPath child, CatalogPreferences preferences, CancellationToken token) => Deny<int?>();
        public Task<IReadOnlyList<CatalogPath>> ReadRouteAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Deny<IReadOnlyList<CatalogPath>>();
        public Task<CatalogDocumentPage> ReadDocumentsAsync(CatalogPath path, CatalogPreferences preferences, PageRequest page, CancellationToken token) => Deny<CatalogDocumentPage>();
        public Task<CatalogResolution> ResolveAsync(int documentId, CatalogPath preferred, CatalogPreferences preferences, CancellationToken token) => Deny<CatalogResolution>();
        public Task<DocumentDetails?> ReadDetailsAsync(int documentId, CatalogPath path, CatalogPreferences preferences, CancellationToken token) => Deny<DocumentDetails?>();
        public Task<CatalogDocumentPage> ReadLinkedAsync(int documentId, CatalogLinkDirection direction, PageRequest page, CancellationToken token) => Deny<CatalogDocumentPage>();
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token) => Deny<LookupPage>();
        public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Deny<CatalogWriteReceipt>();
        public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Deny<CatalogWriteReceipt>();
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => Deny<IReadOnlyList<ArchiveImageLocation>?>();
    }
}
