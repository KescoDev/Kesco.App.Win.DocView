using System.Collections.Immutable;
using System.IO;
using System.Net.Http;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Общее реальное подключение почты с заимствованием установленных интерфейсов SQL и изображений и владением ресурсами EWS каждого окна.</summary>
/// <remarks>No network/audit/send at startup or window construction. Construction only captures authorized archive
/// sources. All original audit/correlation and finished handles are retained through awaited send and retryable close.
/// Missing explicit configuration never selects demo or a default mailbox. No administrative Exchange operations.</remarks>
internal sealed partial class NativeMailDesktop(DocView.DataAccess.SqlDatabaseExecutor database, ProcessEditingArtifactProvider artifacts,
    IDocumentContentReader content, DocumentPropertyService properties, ILoggerFactory logs)
{
    private static EwsMailboxOptions Options(int actor) => NativeMailConfiguration.Read(Environment.GetEnvironmentVariable, actor) ??
        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    private static async Task<string> DirectoryAsync(int actor, CancellationToken token)
    {
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DocView", "NativeMail", actor.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Task.Run(() => Directory.CreateDirectory(directory), token); return directory;
    }
    private DocumentReleaseAdmission Admission() => new(new SqlDocumentReleaseRightsReader(database),
        new SqlDocumentReleaseReasonProjector(database), new SqlArchiveDownloadAuditWriter(database), logs.CreateLogger<DocumentReleaseAdmission>());
    private EwsMailboxClient Client(HttpClient http, EwsMailboxOptions options, FileMailAuditIntentStore audit) =>
        new(http, options, audit.CorrelateAsync, (actor, image, selected, token) =>
            new SqlMailConversationCatalog(database).ContainsAsync(actor, image, selected.ConversationId, token), logs.CreateLogger<EwsMailboxClient>());

    /// <summary>Открывает пассивный редактор источника факса; исходные строку, файл и полномочия Email несохранённого документа предоставляет реальное подключение факсов.</summary>
    internal async Task<MailComposeWindow> CreateFaxComposerAsync(Window parent, int actor, FaxSummary fax,
        IIncomingFileRead original, IFaxWorkspaceStore workspace, CancellationToken token)
    {
        var options = Options(actor); string directory = await DirectoryAsync(actor, token);
        var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
        var source = new NativeFaxMailPreparation(artifacts, workspace, audit, actor, fax, logs.CreateLogger<NativeFaxMailPreparation>());
        HttpClient? http = null; EwsMailboxClient? client = null;
        try
        {
            await source.InitializeAsync(original, token);
            http = EwsMailboxOptions.CreateWindowsClient(); client = Client(http, options, audit);
            var transport = new NativeFaxMailTransport(new DiagnosedMailTransport(client, logs.CreateLogger<DiagnosedMailTransport>()),
                audit, new SqlFaxMailResendMarker(database, workspace, acceptedOutcomeDivEnabled: true,
                    logger: logs.CreateLogger<SqlFaxMailResendMarker>()), actor, logs.CreateLogger<NativeFaxMailTransport>());
            token.ThrowIfCancellationRequested();
            var ownedClient = client; var ownedHttp = http;
            return MailFeatureFactory.CreateComposer(parent, actor, [.. options.SenderAddresses.Select(address => new MailRecipient(address, ""))],
                [], source.Selection, new FileDeliveryAttemptStore(directory), source, transport,
                releasePreparation: async () => { await source.DisposeAsync(); await ownedClient.DisposeAsync(); ownedHttp.Dispose(); });
        }
        catch
        {
            try { await source.DisposeAsync(); }
            finally { try { if (client is not null) await client.DisposeAsync(); } finally { http?.Dispose(); } }
            throw;
        }
    }

    internal async Task<Window> CreateComposerAsync(Window parent, DocumentReadContext origin, DocumentImageMetadata image,
        int actor, MailResponseContext? response, CancellationToken token) =>
        await CreateComposerCoreAsync(parent, origin, [image], actor, response, token);

    internal async Task<Window> CreateSelectionComposerAsync(Window parent, DocumentReadContext origin, int[] documents,
        DocumentImageMetadata? selected, int actor, CancellationToken token)
    {
        if (documents.Length is < 1 or > 16 || documents.Any(id => id <= 0) || documents.Distinct().Count() != documents.Length)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var images = ImmutableArray.CreateBuilder<DocumentImageMetadata>();
        foreach (int document in documents)
        {
            var current = await content.ReadAsync(origin, document, deadline.Token);
            if (current is null || current.DocumentId != document) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            if (selected is not null)
            {
                if (documents.Length != 1 || selected.DocumentId != document || !current.Images.Contains(selected))
                    throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
                images.Add(selected);
            }
            else
            {
                if (current.Images.Count > 16 - images.Count) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                images.AddRange(current.Images);
            }
        }
        if (images.Count == 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return await CreateComposerCoreAsync(parent, origin, images.ToImmutable(), actor, null, deadline.Token);
    }

    private async Task<Window> CreateComposerCoreAsync(Window parent, DocumentReadContext origin, ImmutableArray<DocumentImageMetadata> images,
        int actor, MailResponseContext? response, CancellationToken token)
    {
        var options = Options(actor); string directory = await DirectoryAsync(actor, token);
        var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
        var source = await ArchiveMailPreparation.OpenAsync(artifacts, content, properties, Admission(), origin, images,
            audit, actor, token, logs.CreateLogger<ArchiveMailPreparation>());
        var http = EwsMailboxOptions.CreateWindowsClient(); var client = Client(http, options, audit);
        try
        {
            token.ThrowIfCancellationRequested();
            return MailFeatureFactory.CreateComposer(parent, actor, [.. options.SenderAddresses.Select(address => new MailRecipient(address, ""))],
                [], source.Selection, new FileDeliveryAttemptStore(directory), source,
                new DiagnosedMailTransport(client, logs.CreateLogger<DiagnosedMailTransport>()), response,
                async () => { await source.DisposeAsync(); await client.DisposeAsync(); http.Dispose(); });
        }
        catch { try { await source.DisposeAsync(); } finally { try { await client.DisposeAsync(); } finally { http.Dispose(); } } throw; }
    }

    internal async Task<Window> CreateHistoryAsync(Window parent, DocumentReadContext origin, DocumentImageMetadata image, int actor,
        Func<MailResponseContext, CancellationToken, Task> respond, CancellationToken token)
    {
        var options = Options(actor); string directory = await DirectoryAsync(actor, token);
        var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
        var http = EwsMailboxOptions.CreateWindowsClient(); var client = Client(http, options, audit);
        try
        {
            token.ThrowIfCancellationRequested();
            return MailFeatureFactory.CreateHistory(parent, actor, image.ImageId,
                new MailConversationSource(new SqlMailConversationCatalog(database), client), options.AllowResponses ? respond : null,
                async () => { await client.DisposeAsync(); http.Dispose(); });
        }
        catch { try { await client.DisposeAsync(); } finally { http.Dispose(); } throw; }
    }
}
