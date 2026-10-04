using System.Buffers.Binary;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Business-agnostic private journal IO isolated so hung lock/flush/rename work has a parent process deadline.</summary>
/// <remarks>One request owns all handles. No Domain/database/decoder/GPU dependency is initialized here.
/// Root marker, private permissions, GUID-derived targets, cross-process exclusive lock and byte limits prevent
/// adoption of unrelated files. Writes use exclusive temp, explicit disk flush and same-directory replacement.
/// Parent must accept zero exit/complete acknowledgement; killed/lost-response writes require exact read/CAS.</remarks>
internal static class PrivateJournalHost
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <summary>Consumes one framed command plus EOF, then emits only a bounded private reply or closed failure code.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid id = Guid.Empty;
        PrivateJournalReply reply;
        try
        {
            input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (count is < 1 or > PrivateJournalProtocol.MaximumRequestBytes) return 3;
            byte[] bytes = new byte[count]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateJournalRequest>(bytes, Json) ?? throw new InvalidDataException();
            PrivateJournalProtocol.Validate(request); id = request.OperationId;
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing private command.");
            reply = Execute(request);
        }
        catch (JournalConflictException) { reply = new(id, Error: "Conflict"); }
        catch (JournalCapacityException) { reply = new(id, Error: "Capacity"); }
        catch (UnauthorizedAccessException) { reply = new(id, Error: "AccessDenied"); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException)
        { reply = new(id, Error: "InvalidRecord"); }
        catch { reply = new(id, Error: "JournalIOFailed"); }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
            if (bytes.Length > PrivateJournalProtocol.MaximumReplyBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush();
            return 0;
        }
        catch { return 4; }
    }

    /// <summary>Holds one process-safe lease through the exact bounded read or conditional atomic write.</summary>
    private static PrivateJournalReply Execute(PrivateJournalRequest request)
    {
        string root = PrivateJournalProtocol.ValidateRoot(request.Root);
        InitializeRoot(root);
        string lockPath = Path.Combine(root, ".journal-lock"); RejectReparse(lockPath);
        using var lease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string active = Path.Combine(root, "Active"), terminal = Path.Combine(root, "Terminal");
        EnsureDirectory(active); EnsureDirectory(terminal);
        if (request.Action == "Pending")
        {
            var files = Directory.EnumerateFiles(active, "*.json").Take(PrivateJournalProtocol.MaximumPending + 1).ToArray();
            if (files.Length > PrivateJournalProtocol.MaximumPending) throw new JournalCapacityException();
            var records = new List<PrivateJournalRecord>();
            foreach (string path in files.Order(StringComparer.Ordinal))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var operation) || operation == Guid.Empty)
                    throw new InvalidDataException("Unknown private record name.");
                var stored = ReadRecord(path) ?? throw new InvalidDataException("Pending record disappeared.");
                if (stored.Terminal) MoveTerminal(path, terminal, operation);
                else if (records.Count < request.Maximum) records.Add(new(operation, stored.Record));
            }
            return new(Guid.Empty, Records: records.ToArray());
        }
        string name = request.OperationId.ToString("N") + ".json";
        string target = Path.Combine(active, name), bucket = Path.Combine(terminal, name[..2]);
        RejectReparse(bucket);
        string terminalPath = Path.Combine(bucket, name);
        var current = ReadRecord(target); var finished = ReadRecord(terminalPath);
        if (current is not null && finished is not null) throw new InvalidDataException("Duplicate private record.");
        if (request.Action == "Read")
        {
            if (current is { Terminal: true }) MoveTerminal(target, terminal, request.OperationId);
            return new(request.OperationId, Record: (current ?? finished)?.Record);
        }
        if (finished is not null) throw new JournalConflictException();
        if (current is { Terminal: true }) throw new JournalConflictException();
        string? hash = current is null ? null : Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(current.Record)));
        if (!string.Equals(hash, request.ExpectedSha256, StringComparison.OrdinalIgnoreCase)) throw new JournalConflictException();
        if (current is null && Directory.EnumerateFiles(active, "*.json").Take(PrivateJournalProtocol.MaximumPending).Count() >= PrivateJournalProtocol.MaximumPending)
            throw new JournalCapacityException();
        byte[] record = JsonSerializer.SerializeToUtf8Bytes(new StoredRecord(request.OperationId, request.Record!, request.Terminal), Json);
        string temporary = Path.Combine(active, request.OperationId.ToString("N") + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                8192, FileOptions.WriteThrough))
            { stream.Write(record); stream.Flush(flushToDisk: true); }
            RejectReparse(target);
            File.Move(temporary, target, overwrite: current is not null);
            if (request.Terminal)
            {
                MoveTerminal(target, terminal, request.OperationId);
            }
            return new(request.OperationId, Written: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Reads a bounded technical envelope and at most8KiB inner record, rejecting links/growth/identity corruption.</summary>
    private static StoredRecord? ReadRecord(string path)
    {
        RejectReparse(path);
        if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > PrivateJournalProtocol.MaximumRequestBytes) throw new InvalidDataException("Unbounded private record.");
        byte[] bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Private record grew.");
        var record = JsonSerializer.Deserialize<StoredRecord>(bytes, Json) ?? throw new InvalidDataException("Empty private record.");
        if (record.Version != 1 || !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var operation) ||
            record.OperationId == Guid.Empty || record.OperationId != operation || record.Record is null ||
            Utf8.GetByteCount(record.Record) is < 1 or > PrivateJournalProtocol.MaximumRecordBytes)
            throw new InvalidDataException("Inconsistent private record envelope.");
        return record;
    }

    /// <summary>Completes a terminal file relocation, including after a crash between durable record replacement and move.</summary>
    private static void MoveTerminal(string activePath, string terminalRoot, Guid operation)
    {
        string name = operation.ToString("N") + ".json", bucket = Path.Combine(terminalRoot, name[..2]);
        EnsureDirectory(bucket); string target = Path.Combine(bucket, name); RejectReparse(target);
        File.Move(activePath, target, overwrite: false);
    }

    /// <summary>Creates only the trusted empty root, then restricts its permissions before publishing the literal ownership marker.</summary>
    private static void InitializeRoot(string root)
    {
        RejectAncestors(root);
        string marker = Path.Combine(root, ".docview-save-journal"); RejectReparse(marker);
        if (!Directory.Exists(root)) Directory.CreateDirectory(root);
        if (!File.Exists(marker))
        {
            if (Directory.EnumerateFileSystemEntries(root).Any()) throw new InvalidDataException("Cannot adopt nonempty journal root.");
            RestrictPermissions(root);
            try
            {
                using var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                stream.Write(Utf8.GetBytes(PrivateJournalProtocol.Marker)); stream.Flush(flushToDisk: true);
            }
            catch (IOException) when (File.Exists(marker)) { }
        }
        using var markerStream = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read);
        byte[] expected = Utf8.GetBytes(PrivateJournalProtocol.Marker);
        if (markerStream.Length != expected.Length) throw new InvalidDataException("Invalid journal ownership marker.");
        byte[] actual = new byte[expected.Length]; markerStream.ReadExactly(actual);
        if (!actual.AsSpan().SequenceEqual(expected)) throw new InvalidDataException("Invalid journal ownership marker.");
    }

    /// <summary>Sets permissions only on the newly adopted owned root; no machine/account/firewall changes.</summary>
    private static void RestrictPermissions(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = identity.User ?? throw new UnauthorizedAccessException("No current user identity.");
            var security = new DirectorySecurity(); security.SetAccessRuleProtection(true, false); security.SetOwner(user);
            foreach (var sid in new[] { user, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
                security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(root).SetAccessControl(security);
        }
        else File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Creates only a derived journal subdirectory; an existing redirect cannot become its storage target.</summary>
    private static void EnsureDirectory(string path) { RejectReparse(path); Directory.CreateDirectory(path); }
    /// <summary>Rejects redirected ancestors before marker adoption, preserving the configured per-user/fixture scope.</summary>
    private static void RejectAncestors(string root)
    {
        for (DirectoryInfo? directory = new(root); directory is not null; directory = directory.Parent) RejectReparse(directory.FullName);
    }
    /// <summary>Refuses redirected files/directories before read, overwrite, delete or terminal relocation.</summary>
    private static void RejectReparse(string path)
    {
        if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Private journal refuses redirected entries.");
    }
    private sealed class JournalConflictException : Exception;
    private sealed class JournalCapacityException : Exception;
    /// <summary>Technical envelope preserves terminal-location intent without knowing any domain phase or request values.</summary>
    private sealed record StoredRecord(Guid OperationId, string Record, bool Terminal, int Version = 1);
}
