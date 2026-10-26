using System.Collections.Immutable;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static OutputInitialFixture CreateOutputInitialFixture(string mode)
    {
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
        return new(window, model, ports, email);
    }
    private sealed record OutputInitialFixture(ImageOutputWindow Window, ImageOutputViewModel Model, DeniedOutputPorts Ports, bool Email)
    {
        internal async Task WaitReadyAsync()
        {
            var watch = Stopwatch.StartNew();
            while (Ports.Initializations != 1 || Model.IsBusy)
            { if (watch.Elapsed > TimeSpan.FromSeconds(10) || !Window.IsVisible) throw new InvalidOperationException("Output initial state did not stabilize."); await Task.Delay(20); }
            if (Model.Items.Count != 0 || Model.Selected is not null || Model.IsSealed || Ports.DeniedCount != 0 ||
                Model.Mode != (Email ? OutputTransport.Email : OutputTransport.Download) || Model.Directory.Length != 0 || Model.Reason.Length != 0 ||
                Email && (Model.Mail is null || Model.Mail.To.Length != 0 || Model.Mail.Subject.Length != 0 || !Model.Mail.InlineResources.IsEmpty))
                throw new InvalidOperationException("Only the genuinely empty initial output composition is permitted.");
        }
        internal object Facts() => new
        {
            SharedActualWindowClass = typeof(ImageOutputWindow).FullName, Transport = Model.Mode.ToString(), EmptyItems = Model.Items.Count == 0,
            SelectedImageAbsent = Model.Selected is null, Model.IsBusy, Model.IsSealed, Model.CanEdit, Model.AllowLocalFiles, Model.OverwriteFiles,
            DirectoryEmpty = Model.Directory.Length == 0, ReasonEmpty = Model.Reason.Length == 0, Email,
            SenderAddress = Model.Mail?.Sender.Address, SenderAuthority = Email ? "Synthetic fixture only; no actual mailbox authorization" : null,
            SenderCount = Model.Mail?.Senders.Length, RecipientsEmpty = Model.Mail is null || Model.Mail.To.Length == 0,
            SubjectEmpty = Model.Mail is null || Model.Mail.Subject.Length == 0, BodyCharacterCount = Model.Mail?.HtmlBody.Length,
            InlineResourceCount = Model.Mail?.InlineResources.Length, Ports.Initializations, Ports.Disposed, Ports.OwnerReleaseCalls,
            Ports.CancelledEmptyMailConfirmations, ForbiddenOperations = Ports.DeniedSnapshot(), ForbiddenOperationCount = Ports.DeniedCount,
            UiActionClicks = Ports.UiSnapshot(), RealEwsCreated = false, RealMailboxConfigurationLoaded = false,
            DocumentChooser = "Not supplied: actual view returns without invoking a chooser", FileRegistration = "Not supplied: actual view returns before opening an OS picker",
            RecipientChooser = "Not supplied: actual view returns without a chooser", EmptyMailConfirmation = "Explicit cancel-only fixture callback",
            SqlCalls = 0, ActualMailSends = 0, ActualDownloads = 0, ActualPersistenceWrites = 0,
            LegacyBaseline = false, NormalApplicationComposition = false, BehaviorAcceptance = false, PopulatedEditorAcceptance = false
        };
    }
    private sealed class DeniedOutputPorts : IImageOutputWorkspace, IMailTransport, IDeliveryAttemptStore
    {
        private readonly object gate = new(); private readonly Dictionary<string, int> denied = [], ui = [];
        internal int Initializations, OwnerReleaseCalls, CancelledEmptyMailConfirmations;
        internal bool Disposed;
        internal int DeniedCount { get { lock (gate) return denied.Values.Sum(); } }
        internal object DeniedSnapshot() { lock (gate) return new Dictionary<string, int>(denied); }
        internal object UiSnapshot() { lock (gate) return new Dictionary<string, int>(ui); }
        internal void RecordUiAction(string id) { if (id.Length is 0 or > 200) return; lock (gate) { if (!ui.ContainsKey(id) && ui.Count >= 64) throw new InvalidOperationException("Bounded fixture action counter exceeded."); ui[id] = ui.GetValueOrDefault(id) + 1; } }
        private Task<T> Denied<T>(string operation)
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
    }
}
