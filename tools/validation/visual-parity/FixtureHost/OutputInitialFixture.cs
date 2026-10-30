using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private const string OutputFixtureOwnerRoot = @"C:\Dev\StandRecovery-2026-10-27\a66-final-92952bb863044a559c55d2c8a9d93e3e";
    private const string OutputFixtureWorkerManifestSha = "D948AD3E8C8F16878BE4A316D0CE9BCD7AF9C54D3223257AA96055C16A8FC5FC";
    private static OutputInitialFixture CreateOutputInitialFixture(string mode, string? output = null)
    {
        string state = Environment.GetEnvironmentVariable("DOCVIEW_QA_OUTPUT_STATE") ?? "Empty";
        string alignment = Environment.GetEnvironmentVariable("DOCVIEW_QA_OUTPUT_ALIGNMENT") ?? "";
        if (alignment.Length != 0 && (alignment != "LegacyMultipleFitPage" || mode != "DiskInitial" || state != "Multiple"))
            throw new ArgumentException("LegacyMultipleFitPage is an explicitly DiskInitial/Multiple-only fixture profile.");
        if (state is not ("Empty" or "Single" or "Multiple" or "MultipleApply" or "LongValues" or "InvalidPages" or "SourceUnavailable" or "OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited" or "PageCount119" or "PageCount1000"))
            throw new ArgumentException("Unknown bounded output fixture state.");
        if (state != "Empty") return CreateLocalOutputFixture(mode, state, output ?? throw new ArgumentException("Populated local fixture requires the root-owned fresh output directory."), alignment == "LegacyMultipleFitPage");
        bool email = mode == "EmailInitial"; var transport = email ? OutputTransport.Email : OutputTransport.Download;
        var ports = new DeniedOutputPorts(); DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null;
        if (email)
        {
            delivery = new DeliveryCoordinator(ports);
            mail = new MailComposeViewModel(new MailWorkflow(delivery, ports, ports), 1,
                [new MailRecipient("fixture-sender@example.invalid", "Synthetic fixture sender")], [], new OutputSelection(OutputTransport.Email, "", []));
        }
        var model = new ImageOutputViewModel(transport, ports, NullLoggerFactory.Instance, mail,
            initialize: _ => { ports.Initializations++; return Task.CompletedTask; },
            release: async () => { if (delivery is not null) await delivery.DisposeAsync(); ports.OwnerReleaseCalls++; }, allowLocalFiles: true);
        var window = new ImageOutputWindow(model, NullLoggerFactory.Instance);
        // The product constructor installs the real empty-mail confirmation. This initial-only QA composition
        // supplies Cancel instead; no sender authorization, attachment preparation or transport may begin.
        model.ConfirmWithoutAttachments = _ => { ports.CancelledEmptyMailConfirmations++; return Task.FromResult(false); };
        window.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is Button button) ports.RecordUiAction(AutomationProperties.GetAutomationId(button));
        }), handledEventsToo: true);
        return new(window, model, ports, email, state);
    }
    private sealed record OutputInitialFixture(ImageOutputWindow Window, ImageOutputViewModel Model, DeniedOutputPorts Ports, bool Email, string State, OwnedLocalOutputFixture? Local = null)
    {
        internal object? LocalFacts() => Local?.Facts(Model);
        internal async Task WaitReadyAsync()
        {
            using var deadline = new CancellationTokenSource(Local is null ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2));
            // ImageOutputViewModel's public Execute/Initialize APIs expose cancellation through Cancel(), not a token argument.
            using var cancel = deadline.Token.Register(Model.Cancel);
            try
            {
                await WaitForInitializationAsync(deadline.Token);
                if (Local is not null) { await Local.ReadyAsync(Model, Window, Email, deadline.Token); return; }
                if (Model.Items.Count != 0 || Model.Selected is not null || Model.IsSealed || Ports.DeniedCount != 0 ||
                    Model.Mode != (Email ? OutputTransport.Email : OutputTransport.Download) || Model.Directory.Length != 0 || Model.Reason.Length != 0 ||
                    Email && (Model.Mail is null || Model.Mail.To.Length != 0 || Model.Mail.Subject.Length != 0 || !Model.Mail.InlineResources.IsEmpty))
                    throw new InvalidOperationException("Only the genuinely empty initial output composition is permitted.");
                deadline.Token.ThrowIfCancellationRequested();
            }
            catch (Exception failure)
            {
                var errors = new List<Exception> { failure }; Model.Cancel();
                try { Local?.RecordFailure(Model, failure, "before-cleanup"); } catch (Exception receiptFailure) { errors.Add(receiptFailure); }
                try { await Window.CloseOwnedAsync(); } catch (Exception cleanupFailure) { errors.Add(cleanupFailure); }
                try { Local?.RecordFailure(Model, failure, "after-cleanup", errors.Skip(1).Select(error => error.GetType().FullName).ToArray()); } catch (Exception receiptFailure) { errors.Add(receiptFailure); }
                if (errors.Count > 1) throw new AggregateException("Output fixture failed; actual cleanup/receipt outcomes are preserved.", errors);
                throw;
            }
        }
        private async Task WaitForInitializationAsync(CancellationToken token)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Evaluate()
            {
                if (!Window.IsVisible) completion.TrySetException(new InvalidOperationException("Output initial state did not stabilize."));
                else if (Ports.Initializations == 1 && !Model.IsBusy) completion.TrySetResult();
            }
            PropertyChangedEventHandler changed = (_, _) => Evaluate();
            DependencyPropertyChangedEventHandler visibilityChanged = (_, _) => Evaluate();
            Model.PropertyChanged += changed; Window.IsVisibleChanged += visibilityChanged;
            using var cancellation = token.Register(() => completion.TrySetCanceled(token));
            try
            {
                await Window.Dispatcher.InvokeAsync(Evaluate, System.Windows.Threading.DispatcherPriority.ContextIdle, token);
                await completion.Task;
            }
            finally { Model.PropertyChanged -= changed; Window.IsVisibleChanged -= visibilityChanged; }
        }
        internal object Facts() => new
        {
            State, SharedActualWindowClass = typeof(ImageOutputWindow).FullName, Transport = Model.Mode.ToString(), EmptyItems = Model.Items.Count == 0,
            SelectedImageAbsent = Model.Selected is null, Model.IsBusy, Model.IsSealed, Model.CanEdit, Model.AllowLocalFiles, Model.OverwriteFiles,
            DirectoryEmpty = Model.Directory.Length == 0, ReasonEmpty = Model.Reason.Length == 0,
            Directory = Model.Directory, Reason = Model.Reason, Email,
            SenderAddress = Model.Mail?.Sender.Address, SenderAuthority = Email ? "Synthetic fixture only; no actual mailbox authorization" : null,
            SenderCount = Model.Mail?.Senders.Length, RecipientsEmpty = Model.Mail is null || Model.Mail.To.Length == 0,
            SubjectEmpty = Model.Mail is null || Model.Mail.Subject.Length == 0, BodyCharacterCount = Model.Mail?.HtmlBody.Length,
            InlineResourceCount = Model.Mail?.InlineResources.Length, Ports.Initializations, Ports.Disposed, Ports.OwnerReleaseCalls,
            Ports.CancelledEmptyMailConfirmations, ForbiddenOperations = Ports.DeniedSnapshot(), ForbiddenOperationCount = Ports.DeniedCount,
            UiActionClicks = Ports.UiSnapshot(), RealEwsCreated = false, RealMailboxConfigurationLoaded = false,
            DocumentChooser = "Not supplied: actual view returns without invoking a chooser", FileRegistration = "Not supplied: actual view returns before opening an OS picker",
            RecipientChooser = "Not supplied: actual view returns without a chooser", EmptyMailConfirmation = "Explicit cancel-only fixture callback",
            SqlCalls = 0, ActualMailSends = 0, ActualArchiveWrites = 0, ActualOwnedLocalDownloads = Local?.PublishedCount ?? 0,
            LegacyBaseline = false, NormalApplicationComposition = false, BehaviorAcceptance = false, PopulatedEditorAcceptance = false,
            LocalFixture = Local?.Facts(Model)
        };
    }
    private static OutputInitialFixture CreateLocalOutputFixture(string mode, string state, string output, bool legacyAlignment)
    {
        bool email = mode == "EmailInitial";
        if (email && state == "MultipleApply") throw new ArgumentException("MultipleApply is an explicitly Disk-only local graph fixture.");
        if (email && (state is "OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited")) throw new ArgumentException("OwnedExport states are Disk-only fixtures; Email transport is always denied.");
        string worker = ValidateOutputFixtureWorker();
        string root = RequireOutputOwnedPath(Path.Combine(Path.GetFullPath(output), "local-output-fixture"));
        if (Directory.Exists(root) || File.Exists(root)) throw new IOException("Fresh owned local-output fixture root required.");
        var drive = new DriveInfo(Path.GetPathRoot(root)!);
        if (drive.DriveType != DriveType.Fixed || !drive.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase)) throw new IOException("Owned local fixture requires a fixed NTFS volume.");
        string observedInputHash = VerifyOutputFixtureInput(ArchiveFixtureInput);
        Directory.CreateDirectory(root);
        var pageCountSource = state is "PageCount119" or "PageCount1000" ? CreateOwnedPageCountSource(root, state == "PageCount119" ? 119 : 1000) : null;
        var ports = new DeniedOutputPorts();
        var diagnosticLogs = new BoundedLocalFixtureLogs();
        var logging = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(diagnosticLogs));
        var artifacts = new ProcessEditingArtifactProvider(Path.Combine(root, "artifacts"), worker, ports, logging.CreateLogger<ProcessEditingArtifactProvider>());
        var property = new DocumentPropertyService(ports, logging.CreateLogger<DocumentPropertyService>());
        var admission = new DocumentReleaseAdmission(ports, ports, ports, logging.CreateLogger<DocumentReleaseAdmission>());
        var workspace = new ImageOutputWorkspace(artifacts, ports, property, admission, ports, 1, "A66-OWNED-LOCAL-FIXTURE", logging);
        var owned = new OwnedLocalOutputFixture(state, root, workspace, artifacts, ports, logging, diagnosticLogs, observedInputHash, pageCountSource, legacyAlignment);
        var sources = new List<(EditingImportChoice Choice, string Name)>();
        if (state == "SourceUnavailable")
        {
            string missing = RequireOutputOwnedPath(Path.Combine(root, "input", "missing-owned-source.tif"));
            if (File.Exists(missing) || Directory.Exists(missing)) throw new IOException("The owned missing-source test path unexpectedly exists.");
            sources.Add((artifacts.RegisterImport(missing), "DOCVIEW-TEST-v1-A66"));
        }
        else if (state is "Multiple" or "MultipleApply")
        {
            foreach (string side in new[] { "a", "b" })
            {
                string caption = legacyAlignment ? "DOCVIEW-TEST-v1-A66-local.tif" : "DOCVIEW-TEST-v1-A66";
                string copy = RequireOutputOwnedPath(Path.Combine(root, "input", side, legacyAlignment ? caption : "DOCVIEW-TEST-v1-A66.tif"));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!); File.Copy(ArchiveFixtureInput, copy, overwrite: false); VerifyOutputFixtureInput(copy);
                var choice = artifacts.RegisterImport(copy);
                sources.Add((choice, caption));
                if (legacyAlignment) owned.RegisterAlignmentSource(side, copy, choice.Selection.Id, caption);
            }
        }
        else sources.Add((artifacts.RegisterImport(pageCountSource?.Path ?? ArchiveFixtureInput), "DOCVIEW-TEST-v1-A66"));
        owned.Registrations.AddRange(sources.Select(source => source.Choice));
        DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null;
        if (email)
        {
            delivery = new DeliveryCoordinator(ports);
            mail = new MailComposeViewModel(new MailWorkflow(delivery, ports, ports), 1,
                [new MailRecipient("fixture-sender@example.invalid", "Synthetic fixture sender")], [], new OutputSelection(OutputTransport.Email, "", []));
        }
        var model = new ImageOutputViewModel(email ? OutputTransport.Email : OutputTransport.Download, owned, logging, mail,
            initialize: async token =>
            {
                ports.Initializations++;
                foreach (var source in sources) await workspace.AddLocalAsync(source.Choice.Selection, source.Name, OutputLocalProvenance.FreeFile, token);
            },
            release: async () => { if (delivery is not null) await delivery.DisposeAsync(); ports.OwnerReleaseCalls++; }, allowLocalFiles: true)
        { Reason = "А66: собственный локальный fixture", Directory = owned.Destination };
        if (state is "OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited") Directory.CreateDirectory(owned.Destination);
        if (state == "LongValues")
        {
            model.Reason = "А66 — " + new string('Д', 400);
            if (mail is not null) { mail.To = "fixture-recipient@example.invalid"; mail.Subject = "А66 — " + new string('Т', 240); }
        }
        owned.ObserveModel(model);
        var window = new ImageOutputWindow(model, logging);
        model.ConfirmWithoutAttachments = _ => { ports.CancelledEmptyMailConfirmations++; return Task.FromResult(false); };
        window.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, args) =>
        { if (args.OriginalSource is Button button) ports.RecordUiAction(AutomationProperties.GetAutomationId(button)); }), handledEventsToo: true);
        return new(window, model, ports, email, state, owned);
    }
    private static string RequireOutputOwnedPath(string path)
    {
        string full = Path.GetFullPath(path), prefix = Path.GetFullPath(OutputFixtureOwnerRoot) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new IOException("Local fixture path escaped the approved owned QA root.");
        // Inspect the leaf itself as well as every ancestor. GetAttributes also observes dangling links
        // that File.Exists/Directory.Exists report as absent; other attribute errors fail closed.
        for (string? current = full; current is not null; current = Path.GetDirectoryName(current))
        {
            try { if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse points are not permitted in owned QA paths."); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }
    private static string VerifyOutputFixtureInput(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != 3796) throw new IOException("Exact 3796-byte owned three-page TIFF is required.");
        using var source = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(source));
        if (hash != ArchiveFixtureSha) throw new IOException("Owned TIFF source pin changed.");
        return hash;
    }
    private static string ValidateOutputFixtureWorker()
    {
        string manifest = RequireOutputOwnedPath(Path.Combine(OutputFixtureOwnerRoot, "native-worker-pins.json"));
        using (var stream = File.OpenRead(manifest))
            if (Convert.ToHexString(SHA256.HashData(stream)) != OutputFixtureWorkerManifestSha) throw new IOException("Approved Native worker manifest pin changed.");
        using var json = JsonDocument.Parse(File.ReadAllBytes(manifest));
        string root = RequireOutputOwnedPath(Path.Combine(OutputFixtureOwnerRoot, "native-worker"));
        string executable = RequireOutputOwnedPath(Path.Combine(root, "DocView.Imaging.Worker.exe"));
        if (json.RootElement.GetProperty("Backend").GetString() != "Native" ||
            !string.Equals(json.RootElement.GetProperty("Executable").GetString(), executable, StringComparison.OrdinalIgnoreCase)) throw new IOException("Native worker executable identity changed.");
        var files = json.RootElement.GetProperty("Files").EnumerateArray().ToArray();
        if (files.Length != 28 || Directory.EnumerateDirectories(root).Any() || Directory.EnumerateFiles(root).Count() != 28) throw new IOException("Approved Native worker bundle membership changed.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in files)
        {
            string relative = entry.GetProperty("RelativePath").GetString()!;
            if (relative != Path.GetFileName(relative) || !names.Add(relative)) throw new IOException("Unexpected worker bundle relative path.");
            string file = RequireOutputOwnedPath(Path.Combine(root, relative));
            if (new FileInfo(file).Length != entry.GetProperty("Bytes").GetInt64()) throw new IOException("Native worker bundle length changed.");
            using var stream = File.OpenRead(file);
            if (Convert.ToHexString(SHA256.HashData(stream)) != entry.GetProperty("Sha256").GetString()) throw new IOException("Native worker bundle SHA changed.");
        }
        return executable;
    }
    /// <summary>Capability-reducing QA wrapper around the real local/native workspace; it never fabricates admission, editors, facts or receipts.</summary>
    private sealed partial class OwnedLocalOutputFixture(string state, string root, ImageOutputWorkspace actual,
        ProcessEditingArtifactProvider artifacts, DeniedOutputPorts ports, ILoggerFactory logging,
        BoundedLocalFixtureLogs diagnosticLogs, string observedInputHash, OwnedPageCountSource? pageCountSource, bool legacyAlignment) : IImageOutputWorkspace
    {
        internal List<EditingImportChoice> Registrations { get; } = [];
        internal string Destination { get; } = RequireOutputOwnedPath(Path.Combine(root, "export"));
        internal int PublishedCount;
        private int prepareCalls, sealCalls, saveCalls;
        private bool ready, disposed;
        private DiskOutputBatchResult? publication;
        private ImageOutputViewModel? observedModel;
        private OutputSelection? preparedCapture, sealedCapture;
        private readonly List<object> stages = [];
        private readonly List<object> postFailureProbes = [];
        private readonly List<object> reopenedOutputs = [];
        private string? actualSaveExceptionType, actualSaveRefusal, observedInputAfterCleanupHash;
        private bool knownPrePublicationReviewRefusal;
        private object? actualExportDirectoryObservation;
        private bool observableEditorReadinessSatisfied;
        private object? authoredApplyProfile;
        private sealed record AlignmentSource(string Key, string Path, Guid RegistrationId, string Caption, long Bytes, string Sha256);
        private readonly List<AlignmentSource> alignmentSources = [];
        private object? authoredLegacyAlignmentProfile;
        private FrameworkElement? alignmentPointerPage;
        private MouseButtonEventHandler? alignmentPointerHandler;
        private RoutedEventHandler? alignmentPointerUnloaded;
        private readonly List<object> alignmentPointerWitnesses = [];
        private int alignmentPointerExtraEvents;
        private string observableEditorReadiness = "NotObserved";
        internal void ObserveModel(ImageOutputViewModel model) => observedModel = model;
        internal void RegisterAlignmentSource(string key, string path, Guid registrationId, string caption)
        {
            if (!legacyAlignment || state != "Multiple" || key is not ("a" or "b") || alignmentSources.Any(item => item.Key == key || item.RegistrationId == registrationId))
                throw new InvalidOperationException("Unexpected authored alignment source binding.");
            string hash = VerifyOutputFixtureInput(path);
            alignmentSources.Add(new(key, path, registrationId, caption, new FileInfo(path).Length, hash));
        }
        public IReadOnlyList<ImageOutputWorkspaceItem> Items => actual.Items;
        public IReadOnlyList<string> Refusals => actual.Refusals;
        public Task AddArchiveAsync(DocumentReadContext origin, ImmutableArray<int> documents, int? selectedImage, OutputTransport mode, CancellationToken token) => ports.Denied<bool>("ArchiveAdmission");
        public Task AddLocalAsync(EditingImportSelection source, string name, OutputLocalProvenance provenance, CancellationToken token) => ports.Denied<bool>("UnreviewedLocalAdmission");
        public async Task PrepareDestinationAsync(string directory, OutputSelection selection, DiskOutputCollisionIntent collision, CancellationToken token)
        {
            if (state is not ("OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited") || !string.Equals(Path.GetFullPath(directory), Destination, StringComparison.OrdinalIgnoreCase) || collision != DiskOutputCollisionIntent.CopyName)
            { await ports.Denied<bool>("DestinationPreparation"); return; }
            RequireOutputOwnedPath(directory); prepareCalls++; preparedCapture = selection; CaptureStage("BeforeActualPrepareDestination");
            await actual.PrepareDestinationAsync(directory, selection, collision, token); CaptureStage("AfterActualPrepareDestination");
        }
        public async Task SealAsync(OutputSelection selection, CancellationToken token, bool confirmedWithoutAttachments = false)
        {
            if (state is not ("OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited") || selection.Transport != OutputTransport.Download || confirmedWithoutAttachments) { await ports.Denied<bool>("Seal"); return; }
            sealCalls++; CaptureStage("BeforeActualSeal"); await actual.SealAsync(selection, token, false); sealedCapture = selection; CaptureStage("AfterActualSeal");
        }
        public async Task<DiskOutputBatchResult> SaveAsync(string directory, DiskOutputCollisionIntent collision, CancellationToken token)
        {
            if (state is not ("OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited") || !string.Equals(Path.GetFullPath(directory), Destination, StringComparison.OrdinalIgnoreCase) || collision != DiskOutputCollisionIntent.CopyName)
                return await ports.Denied<DiskOutputBatchResult>("DownloadPublication");
            RequireOutputOwnedPath(directory); saveCalls++; CaptureStage("BeforeActualSave");
            try { publication = await actual.SaveAsync(directory, collision, token); CaptureStage("AfterActualSaveResult"); }
            catch (Exception failure)
            {
                actualSaveExceptionType = failure.GetType().FullName;
                actualSaveRefusal = failure is DocumentContentException safeFailure ? safeFailure.Message : null;
                // This exact source-owned rejection is raised before DiskOutputWorkflow construction/dispatch.
                // It is a known review refusal, not a publication receipt or an inferred successful rollback.
                knownPrePublicationReviewRefusal = failure is DocumentContentException && actualSaveRefusal == "Права или исходные изображения изменились.";
                CaptureStage("ActualSaveRejected");
                try { await ProbePostFailureFactsAsync(token); }
                catch (Exception probeFailure) { postFailureProbes.Add(new { Label = "PostFailureProbeFailed", ExceptionType = probeFailure.GetType().FullName, NotTimeOfDecisionFacts = true }); }
                throw;
            }
            PublishedCount = publication.PublishedFiles.Count(); return publication;
        }
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) => new(ports.Denied<OutputFactsReadResult>("MailFacts"));
        public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token) => new(ports.Denied<IPreparedMail>("MailPreparation"));
        private void CaptureStage(string label)
        {
            if (stages.Count >= 32) return;
            var captured = sealedCapture ?? preparedCapture;
            stages.Add(new
            {
                Label = label, Utc = DateTimeOffset.UtcNow, ReadOnlyGettersOnly = true, ModelCanEdit = observedModel?.CanEdit, ModelBusy = observedModel?.IsBusy,
                Captured = captured?.Items.Select(item => new { item.CapturedFacts.ItemId, item.CapturedFacts.Source, item.CapturedFacts.EditingRevision,
                    item.CapturedFacts.Available, GraphRevision = item.Editing?.Revision, PageCount = item.Editing?.Pages.Length }).ToArray(),
                Rows = observedModel?.Items.Select(row => new { row.DocumentIdentity, Revision = row.Editor?.State?.Graph.Revision,
                    Availability = row.Editor?.State?.Availability.ToString(), EditorBusy = row.Editor?.IsBusy, EditorCanEdit = row.Editor?.CanEdit,
                    ActivePage = row.Editor?.ActivePage?.Id, ActiveAnnotationsReady = row.Editor?.ActiveAnnotations is not null,
                    AnnotationInspectionCommandRunning = row.Editor?.InspectAnnotationsCommand.IsRunning,
                    AnnotationPagesLoaded = row.Editor?.State?.Graph.Annotations?.Count, IsRendering = row.Editor?.IsRendering,
                    IsLoadingThumbnails = row.Editor?.IsLoadingThumbnails, HasRenderError = !string.IsNullOrEmpty(row.Editor?.RenderError),
                    HasThumbnailError = !string.IsNullOrEmpty(row.Editor?.ThumbnailError), HasPerPageThumbnailError = row.Editor?.VisibleThumbnails.Any(thumbnail => thumbnail.Error.Length > 0),
                    FramePresent = row.Editor?.CurrentRenderedPage is not null,
                    FramePage = row.Editor?.CurrentRenderedPage?.Page, FrameRevision = row.Editor?.CurrentRenderedPage?.GraphRevision }).ToArray()
            });
        }
        private async Task WaitForObservableEditorReadinessAsync(ImageOutputViewModel model, Window window, CancellationToken token)
        {
            CaptureStage("BeforeObservableEditorReadiness");
            if (model.Items.Count == 0)
            {
                observableEditorReadiness = "NoAdmittedEditor_FrameNotRequiredByDesign";
                CaptureStage("NoAdmittedEditorFrameByDesign"); return;
            }
            var tabs = Descendants(window).OfType<TabControl>().Single(tab => AutomationProperties.GetAutomationId(tab) == "Output.Tabs");
            var editors = model.Items.Select(row => row.Editor ?? throw new InvalidOperationException("A local admitted row unexpectedly has no real editor.")).Distinct().ToArray();
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            bool initialDispatcherIdleReached = false;
            var observedThumbnails = new HashSet<EditingPageThumbnail>();
            PropertyChangedEventHandler? thumbnailChanged = null;
            void ReconcileThumbnailSubscriptions()
            {
                // VisibleThumbnails is a replaced IReadOnlyList, announced by editor.PropertyChanged;
                // each retained row publishes its own frame/error changes independently.
                var visible = editors.SelectMany(editor => editor.VisibleThumbnails).Distinct().Take(257).ToArray();
                if (visible.Length > 256) throw new InvalidOperationException("Fixed two-image QA thumbnail observation exceeded its bounded viewport budget.");
                var current = visible.ToHashSet();
                foreach (var old in observedThumbnails.Where(row => !current.Contains(row)).ToArray()) { old.PropertyChanged -= thumbnailChanged; observedThumbnails.Remove(old); }
                foreach (var row in current) if (observedThumbnails.Add(row)) row.PropertyChanged += thumbnailChanged;
            }
            void Evaluate()
            {
                if (completion.Task.IsCompleted || !initialDispatcherIdleReached) return;
                try
                {
                    token.ThrowIfCancellationRequested();
                    ReconcileThumbnailSubscriptions();
                    if (!window.IsVisible || editors.Any(editor => editor.IsClosed)) throw new InvalidOperationException("Actual editor closed before readiness.");
                    if (tabs.SelectedIndex != 0 || !tabs.IsVisible)
                    {
                        observableEditorReadiness = "EditingTabHidden_NotVisibleEditorBaseline";
                        throw new InvalidOperationException("Hidden Editing tab legitimately has no displayed frame; it cannot establish this visible native-editor baseline.");
                    }
                    if (editors.Any(editor => editor.RenderError.Length > 0 || editor.ThumbnailError.Length > 0 || editor.VisibleThumbnails.Any(row => row.Error.Length > 0)))
                    {
                        observableEditorReadiness = "ActualRenderOrThumbnailFailure";
                        throw new InvalidOperationException("Actual editor reports a render/thumbnail error; no automatic retry is performed.");
                    }
                    if (editors.Any(editor => editor.IsBusy || editor.IsRendering || editor.IsLoadingThumbnails || !editor.CanEdit || editor.State?.Availability != DocumentEditingAvailability.Available)) return;
                    if (model.Selected?.Editor is not { } selected || selected.ActivePage is not { IsIncluded: true } active ||
                        selected.State is not { } state || selected.ActiveAnnotations is null || selected.IsRendering || selected.IsLoadingThumbnails ||
                        selected.InspectAnnotationsCommand.IsRunning || selected.CurrentRenderedPage is not { } frame ||
                        frame.Page != active.Id || frame.GraphRevision != state.Graph.Revision) return;
                    observableEditorReadiness = "VisibleSelectedAnnotationsAndCurrentNativeFrame_EditorsIdle";
                    observableEditorReadinessSatisfied = true; completion.TrySetResult();
                }
                catch (Exception failure) { completion.TrySetException(failure); }
            }
            PropertyChangedEventHandler changed = (_, _) => Evaluate();
            thumbnailChanged = (_, _) => Evaluate();
            SelectionChangedEventHandler tabChanged = (_, _) => Evaluate();
            DependencyPropertyChangedEventHandler visibilityChanged = (_, _) => Evaluate();
            model.PropertyChanged += changed; tabs.SelectionChanged += tabChanged; window.IsVisibleChanged += visibilityChanged;
            foreach (var editor in editors) { editor.PropertyChanged += changed; editor.InspectAnnotationsCommand.PropertyChanged += changed; }
            using var cancellation = token.Register(() => completion.TrySetCanceled(token));
            try
            {
                // Attach first, then let genuine Loaded/layout/viewport producers publish their initial demand.
                // Readiness follows actual state/frame notifications, never a sleep or an injected inspection.
                await window.Dispatcher.InvokeAsync(() => { initialDispatcherIdleReached = true; Evaluate(); }, System.Windows.Threading.DispatcherPriority.ContextIdle, token);
                if (state == "PageCount1000" && model.Items.Count == 1)
                    await window.Dispatcher.InvokeAsync(() => WritePublicVisualGeometry(window,
                        RequireOutputOwnedPath(Path.Combine(Path.GetDirectoryName(root)!, "observed-layout.json")),
                        new { State = state, model.IsBusy, model.CanEdit, ActualRows = model.Items.Count,
                            Rows = model.Items.Select(row => new { row.DocumentIdentity, row.Included,
                                PageCount = row.Editor?.State?.Graph.Pages.Length, Availability = row.Editor?.State?.Availability.ToString(),
                                SourceCurrentPageNumber = row.Editor?.CurrentPageNumber, ActivePageId = row.Editor?.ActivePage?.Id,
                                ActiveAnnotationsReady = row.Editor?.ActiveAnnotations is not null,
                                IsRendering = row.Editor?.IsRendering, IsLoadingThumbnails = row.Editor?.IsLoadingThumbnails,
                                CurrentRenderedPage = row.Editor?.CurrentRenderedPage?.Page,
                                CurrentRenderedRevision = row.Editor?.CurrentRenderedPage?.GraphRevision,
                                RenderErrorPresent = !string.IsNullOrEmpty(row.Editor?.RenderError),
                                ThumbnailErrorPresent = !string.IsNullOrEmpty(row.Editor?.ThumbnailError) }).ToArray() }),
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle, token);
                await completion.Task;
                CaptureStage("AfterObservableEditorReadiness");
            }
            finally
            {
                model.PropertyChanged -= changed; tabs.SelectionChanged -= tabChanged; window.IsVisibleChanged -= visibilityChanged;
                foreach (var editor in editors) { editor.PropertyChanged -= changed; editor.InspectAnnotationsCommand.PropertyChanged -= changed; }
                foreach (var row in observedThumbnails) row.PropertyChanged -= thumbnailChanged;
            }
        }
        private async Task ProbePostFailureFactsAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (sealedCapture is not { } captured) return;
            // Pure shape validation uses the already captured metadata only to obtain a lookup key.
            // Its plan is never passed to publication or treated as a current-authority observation.
            var shape = OutputPlanBuilder.Build(captured, [.. captured.Items.Where(item => item.IsSelected).Select(item => item.CapturedFacts)]);
            postFailureProbes.Add(new { Label = "PostFailureCapturedShapeOnly", Status = shape.Status.ToString(), Issue = shape.Issue.ToString(), NotTimeOfDecisionFacts = true, GrantsPublicationAuthority = false });
            if (shape.Plan is null) return;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(5));
            foreach (var item in shape.Plan.Items.Take(2))
            {
                var current = await actual.ReadAsync(item, deadline.Token);
                postFailureProbes.Add(new { Label = "PostFailureActualFactsProbe", Utc = DateTimeOffset.UtcNow, Status = current.Status.ToString(),
                    ActualFacts = current.Facts, NotTimeOfDecisionFacts = true,
                    RevisionFieldMeaning = "The workspace facts retain the captured revision and mark Available=false on a revision mismatch; use read-only stage snapshots for observed editor revision." });
            }
            CaptureStage("AfterPostFailureProbe");
        }
        internal async Task ReadyAsync(ImageOutputViewModel model, Window window, bool email, CancellationToken token)
        {
            if (ready) return;
            int expected = state == "SourceUnavailable" ? 0 : state is "Multiple" or "MultipleApply" ? 2 : 1;
            if (model.Items.Count != expected) throw new InvalidOperationException("Real local output fixture admission returned an unexpected row count.");
            if (state == "OwnedExportRapid")
            {
                observableEditorReadiness = "RapidRelease_NoQaMetadataOrFrameWait_ProductContractUnderTest";
                CaptureStage("RapidBeforeProductMetadataPreparation");
            }
            else await WaitForObservableEditorReadinessAsync(model, window, token);
            if (legacyAlignment) await PrepareLegacyAlignmentAsync(model, window, email, token);
            token.ThrowIfCancellationRequested();
            if (ports.DeniedCount != 0 || model.Items.Count != expected ||
                state != "OwnedExportRapid" && model.Items.Any(row => row.Editor?.State?.Graph.Pages.Length != (pageCountSource?.PageCount ?? 3) || row.Editor?.State?.Availability != DocumentEditingAvailability.Available))
                throw new InvalidOperationException("Real local output fixture admission failed or escaped its approved scope.");
            if (state is "Multiple" or "MultipleApply" && (model.Items.Select(row => row.DocumentIdentity).Distinct().Count() != 2 || model.Items.Select(row => row.DocumentCaption).Distinct().Count() != 1))
                throw new InvalidOperationException("Same-caption fixture did not retain two genuine local registration identities.");
            if (state == "MultipleApply") await PrepareMultipleApplyProfileAsync(model, window, email, token);
            if (state == "SourceUnavailable" && model.Status.Length == 0) throw new InvalidOperationException("Real missing-source import did not expose an actual VM error.");
            if (state == "LongValues") model.Items[0].Name = "А66 — " + new string('И', 160);
            if (state == "InvalidPages")
            {
                if (email) { model.Mail!.To = "fixture-recipient@example.invalid"; model.Mail.Subject = "А66: ошибка диапазона"; }
                model.Items[0].PageMode = ImageOutputPageMode.Span; model.Items[0].Pages = "1-99";
                await model.ExecuteAsync();
                token.ThrowIfCancellationRequested();
                if (model.Status.Length == 0 || model.IsSealed || prepareCalls != 0 || sealCalls != 0 || saveCalls != 0 || ports.DeniedCount != 0)
                    throw new InvalidOperationException("Invalid page text reached output preparation or did not produce actual validation feedback.");
            }
            if (state == "OwnedExportEdited") await PrepareEditedFixtureAsync(model, window, token);
            if (state is "OwnedExport" or "OwnedExportRapid" or "OwnedExportEdited")
            {
                CaptureStage("ReadyBeforeSingleExecute");
                await model.ExecuteAsync();
                token.ThrowIfCancellationRequested();
                if (!model.IsSealed || PublishedCount != 1 || prepareCalls != 1 || sealCalls != 1 || saveCalls != 1 || publication is null || model.Receipts.Count != 1 || ports.DeniedCount != 0)
                    throw new InvalidOperationException("Owned local native export did not produce exactly one real publication receipt.");
                foreach (var file in publication.PublishedFiles)
                {
                    if (file.LogicalFileName != Path.GetFileName(file.LogicalFileName)) throw new IOException("Owned publication receipt contains an unexpected path.");
                    string saved = RequireOutputOwnedPath(Path.Combine(Destination, file.LogicalFileName));
                    if (new FileInfo(saved).Length != file.Length) throw new IOException("Published owned output bytes differ from the actual receipt.");
                    using var registered = artifacts.RegisterImport(saved);
                    await using var reopened = await artifacts.OpenImportAsync(registered.Selection, token);
                    if (reopened.NativePages.Length != 3 || reopened.PreferredOutput != EditingOutputFormat.Tiff) throw new IOException("Actual owned native export did not reopen as the original three-page TIFF.");
                    reopenedOutputs.Add(new { file.LogicalFileName, ActualReopenedBytes = reopened.Bytes, ActualReopenedSha256 = reopened.Sha256,
                        ActualNativePages = reopened.NativePages.Length, ActualNativeFormat = reopened.PreferredOutput.ToString() });
                    if (state == "OwnedExportEdited") editedPixelVerification = VerifyEditedPixels(ArchiveFixtureInput, saved, token, evidence => editedPixelVerification = evidence);
                }
                ObserveActualExportDirectory();
            }
            token.ThrowIfCancellationRequested(); VerifyOutputFixtureInput(ArchiveFixtureInput); pageCountSource?.Verify(); ready = true;
        }
        private async Task PrepareLegacyAlignmentAsync(ImageOutputViewModel model, Window window, bool email, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (email || state != "Multiple" || model.Mode != OutputTransport.Download || model.Items.Count != 2 ||
                alignmentSources.Count != 2 || alignmentSources.Select(item => item.RegistrationId).Distinct().Count() != 2 ||
                alignmentSources.Any(item => item.Bytes != 3796 || item.Sha256 != ArchiveFixtureSha || item.Caption != "DOCVIEW-TEST-v1-A66-local.tif") ||
                model.Items.Any(row => !row.Included || row.DocumentCaption != "DOCVIEW-TEST-v1-A66-local.tif" || row.Editor?.State?.Graph.Pages.Length != 3))
                throw new InvalidOperationException("Exact two-source legacy alignment profile is unavailable.");
            foreach (var source in alignmentSources) VerifyOutputFixtureInput(source.Path);
            var selectedBinding = alignmentSources.Single(item => item.Key == "b");
            var selected = model.Items.Single(row => row.DocumentIdentity.LocalRegistrationId == selectedBinding.RegistrationId);
            var editor = selected.Editor ?? throw new InvalidOperationException("Aligned source B has no actual editor.");
            var graphsBefore = model.Items.ToDictionary(row => row.DocumentIdentity, row => row.Editor!.State!.Graph);
            CaptureStage("BeforeAuthoredLegacyAlignment");
            model.Selected = selected;
            if (model.Selected != selected || !editor.DisplayModeCommand.CanExecute(EditorDisplayMode.FitPage))
                throw new InvalidOperationException("Public source B selection/FitPage mode is unavailable; no retry or fallback.");
            await editor.DisplayModeCommand.ExecuteAsync(EditorDisplayMode.FitPage);
            if (editor.DisplayModeCommand.Error.Length != 0 || editor.DisplayMode != EditorDisplayMode.FitPage)
                throw new InvalidOperationException("Single public FitPage command did not establish the authored mode.");
            observableEditorReadinessSatisfied = false;
            observableEditorReadiness = "AuthoredLegacyAlignmentAwaitingActualSelectedFrame";
            await WaitForObservableEditorReadinessAsync(model, window, token);
            if (model.Selected != selected || editor.DisplayMode != EditorDisplayMode.FitPage || editor.ActivePage?.SourcePageIndex != 0 ||
                model.Items.Any(row => row.Editor?.State?.Graph is not { } graph || !graph.Pages.SequenceEqual(graphsBefore[row.DocumentIdentity].Pages)) ||
                ports.DeniedCount != 0 || prepareCalls != 0 || sealCalls != 0 || saveCalls != 0 || PublishedCount != 0)
                throw new InvalidOperationException("Authored view alignment changed page content or crossed the no-publication boundary.");
            authoredLegacyAlignmentProfile = new {
                Profile = "LegacyMultipleFitPage", Sources = alignmentSources.ToArray(), SelectedKey = "b", selected.DocumentIdentity,
                PublicSetup = "model.Selected = unique registration B; DisplayModeCommand.ExecuteAsync(FitPage) once; actual observable editor readiness",
                DisplayMode = editor.DisplayMode.ToString(), editor.DisplayLayout, editor.DisplayScrollX, editor.DisplayScrollY,
                ActiveSourcePageIndex = editor.ActivePage?.SourcePageIndex, editor.CurrentPageNumber,
                FramePresent = editor.CurrentRenderedPage is not null, FramePage = editor.CurrentRenderedPage?.Page,
                FrameRevision = editor.CurrentRenderedPage?.GraphRevision, GraphRevision = editor.State?.Graph.Revision,
                PageContentUnchanged = true, MetadataActivationNotContentEdit = true, FitModeCommandDispatches = 1,
                VisualParity = false, LegacyRuntimeIdentityEquivalence = false,
                Scope = "Separate authored fixture profile: exact source bytes/captions, distinct own registrations, source B/page1/FitPage. No export/mail/SQL or private callbacks."
            };
            CaptureStage("AfterAuthoredLegacyAlignmentActualFrame");
            AttachAlignmentPointerWitness(model, window, editor, selectedBinding.RegistrationId);
        }
        private void AttachAlignmentPointerWitness(ImageOutputViewModel model, Window window, DocumentEditorViewModel editor, Guid registrationB)
        {
            var pages = Descendants(window).OfType<FrameworkElement>().Where(element => element.IsVisible &&
                AutomationProperties.GetAutomationId(element) == "Editor.Page" && Window.GetWindow(element) == window).Take(2).ToArray();
            if (!legacyAlignment || alignmentPointerPage is not null || pages.Length != 1)
                throw new InvalidOperationException("Unique actual visible aligned Editor.Page required for the public pointer witness.");
            var page = pages[0];
            alignmentPointerPage = page;
            alignmentPointerHandler = (_, args) =>
            {
                // Public routed-event observation only. Never set Handled, focus, selection, commands or layout.
                if (!ready || args.ChangedButton != MouseButton.Right || args.ButtonState != MouseButtonState.Pressed) return;
                if (alignmentPointerWitnesses.Count != 0) { alignmentPointerExtraEvents++; return; }
                bool handledBefore = args.Handled;
                try
                {
                    var selectedNow = model.Selected;
                    if (selectedNow is null || selectedNow.DocumentIdentity.LocalRegistrationId != registrationB || selectedNow.Editor != editor ||
                        editor.DisplayMode != EditorDisplayMode.FitPage || editor.IsRendering ||
                        editor.DisplayLayout is not { } layout || editor.ActivePage is not { } active ||
                        editor.State?.Graph is not { } graph || editor.CurrentRenderedPage is not { } frame ||
                        frame.Page != active.Id || frame.GraphRevision != graph.Revision || !page.IsLoaded || !page.IsVisible ||
                        Window.GetWindow(page) != window)
                    {
                        alignmentPointerWitnesses.Add(new { Status = "BLOCKED_CURRENT_SELECTED_B_FITPAGE_FRAME", HandledBeforeObserver = handledBefore, HandledAfterObserver = args.Handled });
                        return;
                    }
                    var localPoint = args.GetPosition(page);
                    var screenPoint = page.PointToScreen(localPoint);
                    var roundTrip = page.PointFromScreen(screenPoint);
                    var nativePoint = layout.ToDisplayedNative(new(localPoint.X, localPoint.Y));
                    var clientBounds = page.TransformToAncestor(window).TransformBounds(new Rect(new Point(), page.RenderSize));
                    alignmentPointerWitnesses.Add(new {
                        Status = "ACTUAL_PUBLIC_RIGHT_BUTTON_COORDINATE_WITNESS_REQUIRES_REVIEW", Pid = Environment.ProcessId,
                        WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(), ObservedUtc = DateTimeOffset.UtcNow,
                        args.Timestamp, RoutedEvent = args.RoutedEvent.Name, ChangedButton = args.ChangedButton.ToString(),
                        ButtonState = args.ButtonState.ToString(), PageAutomationId = AutomationProperties.GetAutomationId(page),
                        PageType = page.GetType().FullName, PageBoundsClientDip = clientBounds, PageRenderSize = page.RenderSize,
                        PageLocalPoint = localPoint, ScreenPoint = screenPoint, PageLocalRoundTrip = roundTrip,
                        DisplayedNativePoint = nativePoint, DisplayGeometry = layout.Geometry, layout.Width, layout.Height,
                        DisplayMode = editor.DisplayMode.ToString(), editor.DisplayScale, editor.DisplayScrollX, editor.DisplayScrollY,
                        SelectedIdentity = selectedNow.DocumentIdentity, ExpectedRegistrationB = registrationB,
                        ActivePage = active.Id, active.SourcePageIndex, active.Crop, active.Transform,
                        FramePage = frame.Page, FrameRevision = frame.GraphRevision, GraphRevision = graph.Revision,
                        FrameMatchesCurrent = true, HandledBeforeObserver = handledBefore, HandledAfterObserver = args.Handled,
                        NoHandledMutation = handledBefore == args.Handled, PublicGettersOnly = true,
                        Scope = "Actual public event.GetPosition(page), PointToScreen/PointFromScreen and current DisplayLayout.ToDisplayedNative. No private canvas callback or source inverse invoked."
                    });
                }
                catch (Exception error) when (error is InvalidOperationException or ArgumentException)
                {
                    alignmentPointerWitnesses.Add(new { Status = "BLOCKED_PUBLIC_COORDINATE_GETTER", ErrorType = error.GetType().Name,
                        HandledBeforeObserver = handledBefore, HandledAfterObserver = args.Handled });
                }
            };
            alignmentPointerUnloaded = (_, _) => DetachAlignmentPointerWitness();
            page.AddHandler(UIElement.PreviewMouseRightButtonDownEvent, alignmentPointerHandler, handledEventsToo: true);
            page.Unloaded += alignmentPointerUnloaded;
        }
        private void DetachAlignmentPointerWitness()
        {
            if (alignmentPointerPage is { } page && alignmentPointerHandler is { } handler)
            {
                page.RemoveHandler(UIElement.PreviewMouseRightButtonDownEvent, handler);
                if (alignmentPointerUnloaded is { } unloaded) page.Unloaded -= unloaded;
            }
            alignmentPointerPage = null; alignmentPointerHandler = null; alignmentPointerUnloaded = null;
        }
        private async Task PrepareMultipleApplyProfileAsync(ImageOutputViewModel model, Window window, bool email, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (email || model.Mode != OutputTransport.Download || model.Items.Count != 2 || model.Selected != model.Items[0] ||
                model.Items[0].Editor is not { } firstEditor || model.Items[1].Editor is not { } secondEditor ||
                firstEditor.State?.Graph is not { } firstBefore || secondEditor.State?.Graph is not { } secondBefore ||
                firstBefore.Pages.Length != 3 || secondBefore.Pages.Length != 3 ||
                firstBefore.Pages.Concat(secondBefore.Pages).Any(page => !page.IsIncluded || page.Color != EditingColorMode.Preserve))
                throw new InvalidOperationException("MultipleApply requires the original two genuine three-page Preserve-color graphs and first row active.");
            var first = model.Items[0]; var second = model.Items[1]; Guid pageOne = firstBefore.Pages[0].Id;
            firstEditor.SetSelection([pageOne], pageOne);
            if (firstEditor.ActivePage?.Id != pageOne || firstEditor.SelectedPages.Count != 1 || !firstEditor.SelectedPages.Contains(pageOne) ||
                !firstEditor.ColorCommand.CanExecute(EditingColorMode.Grayscale))
                throw new InvalidOperationException("Public page1 selection/color command is unavailable for authored MultipleApply setup.");
            CaptureStage("MultipleApplyBeforeAuthoredPageOneColor");
            await firstEditor.ColorCommand.ExecuteAsync(EditingColorMode.Grayscale).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            first.Included = true; second.Included = false;
            await WaitForObservableEditorReadinessAsync(model, window, token);
            token.ThrowIfCancellationRequested();
            var firstAfter = firstEditor.State?.Graph; var secondAfter = secondEditor.State?.Graph;
            if (firstAfter is null || secondAfter is null || model.Selected != first || !first.Included || second.Included ||
                firstEditor.ActivePage?.Id != pageOne || firstEditor.SelectedPages.Count != 1 || !firstEditor.SelectedPages.Contains(pageOne) ||
                !firstAfter.Pages.Select(page => page.Id).SequenceEqual(firstBefore.Pages.Select(page => page.Id)) ||
                !secondAfter.Pages.Select(page => page.Id).SequenceEqual(secondBefore.Pages.Select(page => page.Id)) ||
                firstAfter.Pages[0].Color != EditingColorMode.Grayscale || firstAfter.Pages.Skip(1).Any(page => page.Color != EditingColorMode.Preserve) ||
                secondAfter.Pages.Any(page => page.Color != EditingColorMode.Preserve) || secondAfter.Revision != secondBefore.Revision ||
                firstEditor.ColorCommand.Error.Length != 0 || ports.DeniedCount != 0 || prepareCalls != 0 || sealCalls != 0 || saveCalls != 0 || PublishedCount != 0)
                throw new InvalidOperationException("Authored MultipleApply setup changed an unintended row/page or crossed the source-only boundary.");
            authoredApplyProfile = new
            {
                Scope = "Authored local graph setup before GUI acceptance; public page1 ColorCommand only. No Apply/publication executed by fixture.",
                PublicSetup = "firstEditor.SetSelection([page1.Id], page1.Id); ColorCommand.ExecuteAsync(Grayscale); first.Included=true; second.Included=false",
                PublicColorCommandCalls = 1, ActualTemplateRowIdentity = first.DocumentIdentity,
                CaptureTemplateControl = new { FirstCurrentPage = new { Id = firstEditor.ActivePage.Id, Color = firstEditor.ActivePage.Color.ToString(),
                    SourceCurrentPageNumber = firstEditor.CurrentPageNumber, SelectedPageIds = firstEditor.SelectedPages.ToArray() } },
                Before = new[] { EditedGraphFacts(first, firstBefore), EditedGraphFacts(second, secondBefore) },
                AfterAuthoredSetup = new[] { EditedGraphFacts(first, firstAfter), EditedGraphFacts(second, secondAfter) },
                FirstChecked = first.Included, SecondChecked = second.Included, StrongNativeReadinessRepeated = true,
                ExpectedSelectedImageColorOnlyIntent = "All3 included pages in checked first row; unchecked neighbor untouched",
                ExpectedAllImagesColorOnlyIntent = "All3 included pages in both real rows, including unchecked neighbor",
                BehaviorAcceptance = false
            };
            CaptureStage("MultipleApplyAfterAuthoredPageOneColor");
        }
        internal void RecordFailure(ImageOutputViewModel model, Exception failure, string phase, string?[]? cleanupFailures = null)
        {
            if (phase is not ("before-cleanup" or "after-cleanup")) throw new ArgumentException("Unknown fixture failure phase.");
            ObserveActualExportDirectory();
            string receipt = RequireOutputOwnedPath(Path.Combine(root, "failure-" + phase + ".json"));
            File.WriteAllText(receipt, JsonSerializer.Serialize(new { Status = "FAILED", ErrorType = failure.GetType().FullName, CleanupFailureTypes = cleanupFailures,
                ActualFixture = Facts(model), SuccessInferred = false }, new JsonSerializerOptions { WriteIndented = true }));
        }
        private void ObserveActualExportDirectory()
        {
            try
            {
                RequireOutputOwnedPath(Destination);
                if (!Directory.Exists(Destination)) { actualExportDirectoryObservation = new { Exists = false, InspectionCompleted = true, ObservedFiles = Array.Empty<object>() }; return; }
                var entries = Directory.EnumerateFileSystemEntries(Destination).Take(33).ToArray();
                if (entries.Length > 32) throw new IOException("Owned export inspection exceeded its fixed file budget.");
                var files = new List<object>();
                foreach (string entry in entries)
                {
                    string file = RequireOutputOwnedPath(entry);
                    var attributes = File.GetAttributes(file);
                    if ((attributes & FileAttributes.Directory) != 0) { files.Add(new { Name = Path.GetFileName(file), IsDirectory = true }); continue; }
                    var information = new FileInfo(file);
                    string? hash = null;
                    if (information.Length <= 16 * 1024 * 1024) { using var stream = File.OpenRead(file); hash = Convert.ToHexString(SHA256.HashData(stream)); }
                    files.Add(new { Name = Path.GetFileName(file), IsDirectory = false, information.Length, Sha256 = hash });
                }
                actualExportDirectoryObservation = new { Exists = true, InspectionCompleted = true, ObservedFiles = files.ToArray(), Utc = DateTimeOffset.UtcNow };
            }
            catch (Exception inspectionFailure) { actualExportDirectoryObservation = new { InspectionCompleted = false, ErrorType = inspectionFailure.GetType().FullName, NoEmptyDirectoryInference = true }; }
        }
        internal object Facts(ImageOutputViewModel model) => new
        {
            State = state, Root = root, Destination, SourceSha256 = ArchiveFixtureSha, WorkerManifestSha256 = OutputFixtureWorkerManifestSha,
            GeneratedPageCountSource = pageCountSource,
            AuthoredApplyProfile = authoredApplyProfile,
            AlignmentProfile = legacyAlignment ? "LegacyMultipleFitPage" : null,
            AuthoredLegacyAlignment = authoredLegacyAlignmentProfile,
            AlignmentPointerWitness = new { Profile = legacyAlignment ? "LegacyMultipleFitPage" : null,
                Attached = alignmentPointerPage is not null, ExtraRightButtonEvents = alignmentPointerExtraEvents,
                Observations = alignmentPointerWitnesses.ToArray(), BehavioralAcceptance = false },
            ActualAdmittedSourceSha256 = pageCountSource?.Sha256 ?? ArchiveFixtureSha, ExpectedAdmittedPageCount = pageCountSource?.PageCount ?? 3,
            WorkerConfiguredBackend = "Native", RealWorkspace = typeof(ImageOutputWorkspace).FullName, RealProvider = typeof(ProcessEditingArtifactProvider).FullName,
            SourceRegistrationCount = Registrations.Count, ActualRows = model.Items.Count, prepareCalls, sealCalls, saveCalls, PublishedCount,
            SaveMethodEntered = saveCalls > 0,
            PublicationAttempted = knownPrePublicationReviewRefusal ? false : PublishedCount > 0 ? true : (bool?)null,
            PublicationReceiptAvailable = publication is not null,
            PublicationOutcomeUnknown = saveCalls > 0 && !knownPrePublicationReviewRefusal && (publication is null || publication.Items.Any(item => item.Publication.Status == DiskOutputStatus.Unknown)),
            ActualSaveExceptionType = actualSaveExceptionType, ActualSaveSafeRefusal = actualSaveRefusal, KnownPrePublicationReviewRefusal = knownPrePublicationReviewRefusal,
            ActualExportDirectoryObservation = actualExportDirectoryObservation, ActualSourceShaBeforeInitialization = observedInputHash, ActualSourceShaAfterCleanup = observedInputAfterCleanupHash,
            ReadOnlyBoundaryStages = stages.ToArray(), ExplicitPostFailureProbes = postFailureProbes.ToArray(), BoundedOwnedPipelineLogs = diagnosticLogs.Snapshot(),
            ActualReopenedOutputs = reopenedOutputs.ToArray(),
            EditedOutputEvidence = new { Before = editedBefore, Rotated = editedRotated, ParentApplyCapture = editedApplyCapture,
                Applied = editedApplied, IndependentPixels = editedPixelVerification },
            ObservableEditorReadiness = observableEditorReadiness, ObservableEditorReadinessSatisfied = observableEditorReadinessSatisfied,
            ReadinessContract = "Notifications after Dispatcher.ContextIdle; real selected annotations and matching current native frame; all editor rows idle; no render/thumbnail error; no injected read/inspection or retry.",
            HistoricalInitialTransientRace = "The earlier failed case captured revision0 before viewport annotation hydration advanced to revision1 between Seal and Save. This QA readiness change establishes a stable baseline; it does not claim that rapid ordinary UI release was repaired.",
            ActualValidationStatus = model.Status, ReadyChecksPassed = ready, OwnersDisposed = disposed,
            ProductMetadataPreparationFailure = model.MetadataPreparationFailure?.ToString(),
            Rows = model.Items.Select(row => new { row.DocumentIdentity, row.DocumentCaption, row.Name, row.AttachmentCaption, row.Included,
                PageCount = row.Editor?.State?.Graph.Pages.Length, Revision = row.Editor?.State?.Graph.Revision, Availability = row.Editor?.State?.Availability.ToString(), row.PageMode, row.Pages,
                SourceCurrentPageNumber = row.Editor?.CurrentPageNumber, PageNumberText = row.Editor?.PageNumber, ActivePageId = row.Editor?.ActivePage?.Id,
                SelectedPageIds = row.Editor?.SelectedPages.ToArray(), SelectedPageCount = row.Editor?.SelectedPages.Count,
                ActiveSourcePageIndex = row.Editor?.ActivePage?.SourcePageIndex,
                CurrentRenderedPage = row.Editor?.CurrentRenderedPage?.Page, CurrentRenderedRevision = row.Editor?.CurrentRenderedPage?.GraphRevision,
                IsRendering = row.Editor?.IsRendering, IsLoadingThumbnails = row.Editor?.IsLoadingThumbnails,
                CurrentFrameMatchesActive = row.Editor?.ActivePage is { } active && row.Editor.CurrentRenderedPage is { } frame
                    && frame.Page == active.Id && frame.GraphRevision == row.Editor.State?.Graph.Revision }).ToArray(),
            SelectedIdentity = model.Selected?.DocumentIdentity,
            ActualGraphFacts = model.Items.Select(row => row.Editor?.State?.Graph is { } graph ? EditedGraphFacts(row, graph) : null).ToArray(),
            ActualPublication = publication,
            Scope = "Real native local file import/editor/Apply; real owned Disk publication ONLY in explicit OwnedExport/OwnedExportRapid/OwnedExportEdited. Rapid bypasses QA viewport/metadata readiness; Edited uses public rotate and parent Apply plus independent Windows WIC pixels. No archive/SQL/mail/rights/author success substitutes. This is not ordinary app composition or legacy parity acceptance."
        };
        public async ValueTask DisposeAsync()
        {
            DetachAlignmentPointerWitness();
            if (disposed) return;
            await actual.DisposeAsync();
            foreach (var registration in Registrations) registration.Dispose();
            await artifacts.DisposeAsync(); observedInputAfterCleanupHash = VerifyOutputFixtureInput(ArchiveFixtureInput); pageCountSource?.Verify(); logging.Dispose(); disposed = true; ports.Disposed = true;
        }
    }
    /// <summary>Bounded per-fixture structured diagnostics only; no rendered messages, exception text, paths or document values.</summary>
    private sealed class BoundedLocalFixtureLogs : ILoggerProvider
    {
        private readonly object gate = new();
        private readonly List<object> entries = [];
        private int dropped;
        private readonly AsyncLocal<ImmutableStack<IReadOnlyDictionary<string, object?>>> scopes = new();
        private static readonly HashSet<string> Keys = new(StringComparer.Ordinal)
        { "Action", "Outcome", "ElapsedMs", "Availability", "ExceptionType", "OperationId", "DraftId", "SourceId", "ArtifactId", "ImageId", "DocumentId", "GraphRevision", "Revision", "Count", "Pages", "Bytes", "FailureCode", "Terminal", "ArtifactWide" };
        private static IReadOnlyDictionary<string, object?> SafeFields(object? value)
        {
            var result = new Dictionary<string, object?>();
            if (value is not IEnumerable<KeyValuePair<string, object?>> fields) return result;
            foreach (var field in fields)
            {
                if (!Keys.Contains(field.Key)) continue;
                if (field.Value is string text) { if (text.Length <= 200 && !text.Contains('\0')) result[field.Key] = text; }
                else if (field.Value is null or bool or byte or short or int or long or uint or ulong or double or Guid || field.Value is Enum) result[field.Key] = field.Value;
            }
            return result;
        }
        public ILogger CreateLogger(string categoryName) => new LocalLogger(this, categoryName);
        public void Dispose() { }
        internal object Snapshot() { lock (gate) return new { Entries = entries.ToArray(), Dropped = dropped, MaximumEntries = 512, RenderedMessagesCaptured = false }; }
        private sealed class LocalLogger(BoundedLocalFixtureLogs owner, string category) : ILogger
        {
            public bool IsEnabled(LogLevel level) => level >= LogLevel.Debug && level != LogLevel.None;
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                var previous = owner.scopes.Value ?? ImmutableStack<IReadOnlyDictionary<string, object?>>.Empty;
                owner.scopes.Value = previous.Push(SafeFields(state)); return new LocalScope(() => owner.scopes.Value = previous);
            }
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(level)) return;
                var fields = SafeFields(state); var scope = owner.scopes.Value?.Reverse().ToArray() ?? [];
                lock (owner.gate)
                {
                    if (owner.entries.Count >= 512) { owner.dropped++; return; }
                    owner.entries.Add(new { Sequence = owner.entries.Count + 1, Utc = DateTimeOffset.UtcNow, Category = category, Level = level.ToString(), EventId = id.Id,
                        Fields = fields, Scopes = scope, ExceptionType = error?.GetType().FullName });
                }
            }
        }
        private sealed class LocalScope(Action close) : IDisposable { public void Dispose() => close(); }
    }
    private sealed class DeniedOutputPorts : IImageOutputWorkspace, IMailTransport, IDeliveryAttemptStore,
        IDocumentContentReader, IDocumentPropertyStore, IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector,
        IArchiveDownloadAuditWriter, IArchiveLocationProvider, IEditingAnnotationAuthorReader
    {
        private readonly object gate = new(); private readonly Dictionary<string, int> denied = [], ui = [];
        internal int Initializations, OwnerReleaseCalls, CancelledEmptyMailConfirmations;
        internal bool Disposed;
        internal int DeniedCount { get { lock (gate) return denied.Values.Sum(); } }
        internal object DeniedSnapshot() { lock (gate) return new Dictionary<string, int>(denied); }
        internal object UiSnapshot() { lock (gate) return new Dictionary<string, int>(ui); }
        internal void RecordUiAction(string id) { if (id.Length is 0 or > 200) return; lock (gate) { if (!ui.ContainsKey(id) && ui.Count >= 64) throw new InvalidOperationException("Bounded fixture action counter exceeded."); ui[id] = ui.GetValueOrDefault(id) + 1; } }
        internal Task<T> Denied<T>(string operation)
        { lock (gate) denied[operation] = denied.GetValueOrDefault(operation) + 1; return Task.FromException<T>(new InvalidOperationException("Initial output fixture denies " + operation + "; no real effect port exists.")); }
        public IReadOnlyList<ImageOutputWorkspaceItem> Items => [];
        public IReadOnlyList<string> Refusals => [];
        public Task AddArchiveAsync(DocumentReadContext origin, ImmutableArray<int> documents, int? selectedImage, OutputTransport mode, CancellationToken token) => Denied<bool>("ArchiveAdmission");
        public Task AddLocalAsync(EditingImportSelection source, string name, OutputLocalProvenance provenance, CancellationToken token) => Denied<bool>("LocalAdmission");
        public Task SealAsync(OutputSelection selection, CancellationToken token, bool confirmedWithoutAttachments = false) => Denied<bool>("Seal");
        public Task PrepareDestinationAsync(string directory, OutputSelection selection, DiskOutputCollisionIntent collision, CancellationToken token) => Denied<bool>("DestinationPreparation");
        public Task<DiskOutputBatchResult> SaveAsync(string directory, DiskOutputCollisionIntent collision, CancellationToken token) => Denied<DiskOutputBatchResult>("DownloadPublication");
        public ValueTask<OutputFactsReadResult> ReadFactsAsync(MailDraft draft, CancellationToken token) => new(Denied<OutputFactsReadResult>("MailFacts"));
        public ValueTask<IPreparedMail> PrepareAsync(MailPreparationRequest request, CancellationToken token) => new(Denied<IPreparedMail>("MailPreparation"));
        public ValueTask<DeliveryReceipt> SendAsync(IPreparedMail preparation, CancellationToken token) => new(Denied<DeliveryReceipt>("MailSend"));
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => new(Denied<DeliveryReceipt>("MailReconcile"));
        public ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token) => new(Denied<DeliveryAttempt?>("DeliveryJournalRead"));
        public ValueTask<bool> CreateAsync(DeliveryAttempt attempt, CancellationToken token) => new(Denied<bool>("DeliveryJournalCreate"));
        public ValueTask<bool> ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token) => new(Denied<bool>("DeliveryJournalReplace"));
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
        Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) => Denied<DocumentContentSnapshot?>("ArchiveContent");
        Task<DocumentImagePage?> IDocumentContentReader.ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token) => Denied<DocumentImagePage?>("ArchivePage");
        Task<DocumentPropertySnapshot?> IDocumentPropertyStore.ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) => Denied<DocumentPropertySnapshot?>("ArchiveProperties");
        Task<DocumentPropertyFacts?> IDocumentPropertyStore.ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) => Denied<DocumentPropertyFacts?>("ArchivePropertyFacts");
        Task<DocumentPropertyWrite> IDocumentPropertyStore.SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => Denied<DocumentPropertyWrite>("ArchivePropertyWrite");
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? documentId, CancellationToken token) => Denied<DocumentReleaseReadResult<DocumentReleaseRightsObservation>>("ReleaseRights");
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string rawReason, CancellationToken token) => Denied<DocumentReleaseReadResult<DocumentReleaseProjectedReason>>("ReleaseReasonSql");
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token) => Denied<DocumentReleaseAuditResult>("ArchiveAuditWrite");
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => Denied<IReadOnlyList<ArchiveImageLocation>?>("ArchiveLocation");
        public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Denied<EditingAnnotationAuthor?>("AuthenticatedAnnotationAuthor");
    }
}
