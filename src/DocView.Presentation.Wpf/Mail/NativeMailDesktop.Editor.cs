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
    /// <summary>Original configured EWS composition over captured edited bytes; constructor/load do not send or audit.</summary>
    internal async Task<MailComposeWindow> CreateEditorComposerAsync(Window parent, EditorTransportOutputCapture capture,
        DocumentEditingOwnerRegistry owners, CancellationToken token)
    {
        int actor = capture.Source.Baseline.Properties.ActorId;
        EditorOutputFactsOwner? facts = null; ImageOutputWorkspace? source = null;
        HttpClient? http = null; EwsMailboxClient? client = null;
        try
        {
            var options = Options(actor); string directory = await DirectoryAsync(actor, token);
            var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
            facts = await EditorOutputFactsOwner.OpenAsync(capture, owners, artifacts, content, properties, Admission(), token,
                logs.CreateLogger<EditorOutputFactsOwner>());
            source = new ImageOutputWorkspace(artifacts, content, properties, Admission(), new SqlCatalogStore(database), actor,
                Environment.MachineName, logs, audit);
            await source.AddCapturedAsync(capture.Source.Baseline, facts.Artifact, facts, () => capture.IsCurrent,
                facts.Selection.Items[0].Name.IsMainImage, OutputTransport.Email, token);
            http = EwsMailboxOptions.CreateWindowsClient(); client = Client(http, options, audit);
            token.ThrowIfCancellationRequested();
            return CreateWorkspaceComposer(parent, source, actor, options, directory, audit, client, http);
        }
        catch
        {
            try { if (source is not null) await source.DisposeAsync(); else if (facts is not null) await facts.DisposeAsync(); else await capture.DisposeAsync(); }
            finally { try { if (client is not null) await client.DisposeAsync(); } finally { http?.Dispose(); } }
            throw;
        }
    }
}
