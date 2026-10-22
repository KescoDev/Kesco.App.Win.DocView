using System.Collections.Immutable;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Durable original intent-to-LogEmail identities for EWS UID reconciliation after window/application restart.</summary>
/// <remarks>Private current-user DPAPI metadata only: no attachment store, paths, body or addresses.
/// A durable barrier precedes the original autocommit audit matrix. Incomplete/unknown audit cannot repeat INSERT
/// or authorize send. Correlation repeats only the original identifier updates on the same proven rows/values.
/// Each operation owns one observed local filesystem task and one per-intent lock; no shared stand admission.</remarks>
public sealed class FileMailAuditIntentStore
{
    // Sixteen images × one hundred recipients, only fixed-size IDs/indices. No attachment/body buffering.
    private const int MaximumPlaintextBytes = 512 * 1024;
    private sealed record Entry(Guid IntentId, int ActorId, string Fingerprint, int ExpectedRows,
        ImmutableArray<MailAuditRow> Rows, bool Complete, string? Conversation = null, string? Item = null, bool Correlated = false,
        FaxMailResendCapture? Fax = null, bool LocalOnly = false);
    private readonly string root;
    private readonly IMailBusinessAudit audit;
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 16,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    /// <summary>Borrows original SQL audit; composition supplies an existing private local metadata directory.</summary>
    public FileMailAuditIntentStore(string directory, IMailBusinessAudit audit)
    {
        this.audit = audit ?? throw new ArgumentNullException(nameof(audit));
        root = Path.GetFullPath(directory);
        if (!Path.IsPathFullyQualified(directory) || root.StartsWith(@"\\", StringComparison.Ordinal) || !Directory.Exists(root))
            throw new ArgumentException("Private local mail metadata directory required.");
        RefuseAncestors();
    }

    /// <summary>Creates the original audit once and durably records all actual row IDs before attachment preparation/send.</summary>
    public async ValueTask<ImmutableArray<MailAuditRow>> CreateAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || request.Plan.Transport != OutputTransport.Email ||
            request.Plan.Items.Length is < 1 or > 16 || request.Plan.Items.Any(item => item.ReviewedFacts.Source is not ArchiveOutputSource))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        int expected = checked(request.Plan.Items.Length * request.Draft.Recipients.Length);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        var pending = new Entry(request.Draft.IntentId, request.Draft.ActorId, fingerprint, expected, [], false);
        await RunAsync(() =>
        {
            RefuseReparse(root);
            using var exclusive = Lock(pending.IntentId);
            if (File.Exists(PathFor(pending.IntentId))) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            if (Directory.EnumerateFiles(root, "*.audit").Take(4097).Count() >= 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            Write(pending, replace: false);
        }, deadline.Token).ConfigureAwait(false);
        // No retry after entering this original autocommit matrix, including a partial/lost SQL reply.
        var rows = await audit.CreateAsync(request, deadline.Token).ConfigureAwait(false);
        var complete = pending with { Rows = rows, Complete = true };
        Validate(complete);
        if (request.Plan.Items.Any(item => rows.Count(row => row.ItemId == item.ReviewedFacts.ItemId) != request.Draft.Recipients.Length))
            throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        await RunAsync(() =>
        {
            using var exclusive = Lock(pending.IntentId);
            if (Read(pending.IntentId) is not { Complete: false } original || original.ActorId != pending.ActorId || original.Fingerprint != fingerprint)
                throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            Write(complete, replace: true);
        }, deadline.Token).ConfigureAwait(false);
        return rows;
    }

    /// <summary>Persists one original local-fax/mail binding before send, with zero archive audit rows as in legacy IsNotFromDB.</summary>
    /// <remarks>Only the native fax producer supplies this binding after fresh unsaved Email/source admission.
    /// Repeated intent fails rather than preparing/sending again. No fax mark or business SQL is performed here.</remarks>
    public async ValueTask CaptureFaxAsync(MailPreparationRequest request, FaxMailResendCapture capture, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || request.Plan.Transport != OutputTransport.Email ||
            request.Plan.Items.Length != 1 || request.Plan.Items[0].ReviewedFacts.Source is not LocalOutputSource { Provenance: OutputLocalProvenance.FaxFolder } ||
            capture.MailIntentId != request.Draft.IntentId || capture.ActorId != request.Draft.ActorId || capture.FaxId <= 0 || capture.FaxVersion == Guid.Empty)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        var entry = new Entry(capture.MailIntentId, capture.ActorId, fingerprint, 0, [], true, Fax: capture);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        await RunAsync(() =>
        {
            using var exclusive = Lock(entry.IntentId);
            if (File.Exists(PathFor(entry.IntentId))) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            if (Directory.EnumerateFiles(root, "*.audit").Take(4097).Count() >= 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            Write(entry, replace: false);
        }, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Reads only the protected original fax binding; no reconstruction from the current selected row.</summary>
    public async ValueTask<FaxMailResendCapture?> ReadFaxAsync(Guid intent, int actor, CancellationToken token)
    {
        if (intent == Guid.Empty || actor <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        FaxMailResendCapture? capture = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        await RunAsync(() =>
        {
            using var exclusive = Lock(intent);
            var entry = Read(intent);
            if (entry is { Complete: true } && entry.ActorId == actor) capture = entry.Fax;
        }, deadline.Token).ConfigureAwait(false);
        return capture;
    }

    /// <summary>Resolves original protected audit rows after restart and updates only legacy conversation/item identifiers.</summary>
    public async ValueTask CorrelateAsync(Guid intent, int actor, string conversation, string item, CancellationToken token)
    {
        if (intent == Guid.Empty || actor <= 0 || conversation is not { Length: > 0 and <= 2048 } || item is not { Length: > 0 and <= 2048 })
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(1));
        Entry? binding = null;
        await RunAsync(() =>
        {
            using var exclusive = Lock(intent); var original = Read(intent);
            if (original is not { Complete: true } || original.ActorId != actor ||
                original.Conversation is not null && (original.Conversation != conversation || original.Item != item))
                throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            binding = original with { Conversation = conversation, Item = item };
            if (!original.Correlated) Write(binding, replace: true);
        }, deadline.Token).ConfigureAwait(false);
        if (binding!.Correlated) return;
        if (!binding.LocalOnly) await audit.CorrelateAsync(binding.Rows, conversation, item, deadline.Token).ConfigureAwait(false);
        await RunAsync(() =>
        {
            using var exclusive = Lock(intent); var current = Read(intent);
            if (current is null || current.ActorId != actor || current.Conversation != conversation || current.Item != item ||
                !current.Rows.SequenceEqual(binding.Rows)) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            Write(current with { Correlated = true }, replace: true);
        }, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Persists UID correlation for explicit local/body-only Email without fabricating archive audit rows.</summary>
    public async ValueTask CaptureLocalOnlyAsync(MailPreparationRequest request, CancellationToken token)
    {
        if (request is null || !request.Draft.IsValid() || request.Plan.Transport != OutputTransport.Email ||
            request.Plan.Items.Any(x => x.ReviewedFacts.Source is not LocalOutputSource || x.ReviewedFacts.Source is LocalOutputSource { Provenance: OutputLocalProvenance.FaxFolder }) ||
            request.Plan.Items.IsEmpty && !request.Draft.ConfirmedWithoutAttachments)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var selected = request.Draft.Attachments.Items.Where(x => x.IsSelected).ToArray();
        if (selected.Length != request.Plan.Items.Length || selected.Any(x => x.CapturedFacts.Source is not LocalOutputSource ||
                x.CapturedFacts.Source is LocalOutputSource { Provenance: OutputLocalProvenance.FaxFolder }) ||
            selected.Zip(request.Plan.Items).Any(pair => pair.First.CapturedFacts != pair.Second.ReviewedFacts) ||
            selected.Length == 0 && !request.Draft.ConfirmedWithoutAttachments)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        var entry = new Entry(request.Draft.IntentId, request.Draft.ActorId, fingerprint, 0, [], true, LocalOnly: true);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        await RunAsync(() =>
        {
            using var exclusive = Lock(entry.IntentId);
            if (File.Exists(PathFor(entry.IntentId))) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            if (Directory.EnumerateFiles(root, "*.audit").Take(4097).Count() >= 4096) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            Write(entry, replace: false);
        }, deadline.Token).ConfigureAwait(false);
    }

    private static async Task RunAsync(Action work, CancellationToken token) => await Task.Run(() =>
    { token.ThrowIfCancellationRequested(); work(); }, token).ConfigureAwait(false);
    private FileStream Lock(Guid id)
    {
        RefuseAncestors(); string path = Path.Combine(root, id.ToString("N") + ".lock"); RefuseReparse(path);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    private string PathFor(Guid id) => id != Guid.Empty ? Path.Combine(root, id.ToString("N") + ".audit") :
        throw new DeliveryRefusalException(DeliveryIssue.Invalid);
    private Entry? Read(Guid id)
    {
        string path = PathFor(id); RefuseReparse(path); if (!File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > MaximumPlaintextBytes + 4096) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
        byte[] cipher = new byte[(int)file.Length]; file.ReadExactly(cipher);
        byte[] packed = ProtectedAcquisitionCapture.Transform(cipher, protect: false);
        byte[] plain = [];
        try
        {
            using var input = new MemoryStream(packed, writable: false);
            using var decoder = new BrotliStream(input, CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            byte[] buffer = new byte[4096];
            try
            {
                for (int read; (read = decoder.Read(buffer)) != 0;)
                {
                    if (decoded.Length + read > MaximumPlaintextBytes) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                    decoded.Write(buffer, 0, read);
                }
                plain = decoded.ToArray();
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(decoded.GetBuffer()); }
            if (plain.Length > MaximumPlaintextBytes) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var entry = JsonSerializer.Deserialize<Entry>(plain, Json) ?? throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
            Validate(entry); if (entry.IntentId != id) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed); return entry;
        }
        finally { CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(packed); CryptographicOperations.ZeroMemory(cipher); }
    }
    private void Write(Entry entry, bool replace)
    {
        Validate(entry); string destination = PathFor(entry.IntentId); RefuseReparse(destination);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(entry, Json); byte[] cipher = [];
        string temporary = Path.Combine(root, Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            if (plain.Length > MaximumPlaintextBytes) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            using var compressed = new MemoryStream();
            using (var compressor = new BrotliStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) compressor.Write(plain);
            byte[] packed = compressed.ToArray();
            try
            {
                if (packed.Length > 120 * 1024) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
                cipher = ProtectedAcquisitionCapture.Transform(packed, protect: true);
            }
            finally { CryptographicOperations.ZeroMemory(packed); CryptographicOperations.ZeroMemory(compressed.GetBuffer()); }
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { file.Write(cipher); file.Flush(flushToDisk: true); }
            File.Move(temporary, destination, overwrite: replace);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain); CryptographicOperations.ZeroMemory(cipher);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
    private static void RefuseReparse(string path)
    {
        if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
    }
    private void RefuseAncestors()
    {
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            RefuseReparse(directory.FullName);
    }
    private static void Validate(Entry entry)
    {
        if (entry.IntentId == Guid.Empty || entry.ActorId <= 0 || entry.Fingerprint is not { Length: 64 } || !entry.Fingerprint.All(Uri.IsHexDigit) ||
            entry.ExpectedRows is < 0 or > 1600 || entry.Rows.IsDefault || (!entry.Complete ? !entry.Rows.IsEmpty : entry.Rows.Length != entry.ExpectedRows) ||
            (entry.LocalOnly ? entry.ExpectedRows != 0 || !entry.Complete || entry.Fax is not null : entry.Fax is null ? entry.ExpectedRows == 0 : entry.ExpectedRows != 0 || !entry.Complete ||
                entry.Fax.MailIntentId != entry.IntentId || entry.Fax.ActorId != entry.ActorId || entry.Fax.FaxId <= 0 || entry.Fax.FaxVersion == Guid.Empty) ||
            entry.Rows.Any(row => row is null || row.IntentId != entry.IntentId || row.ActorId != entry.ActorId || row.ItemId == Guid.Empty ||
                row.LogEmailId <= 0 || row.RecipientIndex is < 0 or >= 100) ||
            entry.Rows.Select(row => (row.ItemId, row.RecipientIndex)).Distinct().Count() != entry.Rows.Length ||
            entry.Rows.Select(row => row.LogEmailId).Distinct().Count() != entry.Rows.Length ||
            (entry.Conversation is null) != (entry.Item is null) ||
            entry.Conversation is not null && (entry.Conversation.Length is < 1 or > 2048 || entry.Item!.Length is < 1 or > 2048 || !entry.Complete) ||
            entry.Correlated && (!entry.Complete || entry.Conversation is null))
            throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
    }
}
