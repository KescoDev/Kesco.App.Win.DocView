using System.IO;
using System.Net.Http;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeMailDesktop
{
    /// <summary>Opens the same composer over exact current local/scanner editor bytes, with original local provenance.</summary>
    internal async Task<Window> CreateLocalComposerAsync(Window parent, EditingOutputCopyCapture capture, string name,
        OutputLocalProvenance provenance, int actor, CancellationToken token)
    {
        ImageOutputWorkspace? source = null; HttpClient? http = null; EwsMailboxClient? client = null;
        try
        {
            var options = Options(actor); string directory = await DirectoryAsync(actor, token);
            var audit = new FileMailAuditIntentStore(directory, new SqlMailBusinessAudit(database));
            source = new(artifacts, content, properties, Admission(), new SqlCatalogStore(database), actor, Environment.MachineName, logs, audit);
            await source.AddLocalCaptureAsync(capture, name, provenance, token);
            http = EwsMailboxOptions.CreateWindowsClient(); client = Client(http, options, audit);
            return CreateWorkspaceComposer(parent, source, actor, options, directory, audit, client, http);
        }
        catch
        {
            try { if (source is not null) await source.DisposeAsync(); else await capture.DisposeAsync(); }
            finally { try { if (client is not null) await client.DisposeAsync(); } finally { http?.Dispose(); } }
            throw;
        }
    }
}
