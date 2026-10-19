using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Явное промежуточное размещение реального или стендового Temp только в файловой системе с исходным закрытым устойчивым владением.</summary>
/// <remarks>The parent owns finite process deadlines. One shared private-artifact lock reserves source and
/// ledger until copy/verification closes. Interrupted operations are observed or explicitly cleaned, never replayed.
/// Stand mode requires a marked test archive; native mode requires existing configured roots and never writes
/// a canonical image. Success verifies only physical owned bytes, never SQL or save completion.</remarks>
internal static class PrivateArchiveStageHost
{
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <summary>Принимает одну ограниченную закрытую команду и конец потока; не выдаёт исходное исключение и диагностику файловой системы.</summary>
    internal static int Run(bool native = false)
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid operation = Guid.Empty;
        PrivateArchiveStageReply reply;
        try
        {
            input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (count is < 1 or > PrivateArchiveStageProtocol.MaximumMessageBytes) return 3;
            byte[] bytes = new byte[count]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateArchiveStageRequest>(bytes, Json) ?? throw new InvalidDataException();
            if (native) PrivateArchiveStageProtocol.ValidateNative(request); else PrivateArchiveStageProtocol.Validate(request);
            operation = request.OperationId;
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing staging command.");
            reply = Execute(request, native);
        }
        catch (StageConflictException) { reply = new(operation, Guid.Empty, Error: "Conflict"); }
        catch (StageIncompleteException) { reply = new(operation, Guid.Empty, Error: "Incomplete"); }
        catch (StageCapacityException) { reply = new(operation, Guid.Empty, Error: "Capacity"); }
        catch (UnauthorizedAccessException error) { reply = new(operation, Guid.Empty, Error: "AccessDenied") { FileFailureHResult = WorkerFileFailure.Capture(error) }; }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException)
        { reply = new(operation, Guid.Empty, Error: "IntegrityViolation"); }
        catch (Exception error) { reply = new(operation, Guid.Empty, Error: "StageIOFailed") { FileFailureHResult = WorkerFileFailure.Capture(error) }; }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
            if (bytes.Length > PrivateArchiveStageProtocol.MaximumMessageBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush(); return 0;
        }
        catch { return 4; }
    }

    /// <summary>Связывает владение с точным настроенным корнем до обращения к Temp-файлу, включая очистку после перезапуска.</summary>
    private static PrivateArchiveStageReply Execute(PrivateArchiveStageRequest request, bool native)
    {
        string root = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot);
        string stand = native ? PrivateArchiveStageProtocol.ValidateNativeRoot(request.StandRoot) : PrivateArchiveStageProtocol.ValidateStandRoot(request.StandRoot);
        PrivateOwnedFileScope.Initialize(root, ".docview-save-artifacts", PrivateSaveArtifactProtocol.Marker);
        string lockPath = Path.Combine(root, ".artifact-lock"); PrivateOwnedFileScope.RejectReparse(lockPath);
        using var rootLease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string records = Path.Combine(root, "Stages"); PrivateOwnedFileScope.EnsureDirectory(records);
        string recordPath = Path.Combine(records, request.OperationId.ToString("N") + ".json");
        string rootHash = RootFingerprint(stand); var current = ReadRecord(recordPath);
        if (current is not null && (current.Native != native || current.RootSha256 != rootHash || current.ArchiveId != request.ArchiveId ||
            request.Artifact is not null && current.Artifact != request.Artifact)) throw new StageConflictException();
        // Отсутствие записи владения не разрешает удаление назначения и не требует обращения к недоступному общему ресурсу.
        if (request.Action == "Delete" && current is null) return new(request.OperationId, Guid.Empty, Removed: true);
        if (request.Action == "Read" && current is null) throw new StageIncompleteException();
        using var markerLease = native ? null : OpenStandMarker(stand);
        if (native)
        {
            PrivateOwnedFileScope.RejectAncestors(stand);
            if (!Directory.Exists(stand)) throw new StageIncompleteException();
        }
        if (request.Action == "Inspect")
        {
            if (!native || current is null || current.State != "Sealed" || !current.FileCreated) throw new StageIncompleteException();
            _ = PrivateSaveArtifactHost.RequireSealedPath(root, request.OperationId, current.Artifact);
            string saved = PrivateArchiveStageProtocol.ResolveNativeImage(stand, request.ImageId!.Value, current.Artifact);
            PrivateOwnedFileScope.RejectAncestors(Path.GetDirectoryName(saved)!); PrivateOwnedFileScope.RejectReparse(saved);
            VerifiedArtifactFiles.Verify(saved, current.Artifact);
            return new(request.OperationId, current.StageToken, Sealed: true);
        }
        string temp = Path.Combine(stand, "Temp"); PrivateOwnedFileScope.EnsureDirectory(temp);
        if (current is not null)
        {
            string existing = native ? PrivateArchiveStageProtocol.ResolveNative(stand, current.StageToken, current.Artifact) : PrivateArchiveStageProtocol.Resolve(stand, current.StageToken, current.Artifact);
            PrivateOwnedFileScope.RejectReparse(existing);
            if (request.Action == "Delete")
            {
                if (!current.FileCreated && (File.Exists(existing) || Directory.Exists(existing))) throw new StageIncompleteException();
                if (native && File.Exists(existing))
                {
                    if (current.State != "Sealed") throw new StageIncompleteException();
                    VerifiedArtifactFiles.Verify(existing, current.Artifact);
                }
                File.Delete(existing); File.Delete(recordPath);
                return new(request.OperationId, current.StageToken, Removed: true);
            }
            if (current.State != "Sealed") throw new StageIncompleteException();
            VerifiedArtifactFiles.Verify(existing, current.Artifact);
            return new(request.OperationId, current.StageToken, Sealed: true);
        }
        CheckCapacity(records, request.Artifact!);
        string source = PrivateSaveArtifactHost.RequireSealedPath(root, request.OperationId, request.Artifact!);
        current = new(request.OperationId, request.ArchiveId, rootHash, Guid.NewGuid(), request.Artifact!, "Copying", false, Native: native);
        WriteRecord(recordPath, current, overwrite: false);
        string destination = native ? PrivateArchiveStageProtocol.ResolveNative(stand, current.StageToken, current.Artifact) : PrivateArchiveStageProtocol.Resolve(stand, current.StageToken, current.Artifact);
        PrivateOwnedFileScope.RejectReparse(destination);
        VerifiedArtifactFiles.Copy(source, destination, current.Artifact, () =>
        {
            current = current with { FileCreated = true }; WriteRecord(recordPath, current, overwrite: true);
        });
        VerifiedArtifactFiles.Verify(destination, current.Artifact);
        WriteRecord(recordPath, current with { State = "Sealed" }, overwrite: true);
        return new(request.OperationId, current.StageToken, Sealed: true);
    }

    /// <summary>Проверяет подготовленную отметку SMB без принятия каталога во владение и изменения прав общего ресурса и NTFS.</summary>
    /// <remarks>The returned stream is owned by Execute until all stand IO closes. TEMP fixtures may be adopted
    /// only when empty; their independent marker/ACL does not grant authority over the legacy fixture archive.</remarks>
    internal static FileStream OpenStandMarker(string stand)
    {
        PrivateOwnedFileScope.RejectAncestors(stand);
        bool smb = PrivateArchiveStageProtocol.IsSmbStand(stand);
        string name = smb ? ".docview-smb-stand" : ".docview-save-stand";
        string value = smb ? PrivateArchiveStageProtocol.SmbMarker : PrivateArchiveStageProtocol.FixtureMarker;
        if (!smb) PrivateOwnedFileScope.Initialize(stand, name, value);
        string marker = Path.Combine(stand, name); PrivateOwnedFileScope.RejectReparse(marker);
        var input = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            byte[] expected = Encoding.UTF8.GetBytes(value);
            if (input.Length != expected.Length) throw new InvalidDataException("Invalid stand marker.");
            byte[] actual = new byte[expected.Length]; input.ReadExactly(actual);
            if (!actual.AsSpan().SequenceEqual(expected)) throw new InvalidDataException("Invalid stand marker.");
            return input;
        }
        catch { input.Dispose(); throw; }
    }

    /// <summary>Различает изменения настроенных корней, включая локальные и UNC-псевдонимы, без сохранения закрытых строк путей.</summary>
    internal static string RootFingerprint(string root) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root)));

    /// <summary>Ограничивает новые допуски без очистки незавершённого владения и блокирования точного наблюдения и очистки.</summary>
    private static void CheckCapacity(string records, PrivateSaveArtifactDescriptor candidate)
    {
        if (Directory.EnumerateFileSystemEntries(records).Take(2 * PrivateSaveArtifactProtocol.MaximumOperations + 1).Count() >
            2 * PrivateSaveArtifactProtocol.MaximumOperations) throw new StageCapacityException();
        var paths = Directory.EnumerateFiles(records, "*.json").Take(PrivateSaveArtifactProtocol.MaximumOperations + 1).ToArray();
        if (paths.Length >= PrivateSaveArtifactProtocol.MaximumOperations) throw new StageCapacityException();
        long reserved = 0;
        foreach (string path in paths) reserved = checked(reserved + (ReadRecord(path) ?? throw new InvalidDataException()).Artifact.Bytes);
        if (reserved > PrivateSaveArtifactProtocol.MaximumRetainedBytes - candidate.Bytes) throw new StageCapacityException();
    }

    /// <summary>Читает ограниченное подтверждение точной идентичности; неверная запись не разрешает копирование, наблюдение и удаление.</summary>
    private static StageRecord? ReadRecord(string path)
    {
        PrivateOwnedFileScope.RejectReparse(path); if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Invalid staging record size.");
        byte[] bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Staging record changed during read.");
        var record = JsonSerializer.Deserialize<StageRecord>(bytes, Json) ?? throw new InvalidDataException();
        if (record.Version != 1 || record.OperationId == Guid.Empty || record.StageToken == Guid.Empty || record.ArchiveId <= 0 ||
            record.RootSha256 is null || record.RootSha256.Length != 64 || record.RootSha256.Any(x => !char.IsAsciiHexDigit(x)) ||
            record.State is not ("Copying" or "Sealed") || record.State == "Sealed" && !record.FileCreated ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) || id != record.OperationId)
            throw new InvalidDataException("Invalid staging ownership record.");
        PrivateSaveArtifactProtocol.ValidateDescriptor(record.Artifact); return record;
    }

    /// <summary>Сбрасывает метаданные на носитель до публикации в том же каталоге под общей блокировкой владения.</summary>
    private static void WriteRecord(string target, StageRecord record, bool overwrite)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        if (bytes.Length > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded staging record.");
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
            { output.Write(bytes); output.Flush(flushToDisk: true); }
            PrivateOwnedFileScope.RejectReparse(target); File.Move(temporary, target, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Закрытое владение промежуточным файлом без персональных данных; не кодирует и не восстанавливает серверную команду сохранения.</summary>
    private sealed record StageRecord(Guid OperationId, int ArchiveId, string RootSha256, Guid StageToken,
        PrivateSaveArtifactDescriptor Artifact, string State, bool FileCreated, int Version = 1, bool Native = false);

    /// <summary>Проверяет точное защищённое промежуточное содержимое для неизменной публикации стенда; вызывающая сторона удерживает общую блокировку артефакта и отметку стенда.</summary>
    /// <remarks>No re-copy/retry or new lease is acquired. The returned path is borrowed under that caller's
    /// lock until all source reads close; malformed/missing/changed ownership cannot become a canonical file.</remarks>
    internal static string RequireSealedStage(string privateRoot, string standRoot, int archiveId, Guid operationId,
        Guid stageToken, PrivateSaveArtifactDescriptor artifact)
    {
        var record = ReadRecord(Path.Combine(privateRoot, "Stages", operationId.ToString("N") + ".json"));
        if (record is null || record.Native || record.OperationId != operationId || record.ArchiveId != archiveId ||
            record.RootSha256 != RootFingerprint(standRoot) || record.StageToken != stageToken || record.Artifact != artifact ||
            record.State != "Sealed" || !record.FileCreated) throw new InvalidDataException("Unconfirmed stand source ownership.");
        string source = PrivateArchiveStageProtocol.Resolve(standRoot, stageToken, artifact);
        VerifiedArtifactFiles.Verify(source, artifact); return source;
    }
    private sealed class StageConflictException : Exception;
    private sealed class StageIncompleteException : Exception;
    private sealed class StageCapacityException : Exception;
}
