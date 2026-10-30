using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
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
        string state = Environment.GetEnvironmentVariable("DOCVIEW_QA_ARCHIVE_STATE") ?? "Empty";
        if (state is not ("Empty" or "Filled" or "Reviewed" or "LongValues" or "Invalid" or "TypeUnavailable"))
            throw new ArgumentException("Archive fixture state must be Empty, Filled, Reviewed, LongValues, Invalid or TypeUnavailable.");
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
        DocumentPropertyDraft draft = state switch
        {
            "Empty" => new DocumentPropertyDraft(new DocumentPropertyValues(0, "", "", null, false, ""), false, false, []),
            "LongValues" => new(new(1, new string('А', 100), new string('6', 50), new DateOnly(2026, 10, 25), false, new string('Д', 500)), true, false, [1]),
            "Invalid" => new(new(1, "А66 — проверка ошибки", new string('6', 51), new DateOnly(2026, 10, 25), false, ""), true, false, [1]),
            "TypeUnavailable" => new(new(66099, "", "А66-27", new DateOnly(2026, 10, 25), false, ""), false, false, [1]),
            _ => new(new(1, "А66 — договор", "А66-27", new DateOnly(2026, 10, 25), false, "А66: фиксированные авторские данные"), true, false, [1])
        };
        var model = new DocumentSaveViewModel(new DocumentCreationReviewService(ports, NullLogger<DocumentCreationReviewService>.Instance),
            saves, ports, 1, 1, new WorkDocumentContext(new WorkFolderKey(1)), DocumentSaveBackend.NativeArchive,
            draft, defaults,
            NullLogger<DocumentSaveViewModel>.Instance);
        var browser = new CatalogBrowser(ports, ports, ports, ports, NullLogger<CatalogBrowser>.Instance);
        var directories = new PagedSaveDirectoryViewModel(browser);
        var type = typeof(ImageOutputWindow).Assembly.GetType("DocView.Presentation.Wpf.DocumentSaveWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [model, NullLoggerFactory.Instance, Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), Array.Empty<LookupEntry>(), true, directories], null)!;
        return new(window, model, saves, artifacts, ports, state);
    }

    private sealed record ArchiveInitialFixture(Window Window, DocumentSaveViewModel Model,
        DocumentSaveCoordinator Saves, ProcessEditingArtifactProvider Artifacts, DeniedArchivePorts Ports, string State)
    {
        internal Task? ShowTask;
        internal bool OwnersReleased;
        internal string? FailureType, CleanupFailureType;
        internal void Show() => ShowTask = (Task)Window.GetType().GetMethod("ShowAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, null)!;
        internal async Task WaitReadyAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            // The public command owns its token; CancelCurrent forwards the fixture deadline to that actual operation.
            using var cancel = deadline.Token.Register(Model.CancelCurrent);
            try
            {
                while (!Model.DefaultsLoaded || Model.IsBusy)
                {
                    if (ShowTask!.IsFaulted) await ShowTask;
                    if (!Window.IsVisible) throw new InvalidOperationException("Archive initial defaults did not stabilize.");
                    await Task.Delay(20, deadline.Token);
                }
                if (State is "Invalid" or "Reviewed") await Model.ReviewRequisitesCommand.ExecuteAsync();
                deadline.Token.ThrowIfCancellationRequested();
                if (!Model.HasSource || Model.Format != EditingOutputFormat.Tiff || Model.RequisitesAccepted != (State == "Reviewed") || Model.Result is not null ||
                    Ports.PreferenceReads != 1 || Ports.ForbiddenCalls != 0) throw new InvalidOperationException("Archive initial fixture escaped its read-only state.");
                if (State == "Invalid" && (Ports.CreationReviewReads != 1 || Model.Status.Length == 0))
                    throw new InvalidOperationException("Actual archive validation error was not produced.");
                if (State == "TypeUnavailable" && Model.TypeOptions is not null) throw new InvalidOperationException("Unavailable type acquired fixture options.");
            }
            catch (Exception failure)
            {
                FailureType = failure.GetType().FullName; Model.CancelCurrent();
                try
                {
                    await (Task)Window.GetType().GetMethod("CloseOwnedAsync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(Window, null)!;
                    await ReleaseAsync();
                }
                catch (Exception cleanupFailure)
                { CleanupFailureType = cleanupFailure.GetType().FullName; throw new AggregateException("Archive fixture failed; cleanup did not complete.", failure, cleanupFailure); }
                throw;
            }
        }
        internal async Task ReleaseAsync()
        {
            if (OwnersReleased) return;
            await ShowTask!; // Actual DocumentSaveWindow close drains and disposes its model/registration first.
            await Saves.DisposeAsync(); await Artifacts.DisposeAsync();
            using var source = File.OpenRead(ArchiveFixtureInput);
            if (source.Length != 3796 || Convert.ToHexString(SHA256.HashData(source)) != ArchiveFixtureSha)
                throw new InvalidOperationException("Archive fixture source changed.");
            OwnersReleased = true;
        }
        internal object Facts() => new {
            SyntheticActorId = 1, SyntheticPersonId = 1, SyntheticPersonCaption = "Тестовая организация DocView",
            FixtureState = State, BackendShape = "NativeArchive with actual native directory controls; no native boundary or SQL composition",
            SourcePath = ArchiveFixtureInput, SourceSha256 = ArchiveFixtureSha, SourceBytes = 3796, SourcePagesRootDeclared = 3,
            SourceVerification = "Exact readonly SHA/length; no decode/admission/worker operation in initial fixture",
            LegacyImageModelName = "DOCVIEW-TEST-v1-A66-ARCHIVE-INITIAL", LegacyScanDateUtc = "2026-10-25T00:00:00Z",
            SourceDisplayDifference = "WPF opaque registration retains original file name; no alias or scan-date injection. WPF received-date label is fax-only. Fixture-data/API difference, not a measured layout verdict.",
            PreferencesProvenance = "Authored fixture defaults AddToWork=true/OpenSaved=false/SendMessage=false; not a read of legacy or actual DB preferences",
            NoTemplate = true, Model.DefaultsLoaded, Model.HasSource, Format = Model.Format.ToString(), Model.RequisitesAccepted,
            ModelState = Model.State.ToString(), Model.IsBusy, HasResult = Model.Result is not null, Ports.PreferenceReads,
            ForbiddenEffectsAttempted = Ports.ForbiddenCalls, SqlCalls = 0, NativeRpcCalls = 0, ActualWrites = 0,
            Ports.InteractionCancels, OwnersReleased, FailureType, CleanupFailureType, NormalApplicationComposition = false, BehaviorAcceptance = false,
            Ports.SyntheticRecentReads, Ports.SyntheticPersonReads, Ports.InMemoryRememberCalls,
            Ports.SyntheticTypeReads, Ports.CreationTypeReads, Ports.CreationReviewReads,
            ActualTypeId = Model.Input.Values.TypeId, ActualPersonIds = Model.Input.EditablePersonIds,
            NameLength = Model.Input.Values.Name.Length, NumberLength = Model.Input.Values.Number.Length, DescriptionLength = Model.Input.Values.Description.Length,
            ActualValidationStatus = Model.Status,
            PublicLayoutAncestors = ArchiveRequisiteLayoutFacts(Window),
            PersonDirectoryProvenance = "Type1 is the explicitly confirmed test catalog (not DOCVIEW-TEST marked); person1 is the marked test organization. Values align to root's read-only stand evidence; memory provider and remember remain synthetic, never SQL/actor/rights acceptance",
            ReviewScope = "Authored fixture type/person facts feed real creation validation; only Invalid/Reviewed invokes public ReviewRequisitesCommand. Save/journal/follow-up/archive ports always deny/count; no provider/native acceptance"
        };
    }

    private static object ArchiveRequisiteLayoutFacts(Window window)
    {
        // Observation only: no ApplyTemplate, UpdateLayout, Measure, Arrange, property writes or private members.
        if (!window.IsVisible) return new { Status = "NOT_CAPTURED_WINDOW_NOT_VISIBLE" };
        string[] ids = ["Save.New.Type", "Save.New.CustomName", "Save.New.Name", "Save.New.Number", "Save.New.NoNumber", "Save.New.Date"];
        var elements = Descendants(window).OfType<FrameworkElement>().Take(2001).ToArray();
        if (elements.Length > 2000) return new { Status = "BLOCKED_PUBLIC_TREE_BUDGET", Limit = 2000 };
        var controls = new List<object>();
        foreach (string id in ids)
        {
            var matches = elements.Where(element => AutomationProperties.GetAutomationId(element) == id).ToArray();
            if (matches.Length != 1)
            { controls.Add(new { AutomationId = id, Status = "MISSING_OR_AMBIGUOUS", ActualMatches = matches.Length }); continue; }
            var ancestors = new List<object>();
            DependencyObject? current = matches[0];
            string stop = "ANCESTOR_BUDGET_24";
            for (int depth = 0; depth < 24 && current is not null; depth++)
            {
                if (current is FrameworkElement element) ancestors.Add(PublicLayoutElement(element, window, depth));
                else ancestors.Add(new { Depth = depth, Type = current.GetType().FullName, FrameworkElement = false });
                if (current is GroupBox) { stop = "REACHED_GROUPBOX"; break; }
                if (ReferenceEquals(current, window)) { stop = "REACHED_ACTUAL_WINDOW"; break; }
                current = VisualTreeHelper.GetParent(current);
                if (current is null) stop = "VISUAL_PARENT_NULL";
            }
            controls.Add(new { AutomationId = id, Status = "PUBLIC_GETTERS_OBSERVED", Stop = stop, Ancestors = ancestors.ToArray() });
        }
        return new { Status = "BOUNDED_PUBLIC_LAYOUT_OBSERVATION", ReadOnly = true,
            CoordinateSpace = "TransformToAncestor(actual Window).TransformBounds(RenderSize); includes RTL bounds", Controls = controls.ToArray() };
    }

    private static object PublicLayoutElement(FrameworkElement element, Window window, int depth)
    {
        Rect? bounds = null;
        string? boundsError = null;
        try { bounds = ReferenceEquals(element, window) ? new Rect(new Point(), element.RenderSize) : element.TransformToAncestor(window).TransformBounds(new Rect(new Point(), element.RenderSize)); }
        catch (InvalidOperationException error) { boundsError = error.GetType().Name; }
        var control = element as Control;
        var border = element as Border;
        var parent = VisualTreeHelper.GetParent(element);
        return new {
            Depth = depth, Type = element.GetType().FullName, AutomationId = AutomationProperties.GetAutomationId(element), element.Name,
            BoundsClientDip = bounds, BoundsError = boundsError, Margin = element.Margin.ToString(),
            Padding = control?.Padding.ToString() ?? border?.Padding.ToString(),
            BorderThickness = control?.BorderThickness.ToString() ?? border?.BorderThickness.ToString(),
            HorizontalAlignment = element.HorizontalAlignment.ToString(), VerticalAlignment = element.VerticalAlignment.ToString(),
            HorizontalContentAlignment = control?.HorizontalContentAlignment.ToString(), VerticalContentAlignment = control?.VerticalContentAlignment.ToString(),
            Desired = new { element.DesiredSize.Width, element.DesiredSize.Height }, Render = new { element.RenderSize.Width, element.RenderSize.Height },
            Actual = new { Width = element.ActualWidth, Height = element.ActualHeight },
            Width = PublicLayoutNumber(element.Width), Height = PublicLayoutNumber(element.Height),
            Min = new { Width = PublicLayoutNumber(element.MinWidth), Height = PublicLayoutNumber(element.MinHeight) },
            Max = new { Width = PublicLayoutNumber(element.MaxWidth), Height = PublicLayoutNumber(element.MaxHeight) },
            IsMeasureValid = element.IsMeasureValid, IsArrangeValid = element.IsArrangeValid,
            ParentIsGrid = parent is Grid, GridRow = Grid.GetRow(element), GridRowSpan = Grid.GetRowSpan(element),
            GridColumn = Grid.GetColumn(element), GridColumnSpan = Grid.GetColumnSpan(element),
            GridRows = element is Grid grid ? grid.RowDefinitions.Take(65).Select((row, index) => new {
                Index = index, row.Offset, row.ActualHeight, HeightKind = row.Height.GridUnitType.ToString(),
                HeightValue = PublicLayoutNumber(row.Height.Value), MinHeight = PublicLayoutNumber(row.MinHeight), MaxHeight = PublicLayoutNumber(row.MaxHeight)
            }).ToArray() : null,
            GridRowCount = element is Grid rows ? (int?)rows.RowDefinitions.Count : null,
            GridRowsTruncated = element is Grid manyRows && manyRows.RowDefinitions.Count > 65
        };
    }

    private static object PublicLayoutNumber(double value) => double.IsFinite(value) ? value :
        value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class DeniedArchivePorts : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps,
        IDocumentCreationFactsReader, IDocumentCreationTypeReader, IDocumentSavePreferencesStore, IDocumentSaveInteraction,
        ICatalogReader, ILookupReader, ICatalogSettingsStore, ICatalogShareStore, IArchiveLocationProvider, ISearchPersonDirectory, ITypeLookupReader
    {
        internal int PreferenceReads, ForbiddenCalls, InteractionCancels;
        internal int SyntheticRecentReads, SyntheticPersonReads, InMemoryRememberCalls;
        internal int SyntheticTypeReads, CreationTypeReads, CreationReviewReads;
        private static readonly LookupEntry[] FixturePersons = [new(1, "Тестовая организация DocView")];
        private static readonly LookupEntry[] FixtureTypes = [new(1, "Тестовый договор")];
        private Task<T> Deny<T>() { Interlocked.Increment(ref ForbiddenCalls); return Task.FromException<T>(new InvalidOperationException("Initial archive visual fixture has no provider authority.")); }
        private Task Deny() => Deny<bool>();
        public Task<DocumentSavePreferences?> LoadAsync(int actorId, CancellationToken token) { token.ThrowIfCancellationRequested(); PreferenceReads++; return Task.FromResult<DocumentSavePreferences?>(new(true, false, false)); }
        public Task<bool> SaveAsync(int actorId, DocumentSaveOptionChoices choices, CancellationToken token) => Deny<bool>();
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) { InteractionCancels++; return Task.FromResult<DocumentSavePickedSource?>(null); }
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) { InteractionCancels++; return Task.FromResult(false); }
        public Task<DocumentCreationFacts?> ReadAsync(int actorId, DocumentPropertyDraft input, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); if (actorId != 1) return Deny<DocumentCreationFacts?>(); CreationReviewReads++;
            return Task.FromResult<DocumentCreationFacts?>(input.Values.TypeId == 1 ? new(1, true, input.EditablePersonIds.Any(id => FixturePersons.Any(row => row.Id == id)), false) : null);
        }
        public Task<DocumentCreationTypeOptions?> ReadAsync(int actorId, int typeId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); if (actorId != 1) return Deny<DocumentCreationTypeOptions?>(); CreationTypeReads++;
            return Task.FromResult<DocumentCreationTypeOptions?>(typeId == 1 ? new(1, true, false, false) : null);
        }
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
        public Task<LookupPage> ReadLookupAsync(LookupKind kind, string text, PageRequest page, CancellationToken token)
        {
            if (kind != LookupKind.Person) return Deny<LookupPage>();
            token.ThrowIfCancellationRequested(); SyntheticPersonReads++;
            var rows = FixturePersons.Where(row => row.Caption.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            return Task.FromResult(new LookupPage(rows.Skip(page.Offset).Take(page.Size).ToArray(), rows.Length > page.Offset + page.Size));
        }
        public Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); SyntheticRecentReads++;
            var rows = FixturePersons.Where(row => search.Words.Count > 0 && search.Words.All(word => row.Caption.Contains(word, StringComparison.CurrentCultureIgnoreCase))).ToArray();
            return Task.FromResult(new LookupPage(rows.Skip(page.Offset).Take(page.Size).ToArray(), rows.Length > page.Offset + page.Size));
        }
        public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
        { token.ThrowIfCancellationRequested(); SyntheticPersonReads++; return Task.FromResult<IReadOnlyList<LookupEntry>>(FixturePersons.Where(row => ids.Contains(row.Id)).ToArray()); }
        public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token)
        { token.ThrowIfCancellationRequested(); if (!FixturePersons.Any(row => row.Id == id)) return Deny<bool>(); InMemoryRememberCalls++; return Task.FromResult(true); }
        public Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section, int? parentId, string text, PageRequest page, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); SyntheticTypeReads++;
            var rows = section == DocumentTypeLookupSection.All ? FixtureTypes.Where(row => row.Caption.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToArray() : [];
            return Task.FromResult(new LookupPage(rows.Skip(page.Offset).Take(page.Size).ToArray(), rows.Length > page.Offset + page.Size));
        }
        public Task<bool> HasTypeChildrenAsync(int typeId, CancellationToken token) { token.ThrowIfCancellationRequested(); SyntheticTypeReads++; return Task.FromResult(false); }
        public Task<int?> LocateTypeLookupAsync(int typeId, CancellationToken token) { token.ThrowIfCancellationRequested(); SyntheticTypeReads++; return Task.FromResult<int?>(typeId == 1 ? 0 : null); }
        public Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
        { token.ThrowIfCancellationRequested(); SyntheticTypeReads++; return Task.FromResult<IReadOnlyList<LookupEntry>>(FixtureTypes.Where(row => ids.Contains(row.Id)).ToArray()); }
        public Task<CatalogWriteReceipt> SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected, CancellationToken token) => Deny<CatalogWriteReceipt>();
        public Task<CatalogWriteReceipt> ShareAsync(CatalogShareRequest request, CancellationToken token) => Deny<CatalogWriteReceipt>();
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => Deny<IReadOnlyList<ArchiveImageLocation>?>();
    }
}
