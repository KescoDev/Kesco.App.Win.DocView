using System.IO;
using System.Net.Http;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeMailDesktop
{
    /// <summary>Исходное настроенное подключение EWS по зафиксированным отредактированным байтам; создание и загрузка не отправляют и не выполняют аудит.</summary>
    internal async Task<MailComposeWindow> CreateEditorComposerAsync(Window parent, EditorTransportOutputCapture capture,
        DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        int actor = capture.Source.Baseline.Properties.ActorId;
        EditorOutputFactsOwner? facts = null; EditorMailPreparation? source = null;
        HttpClient? http = null; EwsMailboxClient? client = null;
        try
        {
            var options = Options(actor); string directory = await DirectoryAsync(actor, token);
            var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
            facts = await EditorOutputFactsOwner.OpenAsync(capture, owners, artifacts, content, properties, Admission(), token,
                logs.CreateLogger<EditorOutputFactsOwner>());
            source = new EditorMailPreparation(facts, artifacts, audit, logs.CreateLogger<EditorMailPreparation>());
            http = EwsMailboxOptions.CreateWindowsClient(); client = Client(http, options, audit);
            token.ThrowIfCancellationRequested(); var ownedHttp = http; var ownedClient = client;
            return MailFeatureFactory.CreateComposer(parent, actor, [.. options.SenderAddresses.Select(address => new MailRecipient(address, ""))],
                [], source.Selection, new FileDeliveryAttemptStore(directory), source,
                new DiagnosedMailTransport(client, logs.CreateLogger<DiagnosedMailTransport>()),
                releasePreparation: async () => { await source.DisposeAsync(); await ownedClient.DisposeAsync(); ownedHttp.Dispose(); });
        }
        catch
        {
            try { if (source is not null) await source.DisposeAsync(); else if (facts is not null) await facts.DisposeAsync(); else await capture.DisposeAsync(); }
            finally { try { if (client is not null) await client.DisposeAsync(); } finally { http?.Dispose(); } }
            throw;
        }
    }
}
