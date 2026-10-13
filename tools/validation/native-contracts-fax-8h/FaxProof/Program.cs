using System.Data;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static readonly List<string> checks = [];
    private static readonly Database database = new();
    private static int effects;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--local-person-readonly", var evidence]) return ReadLocalPersonRoleAsync(evidence).GetAwaiter().GetResult();
        if (args.Length is < 1 or > 2) return 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(args[0]); exit = 0; }
            catch (Exception error) { failure = error.ToString(); Console.Error.WriteLine(error); }
            finally
            {
                try { foreach (Window window in app.Windows.Cast<Window>().Reverse().ToArray()) window.Close(); await WaitAsync(() => app.Windows.Count == 0); }
                catch (Exception error) { exit = 1; failure ??= error.ToString(); }
                File.WriteAllText(Path.Combine(args[0], "fax-recipient.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0, Scope = "ActualRecipientAndFaxHwndExistingFactoryDeliveryWorkflowSqlRecordingProviderSyntheticContactsControlledSenderAndPrivateJournalNoExternalDispatch",
                    Checks = checks, Failure = failure, SqlReadCalls = database.Reads, ControlledEffects = effects,
                    ExternalSend = 0, DatabaseWrites = 0, PhysicalPrint = 0, RemainingOwnWindows = app.Windows.Count,
                    WpfSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(FaxWindow).Assembly.Location))),
                    CoreSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(FaxViewModel).Assembly.Location)))
                }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private static async Task<int> ReadLocalPersonRoleAsync(string evidence)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        int count = 0; string? failure = null; int exit = 1;
        try
        {
            var inventory = new SqlDatabaseExecutor("Server=localhost;Database=Инвентаризация;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.B.Recipient.ReadOnly", NullLogger<SqlDatabaseExecutor>.Instance, 10, databaseKey: "DS_user");
            var actors = await inventory.QueryAsync<int>("Fax.Proof.Actor", """
                SELECT TOP (2) КодСотрудника
                FROM dbo.Сотрудники
                WHERE SID = SUSER_SID ();
                """, null, deadline.Token);
            if (actors.Count != 1) throw new InvalidDataException("Local stand has no unique current SID mapping.");
            var persons = new SqlDatabaseExecutor("Server=localhost;Database=Справочники;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.B.Recipient.ReadOnly", NullLogger<SqlDatabaseExecutor>.Instance, 10, databaseKey: "DS_person");
            var reader = new SqlFaxRecipientReader(persons);
            var page = await reader.SearchAsync(new(actors[0], null, "DocView"), deadline.Token); count = page.Items.Length;
            _ = await reader.ReadAsync(actors[0], int.MaxValue, deadline.Token, int.MaxValue); // Nonexistent synthetic ID, no real directory values exported.
            exit = 0;
        }
        catch (Exception error) { failure = error.GetType().Name; }
        Directory.CreateDirectory(evidence);
        File.WriteAllText(Path.Combine(evidence, "local-person-readonly.json"), JsonSerializer.Serialize(new
        { Success = exit == 0, Scope = "ActualLocalStandCurrentAdminSidPersonProviderPrefixReadNoOrdinaryOperatorOrDomainAcceptance", Rows = count, FailureType = failure,
            DatabaseWrites = 0, ExternalSend = 0, PhysicalPrint = 0 }, new JsonSerializerOptions { WriteIndented = true }));
        return exit;
    }
    private static async Task RunAsync(string evidence)
    {
        var owner = new Window { Title = "DocView B owned fax fixture", Width = 300, Height = 200 }; owner.Show();
        var row = new FaxSummary(1, 1, FaxDirection.Incoming, 0, false, false, false, DateTimeOffset.UnixEpoch,
            "Synthetic fax", "synthetic.tif", "Synthetic sender", "Synthetic recipient", Guid.NewGuid(), new(true, true, true, true, true));
        var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var source = new SimulatedFaxWorkspace(7, [row], endpoint) { FileAvailable = true };
        var sender = new Sender(source);
        var recipients = new FaxRecipientService(new SqlFaxRecipientReader(database));
        var native = typeof(FaxWindow).Assembly.GetType("DocView.Presentation.Wpf.NativeFaxDesktop", true)!;
        var entry = native.GetMethod("CreateAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        Check(entry.GetParameters().Where(p => p.Name is "recipients" or "sendPorts" or "language").All(p => p.HasDefaultValue && p.DefaultValue is null), "NativeDesktopAdditivePortsKeepBaselineDefaults");
        var sendRightsType = native.GetNestedType("SendRights", BindingFlags.NonPublic)!;
        var baseRights = new Rights(new(true, true, true, true, false));
        var sendRights = new Rights(new(true, false, false, false, true));
        var composite = (IFaxOperatorRights)Activator.CreateInstance(sendRightsType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [baseRights, sendRights, NullLogger.Instance], null)!;
        var read = await composite.ReadAsync(7, 1, FaxDirection.Incoming, default);
        Check(read.Send && read.Save && read.MailResend && read.EditIncoming, "NativeSendAuthorityDoesNotReplaceSaveMailProperties");
        sendRights.Fail = true;
        read = await composite.ReadAsync(7, 1, FaxDirection.Incoming, default);
        Check(!read.Send && read.Save && read.MailResend, "MissingNativeSendDependencyDoesNotDisableOtherCapabilities");
        string journal = Path.Combine(evidence, "private-journal"); Directory.CreateDirectory(journal);
        var window = FaxFeatureFactory.Create(owner, new(7, 1, FaxDirection.Incoming, false), new FileDeliveryAttemptStore(journal),
            source, source, source, sender, recipients: recipients, language: "en");
        window.Show(); var model = (FaxViewModel)window.DataContext;
        await WaitAsync(() => model.Page is not null && !model.IsBusy);
        var rows = Find<DataGrid>(window, "B18.Rows"); rows.SelectedItem = model.Page!.Items[0];
        Check(new WindowInteropHelper(window).Handle != 0 && model.CanChooseRecipient, "ActualFaxHwndAndRecipientCapability");
        Click(window, "B18.Recipient.Choose");
        var chooser = await ChooserAsync(); Check(new WindowInteropHelper(chooser).Handle != 0 && chooser.Owner == window, "ActualOwnedRecipientHwnd");
        CheckChooserLiterals(chooser, "English", "Fax recipient", "Search", "Back", "Next", "Confirm number", "Cancel",
            "Person", "Fax number", "Note", "Enter a name or number (at least two characters).");
        Check(!Find<Button>(chooser, "B18.Recipient.Confirm").IsEnabled, "HighlightOrEmptySearchCannotConfirm");
        Click(chooser, "B18.Recipient.Cancel"); await WaitAsync(() => !model.IsBusy);
        Check(model.DirectoryRecipient is null && endpoint.Effects == 0 && sender.Request is null, "ChoiceCancellationHasZeroSendEffects");
        Click(window, "B18.Recipient.Choose"); chooser = await ChooserAsync();
        var input = Find<TextBox>(chooser, "B18.Recipient.Prefix"); input.Text = "Си";
        var keyboard = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(input), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
        input.RaiseEvent(keyboard);
        Check(keyboard.Handled && Find<Button>(chooser, "B18.Recipient.Confirm").IsDefault && Find<Button>(chooser, "B18.Recipient.Cancel").IsCancel,
            "ActualRoutedEnterSearchAndDefaultConfirmationEscapeCancel");
        var choices = Find<DataGrid>(chooser, "B18.Recipient.Rows"); await WaitAsync(() => choices.Items.Count == 1);
        Check(database.Reads > 0 && database.Sql.All(sql => sql.Contains("dbo.vwКонтактыЛица") && !sql.Contains("UPDATE")), "ActualSqlProviderUsesPersonDirectoryReadContract");
        choices.SelectedItem = choices.Items[0];
        Check(Find<Button>(chooser, "B18.Recipient.Confirm").Content?.ToString() == "Confirm number", "ActualEnglishConfirmMatchesLiteral");
        Check(Find<TextBlock>(chooser, "B18.Recipient.Status").Text == "Select a contact and confirm its number.", "ActualEnglishSearchStatusMatchesLiteral");
        Click(chooser, "B18.Recipient.Confirm"); await WaitAsync(() => !model.IsBusy && model.DirectoryRecipient is not null);
        Check(model.CanSubmitSend && model.FaxNumber == "+3725550123", "ExplicitDirectoryCaptureEnablesConfiguredSendOnly");
        Click(window, "B18.Send"); await WaitAsync(() => !model.IsBusy && model.SendReceipt is not null);
        Check(model.SendReceipt!.State == DeliveryState.Unknown && endpoint.Effects == 1 && source.Held == 0, "UnknownResponseRetainsFenceAndReleasesSource");
        Check(sender.Request!.DirectoryRecipient?.Contact.ContactId == 21 && sender.Request.ActorId == 7 && sender.Request.FaxId == 1,
            "ControlledSenderReceivesExactContactActorFaxAndDialCapture");
        Click(window, "B18.Send"); await Task.Delay(30); Check(endpoint.Effects == 1 && !model.CanSubmitSend, "RepeatedSendCannotRedial");
        window.Close(); await WaitAsync(() => !window.IsVisible);
        effects = endpoint.Effects;

        var vm = new FaxRecipientViewModel(recipients, 7, "et"); var estonian = new FaxRecipientWindow(vm, "et") { Owner = owner }; estonian.Show();
        CheckChooserLiterals(estonian, "Estonian", "Faksi saaja", "Otsi", "Tagasi", "Edasi", "Kinnita number", "Tühista",
            "Isik", "Faksi number", "Märkus", "Sisesta nimi või number (vähemalt kaks märki).");
        Find<TextBox>(estonian, "B18.Recipient.Prefix").Text = "Си"; Click(estonian, "B18.Recipient.Search");
        await WaitAsync(() => Find<DataGrid>(estonian, "B18.Recipient.Rows").Items.Count == 1);
        Check(Find<TextBlock>(estonian, "B18.Recipient.Status").Text == "Vali kontakt ja kinnita number.", "ActualEstonianSearchStatusMatchesLiteral");
        estonian.Close(); await estonian.Completion;

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<FaxRecipientPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new Pending(entered, release); var pendingVm = new FaxRecipientViewModel(new(pending), 7);
        var draining = new FaxRecipientWindow(pendingVm) { Owner = owner }; draining.Show();
        Find<TextBox>(draining, "B18.Recipient.Prefix").Text = "wait"; Click(draining, "B18.Recipient.Search"); await entered.Task;
        draining.Close(); Check(!draining.Completion.IsCompleted, "ActualCloseWaitsForCancellationIgnoringRead");
        release.SetResult(new([], false)); await draining.Completion;
        Check(pendingVm.Page is null && pendingVm.Result is null, "LateReadCannotPublishAfterOwnedClose");
        owner.Close(); await WaitAsync(() => System.Windows.Application.Current.Windows.Count == 0);
    }
    private static async Task<FaxRecipientWindow> ChooserAsync()
    {
        await WaitAsync(() => System.Windows.Application.Current.Windows.OfType<FaxRecipientWindow>().Any(window => window.IsLoaded));
        return System.Windows.Application.Current.Windows.OfType<FaxRecipientWindow>().Single();
    }
    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement
    {
        if (root is T element && AutomationProperties.GetAutomationId(element) == id) return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { try { return Find<T>(VisualTreeHelper.GetChild(root, i), id); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(id);
    }
    private static void Click(Window window, string id) => Find<Button>(window, id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Check(bool condition, string name) { if (!condition) throw new InvalidDataException(name); checks.Add(name); }
    private static async Task WaitAsync(Func<bool> ready)
    { for (int i = 0; i < 500; i++) { if (ready()) return; await Task.Delay(10); } throw new TimeoutException("Owned fixture did not reach expected state."); }
    private sealed class Database : IDatabaseExecutor
    {
        internal int Reads; internal List<string> Sql = [];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Reads++; Sql.Add(sql);
            IReadOnlyList<SqlFaxRecipientReader.Row> rows = [new(21, 91, null, "Синтетический адресат", "+3725550123", "Тест", 30, 3)];
            return Task.FromResult<IReadOnlyList<T>>(rows.Cast<T>().ToArray());
        }
    }
    private sealed class Sender(IFaxSender source) : IFaxSender
    {
        internal FaxSendRequest? Request;
        public ValueTask<DeliveryReceipt> SubmitAsync(IPreparedFax preparation, CancellationToken token) { Request = preparation.Request; return source.SubmitAsync(preparation, token); }
        public ValueTask<DeliveryReceipt> ReconcileAsync(Guid id, int actor, CancellationToken token) => source.ReconcileAsync(id, actor, token);
        public ValueTask<bool> CancelAsync(string remoteId, CancellationToken token) => source.CancelAsync(remoteId, token);
    }
    private sealed class Pending(TaskCompletionSource entered, TaskCompletionSource<FaxRecipientPage> release) : IFaxRecipientReader
    {
        public Task<FaxRecipientPage> SearchAsync(FaxRecipientQuery query, CancellationToken token) { entered.TrySetResult(); return release.Task; }
        public Task<FaxRecipient?> ReadAsync(int actorId, int contactId, CancellationToken token, int? personId = null) => Task.FromResult<FaxRecipient?>(null);
    }
    private sealed class Rights(FaxRights rights) : IFaxOperatorRights
    {
        internal bool Fail;
        public ValueTask<FaxRights> ReadAsync(int actor, int fax, FaxDirection direction, CancellationToken token) =>
            Fail ? throw new IOException("Controlled missing send authority") : ValueTask.FromResult(rights);
    }
}
