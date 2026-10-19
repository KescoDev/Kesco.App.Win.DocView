using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Настроенная реальная входящая папка и существующий потребитель сохранения; владеет источником и наблюдателем, а не общей средой сохранения.</summary>
/// <remarks>No fallback source, source deletion, database identity substitution or unowned initialization.
/// Stable actor/root scope preserves incoming recovery across reopen; explicit configuration grants no SQL rights.</remarks>
internal sealed class NativeIncomingDesktop(string root, int actor, NativeDocumentSaveDesktop save,
    ProcessEditingArtifactProvider artifacts, Window parent, NativeDocumentSaveDesktop.NativeAcquisitionTarget? target = null,
    ILoggerFactory? logging = null, IncomingFolderKind kind = IncomingFolderKind.Scanner, IExternalListProfileStore? profiles = null) : IIncomingFileSource, IAcquisitionSaveConsumer, IDeliveryAttemptStore, IIncomingPreviewRenderer
{
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private Task? initialization;
    private IIncomingFileSource? source;
    private FileDeliveryAttemptStore? attempts;
    private IAcquisitionSaveConsumer? consumer;
    private bool closing;
    private readonly List<IEditingArtifactLease> previews = [];

    internal Window CreateWindow(string? initialFile = null)
    {
        if (actor <= 0 || !Path.IsPathFullyQualified(root) || !Enum.IsDefined(kind)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var window = AcquisitionFeatureFactory.Create(parent, this, actor, target is null ? AcquisitionMode.NewDocument : AcquisitionMode.AddToCurrent, target?.Identity, this, this, this,
            profiles, kind == IncomingFolderKind.Scanner ? LegacyWorkspaceContext.Scaner : LegacyWorkspaceContext.SystemFolder);
        if (initialFile is not null) ((DocView.Presentation.Core.AcquisitionViewModel)window.DataContext).ConfigureInitialFile(initialFile);
        consumer = save.CreateAcquisitionConsumer(window, actor, target);
        window.Title = target is null ? "Приём файлов в архив" : $"Добавление файлов в документ {target.Identity.DocumentId}";
        return window;
    }

    public string RecoveryAuthority => $"b13:{(int)DocumentSaveBackend.NativeArchive}:{actor}";

    private Task EnsureAsync(CancellationToken token)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            return (initialization ??= Task.Run(() =>
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(actor.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" +
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant()));
                var identity = new Guid(hash.AsSpan(0, 16));
                string journalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DocView", "NativeIncoming", identity.ToString("N"));
                Directory.CreateDirectory(journalRoot); attempts = new(journalRoot);
                source = root.StartsWith("\\\\", StringComparison.Ordinal)
                    ? new IsolatedNetworkIncomingFileSource(Environment.ProcessPath!, root, kind, identity)
                    : new DirectoryIncomingFileSource(root, kind, identity, logger: logging?.CreateLogger<DirectoryIncomingFileSource>());
            })).WaitAsync(token);
        }
    }

    public async ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.ListAsync(continuation, token).ConfigureAwait(false); }
    public async ValueTask<IncomingFile?> FindAsync(string name, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.FindAsync(name, token).ConfigureAwait(false); }
    public async ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await source!.OpenReadyAsync(file, token).ConfigureAwait(false); }
    public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([EnumeratorCancellation] CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); await foreach (var change in source!.ChangesAsync(token).ConfigureAwait(false)) yield return change; }
    public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token) =>
        consumer!.ImportAsync(request, sources, token);
    public ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token) => consumer!.ReconcileAsync(request, token);
    public ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token) =>
        consumer!.ReconcileWithEvidenceAsync(request, token);
    async ValueTask<DeliveryAttempt?> IDeliveryAttemptStore.ReadAsync(Guid id, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.ReadAsync(id, token).ConfigureAwait(false); }
    async ValueTask<bool> IDeliveryAttemptStore.CreateAsync(DeliveryAttempt attempt, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.CreateAsync(attempt, token).ConfigureAwait(false); }
    async ValueTask<bool> IDeliveryAttemptStore.ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token)
    { await EnsureAsync(token).ConfigureAwait(false); return await attempts!.ReplaceAsync(expected, updated, token).ConfigureAwait(false); }

    public async ValueTask<PageFrame> RenderAsync(IIncomingFileRead held, int pageIndex, CancellationToken token)
    {
        if (previews.Count >= 4 || held.Content is not FileStream stream || NativeSourceFormat.FromPath(held.File.RelativeName) is not { } format)
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        using var registration = artifacts.RegisterHeldImport(stream, format);
        var artifact = await artifacts.OpenImportAsync(registration.Selection, token).ConfigureAwait(false);
        previews.Add(artifact);
        try
        {
            if (pageIndex < 0 || pageIndex >= artifact.NativePages.Length) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            var geometry = artifact.NativePages[pageIndex];
            return await artifacts.RenderAsync(artifact, new(Guid.NewGuid(), artifact.Id, pageIndex, geometry, new(0), geometry.Bounds),
                null, new(), 600, 600, token).ConfigureAwait(false);
        }
        finally { await artifact.DisposeAsync().ConfigureAwait(false); previews.Remove(artifact); }
    }

    public async ValueTask DisposeAsync()
    {
        Task? pending;
        lock (sync) { closing = true; pending = initialization; }
        await lifetime.CancelAsync().ConfigureAwait(false);
        if (pending is not null)
            try { await pending.ConfigureAwait(false); } catch { /* Сохранённый частичный источник всё равно освобождается ниже. */ }
        foreach (var preview in previews.ToArray()) { await preview.DisposeAsync().ConfigureAwait(false); previews.Remove(preview); }
        if (source is not null) { await source.DisposeAsync().ConfigureAwait(false); source = null; }
    }
}
