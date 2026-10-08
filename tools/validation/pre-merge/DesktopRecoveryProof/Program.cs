using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.DesktopRecovery.Proof;

/// <summary>Finite regression of the actual desktop wrapper/factory/window, with an explicitly private
/// original B13 admission/cleanup fault. The original journal and delivery store are real durable adapters.</summary>
internal static class Program
{
    private static readonly List<object> evidence = [];
    private static string root = "";
    private static bool failed;
    private static readonly TimeSpan limit = TimeSpan.FromSeconds(35);
    private static readonly Type desktopType = typeof(AcquisitionFeatureFactory).Assembly.GetType("DocView.Presentation.Wpf.DemoIncomingDesktop")!;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3 || Console.ReadLine() != "RUN") return 2;
        root = Path.GetFullPath(args[0]);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            int exit = 0;
            try
            {
                Directory.CreateDirectory(root);
                Step(args[2]);
                await RunAsync(args[2], Path.GetFullPath(args[1]));
                // Production workflow deliberately converts dependency exceptions to Unknown.
                // A fixture assertion caught by that boundary must still fail this independent proof.
                if (failed) throw new InvalidDataException("A fixture assertion failed inside the workflow.");
                Record(new { Success = true, Mode = args[2], Evidence = evidence });
            }
            catch (Exception error)
            {
                exit = 1;
                Record(new { Success = false, FailureType = error.GetType().Name, Evidence = evidence });
            }
            app.Shutdown(exit);
        };
        return app.Run();
    }

    private static async Task RunAsync(string mode, string worker)
    {
        var parent = new Window { Title = "Private desktop recovery proof" };
        parent.Show();
        var desktop = Activator.CreateInstance(desktopType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [parent, NullLoggerFactory.Instance], null)!;
        var source = (IIncomingFileSource)desktop;
        var save = (IAcquisitionSaveConsumer)desktop;
        var store = (IDeliveryAttemptStore)desktop;
        string authority = save.RecoveryAuthority!;
        Check("AuthorityBeforeLazyInitialization", authority == $"b13:{(int)DocumentSaveBackend.SimulatorArchive}:1" && Field(desktop, "opening") is null);
        string statePath = Path.Combine(Environment.GetEnvironmentVariable("DOCVIEW_R08_WIRING_SHARED")!, "original.json");
        AcquisitionRequest? reopened = null;
        if (mode == "reopen")
        {
            var identity = JsonSerializer.Deserialize<Identity>(File.ReadAllText(statePath))!;
            var scope = PersistentDemoIncomingScope.Open();
            var original = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance,
                Path.Combine(Path.GetTempPath(), "docview-save-journal-" + scope.Scope.ToString("N")));
            var entry = (await original.ReadAsync(identity.IntentId, default))!;
            reopened = ProtectedAcquisitionCapture.Recover(entry);
            // Workflow reads authority while the real wrapper has not started initialization.
            await using var delivery = new DeliveryCoordinator(store);
            var receipt = await new AcquisitionWorkflow(source, save, delivery).ReconcileAsync(reopened, default).WaitAsync(limit);
            Check("ColdDurableVerifiedAttemptReopen", receipt.State == DeliveryState.NotStarted && receipt.Issue != DeliveryIssue.CleanupFailed);
            Check("OriginalJournalStillAbortedAndClean", entry.Phase == DocumentSavePhase.Aborted && !entry.CleanupPending && entry.AcquisitionFingerprint == DocumentSaveAcquisitionCorrelation.Fingerprint(reopened));
        }
        else await source.FindAsync("synthetic.pdf", default).AsTask().WaitAsync(limit);

        Check("AuthorityAfterLazyInitialization", authority == save.RecoveryAuthority && authority == ((IAcquisitionSaveConsumer)Field(desktop, "consumer")!).RecoveryAuthority);
        var runtime = (StandDocumentSaveRuntime)Field(desktop, "runtime")!;
        var journal = (ProcessDocumentSaveJournal)Field(desktop, "journal")!;
        var ports = new FaultPorts(journal);
        await using var originalSaves = ports.Coordinator();
        // Narrow fixture seam: replace only the existing concrete consumer's borrowed B13 ports/review.
        // The production desktop constructor, EnsureAsync, source, attempt store, factory and window remain actual.
        // This simulates approved requisites and a reply lost after a confirmed pre-dispatch abort, not native SQL.
        var consumer = new SingleFileAcquisitionSaveConsumer(runtime.Artifacts, originalSaves, 1, DocumentSaveBackend.SimulatorArchive,
            async (capture, held, token) =>
            {
                ports.Reviews++;
                // A second explicit action is a different capture; cancelling its review must not replay B13.
                if (ports.Reviews > 1) { ports.FreshReviews++; return null; }
                var request = new DocumentSaveRequest(capture.IntentId, 1, runtime.Context, null, held,
                    new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
                        new(new(1, "", "", null, false, ""), false, true, [1])),
                    new(EditingOutputFormat.Pdf, [], []), [], null, [])
                {
                    AcquisitionFingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(capture),
                    AcquisitionRecoveryEnvelope = ProtectedAcquisitionCapture.Protect(capture)
                };
                var aborted = await originalSaves.SubmitAsync(request, token);
                evidence.Add(new { OriginalSubmit = new { Phase = aborted.Phase.ToString(), Outcome = aborted.Outcome.ToString(), aborted.CleanupRequired } });
                Check("OriginalB13ConfirmedAbortBeforeLostReply", aborted.Phase == DocumentSavePhase.Aborted &&
                    aborted.Outcome is DocumentSaveOutcome.Rejected or DocumentSaveOutcome.NotStarted && aborted.CleanupRequired);
                throw new IOException("Private confirmed-abort reply-loss fixture.");
            });
        SetField(desktop, "consumer", consumer);
        var window = (IncomingFilesWindow)desktopType.GetMethod("CreateWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(desktop, null)!;
        var model = (AcquisitionViewModel)window.DataContext;
        int closed = 0;
        window.Closed += (_, _) => closed++;
        window.Show();
        await UntilAsync(() => model.Page is not null && !model.IsBusy);
        if (mode == "initial")
        {
            Check("ActualDirectoryFixtureListed", model.Page!.Items.Length == 1);
            model.Selected = model.Page.Items;
            Step("actual wrapper import loses confirmed abort reply");
            await model.ImportAsync().WaitAsync(limit);
            var capture = model.CapturedImport!;
            Snapshot("UnknownAfterAbortReplyLoss", model, window);
            Check("UnknownBlocksNewAndRepeatedImport", model.ImportReceipt?.State == DeliveryState.Unknown && !model.CanBeginNewImport && !model.CanImport && model.CanReconcileImport);
            for (int i = 0; i < 2; i++)
            {
                Step("explicit original cleanup refusal " + i);
                await ClickAsync(window, model, "B17.Reconcile");
                Snapshot("VerifiedNotStartedCleanupDebt" + i, model, window);
                Check("CleanupDebtBlocksNewIntent" + i, model.ImportReceipt is { State: DeliveryState.NotStarted, Issue: DeliveryIssue.CleanupFailed } && !model.CanBeginNewImport && model.CanReconcileImport);
            }
            await NegativeAsync(capture, source, save, store);
            ports.FailRelease = false;
            Step("explicit original cleanup success");
            await ClickAsync(window, model, "B17.Reconcile");
            Snapshot("VerifiedNotStartedClean", model, window);
            Check("CleanResultAdmitsOnlyExplicitNewIntent", model.ImportReceipt is { State: DeliveryState.NotStarted } clean && clean.Issue != DeliveryIssue.CleanupFailed && model.CanBeginNewImport && !model.CanImport && !model.CanReconcileImport);
            var entry = (await journal.ReadAsync(capture.IntentId, default))!;
            var attempt = (await store.ReadAsync(capture.IntentId, default))!;
            Check("SameOriginalDurableProofAndCleanup", entry.Phase == DocumentSavePhase.Aborted && !entry.CleanupPending && attempt.VerifiedNotStarted && attempt.TerminalAuthority == authority && entry.AcquisitionFingerprint == attempt.Fingerprint);
            evidence.Add(new
            {
                OriginalJournal = new
                {
                    entry.OperationId,
                    entry.Revision,
                    Phase = entry.Phase.ToString(),
                    entry.ActorId,
                    Backend = entry.Backend.ToString(),
                    entry.CleanupPending,
                    entry.AcquisitionFingerprint
                },
                OriginalAttempt = new
                {
                    attempt.IntentId,
                    attempt.Fingerprint,
                    attempt.Dispatched,
                    attempt.VerifiedNotStarted,
                    attempt.TerminalAuthority,
                    State = attempt.Receipt?.State.ToString(),
                    Issue = attempt.Receipt?.Issue.ToString()
                }
            });
            Check("NoOriginalSideEffectReplay", ports.Reviews == 1 && ports.Preparations == 1 && ports.Dispatches == 0 && ports.Admissions == 2);
            await using var oldDelivery = new DeliveryCoordinator(store);
            var repeated = await new AcquisitionWorkflow(source, save, oldDelivery).ImportAsync(capture, default).WaitAsync(limit);
            Check("OldIntentCannotRepeatImport", repeated.State == DeliveryState.NotStarted && ports.Reviews == 1 && ports.Preparations == 1 && ports.Dispatches == 0);
            File.WriteAllText(statePath, JsonSerializer.Serialize(new Identity(capture.IntentId)));
            await ClickAsync(window, model, "B17.NewImport");
            Check("ExplicitNewIntentResetsCapture", model.CapturedImport is null && model.ImportReceipt is null);
            await ClickAsync(window, model, "B17.Import");
            Check("ExplicitFreshImportGetsDifferentIntentWithoutOldReplay", model.CapturedImport is { } freshCapture &&
                freshCapture.IntentId != capture.IntentId && ports.Reviews == 2 && ports.FreshReviews == 1 && ports.Preparations == 1 && ports.Admissions == 2 && ports.Dispatches == 0);
        }
        else
        {
            SetField(model, "<CapturedImport>k__BackingField", reopened);
            SetField(model, "<ImportReceipt>k__BackingField", new DeliveryReceipt(reopened!.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
            model.Selected = [];
            Snapshot("ReopenedOriginalUnknownView", model, window);
            await ClickAsync(window, model, "B17.Reconcile");
            Snapshot("ReopenedCleanNotStartedView", model, window);
            Check("ReopenedViewAdmitsExplicitNewIntent", model.CanBeginNewImport && !model.CanImport && !model.CanReconcileImport);
            Check("ReopenDoesNotImportPrepareOrDispatch", ports.Reviews == 0 && ports.Preparations == 0 && ports.Dispatches == 0 && ports.Admissions == 0);
        }
        Step("normal owned incoming and runtime close");
        window.Close();
        await UntilAsync(() => closed == 1);
        await originalSaves.DisposeAsync();
        Check("ActualIncomingNormalClose", closed == 1);
        Check("NoPrivateEditingFilesAfterDrain", !Directory.Exists(Path.Combine(Path.GetTempPath(), "docview-editing-" + PersistentDemoIncomingScope.Open().Scope.ToString("N"))) ||
            Directory.GetFiles(Path.Combine(Path.GetTempPath(), "docview-editing-" + PersistentDemoIncomingScope.Open().Scope.ToString("N")), "*", SearchOption.AllDirectories).Length == 0);
        parent.Close();
        evidence.Add(new
        {
            Fixture = "Original B13 admission second-check refusal; cleanup refusal; approved capture and lost abort reply supplied through test reflection seam",
            ActualWrapper = desktopType.FullName,
            ActualFactory = typeof(AcquisitionFeatureFactory).FullName,
            ports.Reviews,
            ports.FreshReviews,
            ports.Preparations,
            ports.Dispatches,
            ports.Releases,
            ports.Admissions,
            Closed = closed,
            FullPageCache = false,
            SqlWrites = 0
        });
    }

    private static async Task NegativeAsync(AcquisitionRequest original, IIncomingFileSource source, IAcquisitionSaveConsumer save, IDeliveryAttemptStore store)
    {
        await using var delivery = new DeliveryCoordinator(store);
        var workflow = new AcquisitionWorkflow(source, save, delivery);
        foreach (var pair in new[]
        {
            ("WrongActor", original with { ActorId = 2 }),
            ("WrongCapture", original with { Files = [original.Files[0] with { Length = original.Files[0].Length + 1 }] }),
            ("MissingOriginal", original with { IntentId = Guid.NewGuid() })
        })
        {
            var result = await workflow.ReconcileAsync(pair.Item2, default).WaitAsync(limit);
            Check(pair.Item1 + "RemainsUnknown", result.State == DeliveryState.Unknown);
            var producer = await save.ReconcileWithEvidenceAsync(pair.Item2, default).AsTask().WaitAsync(limit);
            Check(pair.Item1 + "HasNoTerminalEvidence", producer.TerminalEvidence is null);
        }
        var malformed = await workflow.ReconcileAsync(original with { Files = [] }, default);
        Check("MalformedCaptureRemainsUnknown", malformed.State == DeliveryState.Unknown);
        var generic = await delivery.ReconcileAsync(original.IntentId, token => save.ReconcileAsync(original, token), default).WaitAsync(limit);
        Check("GenericUnprovenNotStartedRemainsUnknown", generic.State == DeliveryState.Unknown);
        var acceptedCapture = original with { IntentId = Guid.NewGuid() };
        await store.CreateAsync(new(acceptedCapture.IntentId, DocumentSaveAcquisitionCorrelation.Fingerprint(acceptedCapture), true,
            new(acceptedCapture.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "private-accepted")), default);
        var accepted = await workflow.ReconcileAsync(acceptedCapture, default);
        Check("ExistingAcceptedReceiptPreserved", accepted.State == DeliveryState.Accepted);
    }

    private static void Snapshot(string name, AcquisitionViewModel model, Window window)
    {
        bool import = FindButton(window, "B17.Import").IsEnabled, reconcile = FindButton(window, "B17.Reconcile").IsEnabled, fresh = FindButton(window, "B17.NewImport").IsEnabled;
        Check(name + "ActualButtonsMatchModel", import == model.CanImport && reconcile == model.CanReconcileImport && fresh == model.CanBeginNewImport);
        evidence.Add(new { Scenario = name, State = model.ImportReceipt?.State.ToString(), Issue = model.ImportReceipt?.Issue.ToString(), ImportEnabled = import, ReconcileEnabled = reconcile, NewImportEnabled = fresh });
    }

    private static async Task ClickAsync(Window window, AcquisitionViewModel model, string id)
    {
        var button = FindButton(window, id);
        Check("EnabledActualButton-" + id, button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await UntilAsync(() => !model.IsBusy);
    }
    private static Button FindButton(DependencyObject node, string id)
    {
        if (node is Button button && AutomationProperties.GetAutomationId(button) == id) return button;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            try { return FindButton(VisualTreeHelper.GetChild(node, i), id); }
            catch (KeyNotFoundException) { }
        }
        throw new KeyNotFoundException();
    }
    private static async Task UntilAsync(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done()) { if (watch.Elapsed > limit) throw new TimeoutException(); await Task.Delay(20); }
    }
    private static object? Field(object owner, string name) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner);
    private static void SetField(object owner, string name, object? value) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner, value);
    private static void Check(string name, bool pass)
    { evidence.Add(new { Check = name, Pass = pass }); failed |= !pass; if (!pass) throw new InvalidDataException(name); }
    private static void Step(string action) => File.WriteAllText(Path.Combine(root, "state.json"), JsonSerializer.Serialize(new { Version = Stopwatch.GetTimestamp(), LastAction = action, ExpectedState = action }));
    private static void Record(object value) => File.WriteAllText(Path.Combine(root, "result.json"), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    private sealed record Identity(Guid IntentId);

    /// <summary>Private deterministic B13 ports; the production journal still enforces actual revisions/transitions.
    /// No native DB/server capability or fabricated terminal proof is supplied.</summary>
    private sealed class FaultPorts(IDocumentSaveJournal journal) : IDocumentSaveAdmission, IDocumentSavePreparation,
        IDocumentSaveStaging, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        internal bool FailRelease = true;
        internal int Reviews, FreshReviews, Admissions, Preparations, Dispatches, Releases;
        internal DocumentSaveCoordinator Coordinator() => new(this, this, this, journal, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Admissions++; return Task.FromResult(new DocumentSaveAdmission(Admissions > 1 ? DocumentSaveIssue.Denied : DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.SimulatorArchive)); }
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token)
        { Preparations++; return Task.FromResult(new DocumentSaveArtifact(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64))); }
        public Task<DocumentSaveStage> StageAsync(Guid id, int archive, DocumentSaveArtifact artifact, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archive, artifact));
        public Task ReleaseAsync(Guid id, CancellationToken token)
        { Releases++; if (FailRelease) throw new IOException("Private original cleanup refusal."); return Task.CompletedTask; }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatches++; throw new InvalidOperationException("Pre-dispatch abort must not enter the server."); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) => throw new InvalidOperationException("Aborted journal does not probe content.");
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe probe, CancellationToken token) => throw new InvalidOperationException();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new InvalidOperationException();
    }
}
