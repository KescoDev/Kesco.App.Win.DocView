using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Фактические SQL-папки и файлы факсов и общий корень сохранения; владеет только журналом доставки и временными чтениями и просмотрами.</summary>
/// <remarks>No telephony dispatch, invented archive identity, second save pipeline or source deletion. Pinned save
/// operations are reconciled through the original B13 journal on repeated clicks. Failed owned cleanup retains
/// the same window for retry; parent shutdown drains it before the borrowed native save/artifact runtime.</remarks>
internal sealed partial class NativeFaxDesktop(Window parent, int actor, int folder, FaxDirection direction, string root,
    SqlNativeFaxAccess access, SqlFaxWorkspaceStore store, NativeDocumentSaveDesktop save,
    ProcessEditingArtifactProvider artifacts, ILoggerFactory logging, NativeMailDesktop? mail, IExternalListProfileStore? profiles,
    FaxRecipientService? recipients, NativeFaxDesktopSendPorts? sendPorts, string? language)
{
    private readonly ProcessEditingArtifactProvider artifacts = artifacts;
    private readonly ILogger diagnostics = logging.CreateLogger<NativeFaxDesktop>();
    private readonly List<IIncomingFileRead> reads = [];
    private readonly List<IEditingArtifactLease> previews = [];
    private readonly Dictionary<int, Guid> operations = [];
    private readonly List<(MailComposeWindow View, Task Closed)> mailWindows = [];
    private DeliveryCoordinator? delivery;
    private DirectoryFaxFileLocator? locator;
    private FaxWindow? window;

    internal static async Task<Window> CreateAsync(Window parent, int actor, int folder, FaxDirection direction,
        SqlDatabaseExecutor database, NativeDocumentSaveDesktop save, ProcessEditingArtifactProvider artifacts,
        ILoggerFactory logging, CancellationToken token, NativeMailDesktop? mail = null,
        Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscribe = null, ISearchEmployeeReader? employeeNames = null,
        ExternalFolderCatalog? folders = null, string? capturedRoot = null, IExternalListProfileStore? profiles = null,
        IFaxPreferenceStore? preferences = null, FaxRecipientService? recipients = null, NativeFaxDesktopSendPorts? sendPorts = null,
        string? language = null)
    {
        var settings = await (preferences ?? new SqlFaxPreferenceStore(database)).ReadAsync(token);
        token.ThrowIfCancellationRequested();
        var access = new SqlNativeFaxAccess(database, mailConfigured: mail is not null, folders);
        string root = await access.ReadFolderPathAsync(actor, folder, direction, token) ?? throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (capturedRoot is not null && !string.Equals(root, capturedRoot, StringComparison.OrdinalIgnoreCase)) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        IFaxOperatorRights rights = recipients is not null && sendPorts?.IsConfigured == true
            ? new SendRights(access, sendPorts.Rights, logging.CreateLogger<NativeFaxDesktop>()) : access;
        var desktop = new NativeFaxDesktop(parent, actor, folder, direction, root, access, new(database, rights, employeeNames: employeeNames), save, artifacts, logging, mail, profiles, recipients, sendPorts, language);
        string journalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DocView", "NativeFax", actor.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ((int)direction).ToString(System.Globalization.CultureInfo.InvariantCulture), folder.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Task.Run(() => { token.ThrowIfCancellationRequested(); Directory.CreateDirectory(journalRoot); }, token);
        try { return desktop.CreateWindow(new FileDeliveryAttemptStore(journalRoot), subscribe, settings); }
        catch { await desktop.ReleaseAsync(); throw; }
    }

    private Window CreateWindow(IDeliveryAttemptStore journal, Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscribe, FaxPreferences settings)
    {
        parent.Dispatcher.VerifyAccess();
        locator = new(async (currentActor, currentFolder, token) =>
        {
            if (currentActor != actor || currentFolder != folder ||
                await access.ReadFolderPathAsync(actor, folder, direction, token).ConfigureAwait(false) != root)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            var identity = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(actor.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "\n" + folder.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + root)).AsSpan(0, 16));
            return root.StartsWith("\\\\", StringComparison.Ordinal)
                ? new IsolatedNetworkIncomingFileSource(Environment.ProcessPath!, root, IncomingFolderKind.SystemFolder, identity)
                : new DirectoryIncomingFileSource(root, IncomingFolderKind.SystemFolder, identity, logger: logging.CreateLogger<DirectoryIncomingFileSource>());
        });
        delivery = new(journal);
        var send = recipients is not null && sendPorts?.IsConfigured == true
            ? new FaxSendWorkflow(delivery, sendPorts.Preparation, sendPorts.Sender, recipients) : null;
        var model = new FaxViewModel(new(store, locator, delivery), new(actor, folder, direction,
            direction == FaxDirection.Incoming ? settings.IncomingUnsavedOnly : settings.OutgoingUnsavedOnly),
            sender: send, save: SaveAsync, composeMail: mail is null ? null : ComposeMailAsync, renderer: new Preview(this), recipients: recipients,
            chooseRecipient: recipients is null ? null : ChooseRecipientAsync);
        window = new(model, ReleaseAsync, profiles) { Owner = parent };
        StartInvalidations(model, subscribe); return window;
    }

    private sealed class SendRights(IFaxOperatorRights existing, IFaxOperatorRights telephony, ILogger logger) : IFaxOperatorRights
    {
        public async ValueTask<FaxRights> ReadAsync(int currentActor, int faxId, FaxDirection currentDirection, CancellationToken token)
        {
            var ordinary = await existing.ReadAsync(currentActor, faxId, currentDirection, token).ConfigureAwait(false);
            // Ошибки справочника и поставщика отправки не должны отключать исходный независимый контур сохранения, почты и свойств.
            if (!ordinary.Read) return ordinary;
            try
            {
                var send = await telephony.ReadAsync(currentActor, faxId, currentDirection, token).ConfigureAwait(false);
                return ordinary with { Send = send.Read && send.Send };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                if (error is not DatabaseFailureException)
                {
                    try { logger.LogWarning(new EventId(2447, "NativeFaxSendAccess"),
                        "Native fax send authority unavailable for {ActorId}/{FaxId}; {ExceptionType}", currentActor, faxId, error.GetType().Name); }
                    catch { }
                }
                return ordinary;
            }
        }
    }

    private async Task<FaxRecipientSelection?> ChooseRecipientAsync(int currentActor, CancellationToken token)
    {
        if (currentActor != actor || recipients is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        using var scope = diagnostics.BeginScope(new Dictionary<string, object?> { ["RequestId"] = Guid.NewGuid(), ["ActorId"] = actor,
            ["FolderId"] = folder, ["Direction"] = direction });
        diagnostics.LogInformation(new EventId(2446, "NativeFaxRecipientChoice"), "Native fax recipient {Step}", "Opened");
        try
        {
            var choice = await FaxRecipientWindow.ChooseAsync(window!, recipients, actor, token, language);
            diagnostics.LogInformation(new EventId(2446, "NativeFaxRecipientChoice"), "Native fax recipient {Step} contact {ContactId}",
                choice is null ? "Cancelled" : "Confirmed", choice?.Contact.ContactId);
            return choice;
        }
        catch (Exception error)
        {
            diagnostics.LogWarning(new EventId(2446, "NativeFaxRecipientChoice"), error, "Native fax recipient {Step}", "Stopped");
            throw;
        }
    }

    private async Task ComposeMailAsync(FaxSummary captured, CancellationToken token)
    {
        using var scope = diagnostics.BeginScope(new Dictionary<string, object?> { ["RequestId"] = Guid.NewGuid(), ["FaxId"] = captured.Id });
        try { await ComposeMailCoreAsync(captured, token); }
        catch (Exception error)
        {
            try
            {
                diagnostics.Log(error is DeliveryRefusalException or OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2445, "NativeFaxEntryFailure"), error,
                "Native fax {Step} ended with {Outcome}", "OpenMail", "Stopped");
            }
            catch { }
            throw;
        }
    }

    private async Task ComposeMailCoreAsync(FaxSummary captured, CancellationToken token)
    {
        var current = await store.ReadAsync(actor, captured.Id, token);
        if (mail is null || current is null || current.FolderId != folder || current.Direction != direction || current.Version != captured.Version ||
            !current.Rights.Read || !current.Rights.MailResend) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var read = await locator!.OpenAsync(actor, current, token) ?? throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        reads.Add(read); MailComposeWindow? composer = null; TaskCompletionSource? closed = null;
        try
        {
            composer = await mail.CreateFaxComposerAsync(window!, actor, current, read, store, token);
            closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            composer.Closed += (_, _) => closed.TrySetResult();
            mailWindows.Add((composer, closed.Task));
            composer.Show();
            await OwnedWindowRequest.ObserveAsync(composer, closed.Task, token);
        }
        finally
        {
            if (composer is not null && closed is not null)
            {
                composer.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3));
                mailWindows.Remove((composer, closed.Task));
            }
            await read.DisposeAsync(); reads.Remove(read);
        }
    }

    private async Task<DocumentSaveResult> SaveAsync(FaxSummary fax, CancellationToken token)
    {
        if (operations.TryGetValue(fax.Id, out var operation)) return await save.RecoverFaxAsync(actor, operation, token);
        var current = await store.ReadAsync(actor, fax.Id, token);
        if (current is null || current.FolderId != folder || current.Direction != direction || current.Version != fax.Version ||
            current.Saved || !current.Rights.Read || !current.Rights.Save)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var read = await locator!.OpenAsync(actor, current, token) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        reads.Add(read);
        DocumentSaveResult? observed = null;
        try { observed = await save.SaveFaxAsync(window!, actor, current, read, store, id => operations.Add(fax.Id, id), token); }
        catch (Exception error)
        {
            try { diagnostics.LogError(error, "Native fax save ended with {ExceptionType} for {FolderId}", error.GetType().Name, folder); } catch { }
            throw;
        }
        finally
        {
            try { await read.DisposeAsync(); reads.Remove(read); }
            catch (Exception error)
            {
                try
                {
                    diagnostics.LogError(new EventId(2445, "NativeFaxEntryFailure"), error,
                    "Native fax {FaxId} {Step} ended with {Outcome}", fax.Id, "CloseOriginal", "CleanupRequired");
                }
                catch { }
                if (observed is not null) observed = observed with { CleanupRequired = true };
                else throw;
            }
        }
        return observed!;
    }

    private sealed class Preview(NativeFaxDesktop owner) : IIncomingPreviewRenderer
    {
        public async ValueTask<PageFrame> RenderAsync(IIncomingFileRead read, int page, CancellationToken token)
        {
            if (owner.previews.Count >= 4 || read.Content is not FileStream stream ||
                NativeSourceFormat.FromPath(read.File.RelativeName) is not { } format)
                throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            using var registration = owner.artifacts.RegisterHeldImport(stream, format);
            var artifact = await owner.artifacts.OpenImportAsync(registration.Selection, token).ConfigureAwait(false);
            owner.previews.Add(artifact);
            try
            {
                if (page < 0 || page >= artifact.NativePages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
                var geometry = artifact.NativePages[page];
                return await owner.artifacts.RenderAsync(artifact, new(Guid.NewGuid(), artifact.Id, page, geometry, new(0), geometry.Bounds),
                    null, new(), 600, 600, token).ConfigureAwait(false);
            }
            finally { await artifact.DisposeAsync().ConfigureAwait(false); owner.previews.Remove(artifact); }
        }
    }

    private async ValueTask ReleaseAsync()
    {
        await StopInvalidationsAsync();
        foreach (var composer in mailWindows.ToArray())
        { composer.View.Close(); await composer.Closed.WaitAsync(TimeSpan.FromMinutes(3)); mailWindows.Remove(composer); }
        if (delivery is not null) { await delivery.DisposeAsync(); delivery = null; }
        foreach (var preview in previews.ToArray()) { await preview.DisposeAsync(); previews.Remove(preview); }
        foreach (var read in reads.ToArray()) { await read.DisposeAsync(); reads.Remove(read); }
    }
}
