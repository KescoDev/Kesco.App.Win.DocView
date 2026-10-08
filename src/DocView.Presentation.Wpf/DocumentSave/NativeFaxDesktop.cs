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

/// <summary>Actual SQL fax folder/files and shared B13 save root; owns its delivery journal and temporary reads/previews only.</summary>
/// <remarks>No telephony dispatch, invented archive identity, second save pipeline or source deletion. Pinned save
/// operations are reconciled through the original B13 journal on repeated clicks. Failed owned cleanup retains
/// the same window for retry; parent shutdown drains it before the borrowed native save/artifact runtime.</remarks>
internal sealed class NativeFaxDesktop(Window parent, int actor, int folder, FaxDirection direction, string root,
    SqlNativeFaxAccess access, SqlFaxWorkspaceStore store, NativeDocumentSaveDesktop save,
    ProcessEditingArtifactProvider artifacts, ILoggerFactory logging)
{
    private readonly ProcessEditingArtifactProvider artifacts = artifacts;
    private readonly ILogger diagnostics = logging.CreateLogger<NativeFaxDesktop>();
    private readonly List<IIncomingFileRead> reads = [];
    private readonly List<IEditingArtifactLease> previews = [];
    private readonly Dictionary<int, Guid> operations = [];
    private DeliveryCoordinator? delivery;
    private DirectoryFaxFileLocator? locator;
    private FaxWindow? window;

    internal static async Task<Window> CreateAsync(Window parent, int actor, int folder, FaxDirection direction,
        SqlDatabaseExecutor database, NativeDocumentSaveDesktop save, ProcessEditingArtifactProvider artifacts,
        ILoggerFactory logging, CancellationToken token)
    {
        var access = new SqlNativeFaxAccess(database);
        string root = await access.ReadFolderPathAsync(actor, folder, direction, token) ?? throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var desktop = new NativeFaxDesktop(parent, actor, folder, direction, root, access, new(database, access), save, artifacts, logging);
        string journalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DocView", "NativeFax", actor.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ((int)direction).ToString(System.Globalization.CultureInfo.InvariantCulture), folder.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Task.Run(() => { token.ThrowIfCancellationRequested(); Directory.CreateDirectory(journalRoot); }, token);
        try { return desktop.CreateWindow(new FileDeliveryAttemptStore(journalRoot)); }
        catch { await desktop.ReleaseAsync(); throw; }
    }

    private Window CreateWindow(IDeliveryAttemptStore journal)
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
                : new DirectoryIncomingFileSource(root, IncomingFolderKind.SystemFolder, identity);
        });
        delivery = new(journal);
        var model = new FaxViewModel(new(store, locator, delivery), new(actor, folder, direction, false),
            save: SaveAsync, renderer: new Preview(this));
        window = new(model, ReleaseAsync) { Owner = parent }; return window;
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
        try { return await save.SaveFaxAsync(window!, actor, current, read, store, id => operations.Add(fax.Id, id), token); }
        catch (Exception error)
        {
            try { diagnostics.LogError(error, "Native fax save ended with {ExceptionType} for {FolderId}", error.GetType().Name, folder); } catch { }
            throw;
        }
        finally { await read.DisposeAsync(); reads.Remove(read); }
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
        if (delivery is not null) { await delivery.DisposeAsync(); delivery = null; }
        foreach (var preview in previews.ToArray()) { await preview.DisposeAsync(); previews.Remove(preview); }
        foreach (var read in reads.ToArray()) { await read.DisposeAsync(); reads.Remove(read); }
    }
}
