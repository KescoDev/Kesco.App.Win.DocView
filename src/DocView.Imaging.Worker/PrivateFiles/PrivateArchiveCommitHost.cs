using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Изолированная публикация неизменного файла стенда с устойчивым точным владением, отдельная от реального SQL и кодеков.</summary>
/// <remarks>Parent owns finite process deadlines. One shared artifact lock and held stand marker protect all source/
/// target IO and ledger updates. Interrupted copies are retained, never resumed automatically. Canonical files survive
/// preparation/stage cleanup; only explicit exact ledger deletion may remove them. No document metadata/checkpoint.</remarks>
internal static class PrivateArchiveCommitHost
{
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <summary>Принимает ограниченный скалярный пакет stdin и конец потока; выдаёт замкнутые подтверждения без путей и текста исключений.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid operation = Guid.Empty;
        PrivateArchiveCommitReply reply;
        try
        {
            input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (count is < 1 or > PrivateArchiveCommitProtocol.MaximumMessageBytes) return 3;
            byte[] bytes = new byte[count]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateArchiveCommitRequest>(bytes, Json) ?? throw new InvalidDataException();
            PrivateArchiveCommitProtocol.Validate(request); operation = request.OperationId;
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing canonical command.");
            reply = Execute(request);
        }
        catch (CommitConflictException) { reply = new(operation, Error: "Conflict"); }
        catch (CommitIncompleteException) { reply = new(operation, Error: "Incomplete"); }
        catch (CommitCapacityException) { reply = new(operation, Error: "Capacity"); }
        catch (UnauthorizedAccessException) { reply = new(operation, Error: "AccessDenied"); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException)
        { reply = new(operation, Error: "IntegrityViolation"); }
        catch { reply = new(operation, Error: "CommitIOFailed"); }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
            if (bytes.Length > PrivateArchiveCommitProtocol.MaximumMessageBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush(); return 0;
        }
        catch { return 4; }
    }

    /// <summary>Публикует, наблюдает и удаляет только точный файл операции на стенде с общим устойчивым удержанием артефакта.</summary>
    private static PrivateArchiveCommitReply Execute(PrivateArchiveCommitRequest request)
    {
        string root = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot);
        string stand = PrivateArchiveStageProtocol.ValidateStandRoot(request.StandRoot);
        PrivateOwnedFileScope.Initialize(root, ".docview-save-artifacts", PrivateSaveArtifactProtocol.Marker);
        string lockPath = Path.Combine(root, ".artifact-lock"); PrivateOwnedFileScope.RejectReparse(lockPath);
        using var rootLease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string records = Path.Combine(root, "Commits"); PrivateOwnedFileScope.EnsureDirectory(records);
        string recordPath = Path.Combine(records, request.OperationId.ToString("N") + ".json");
        var current = ReadRecord(recordPath);
        string rootHash = PrivateArchiveStageHost.RootFingerprint(stand);
        if (current is not null && (current.RootSha256 != rootHash || current.ArchiveId != request.ArchiveId ||
            current.StageToken != request.StageToken || current.Artifact != request.Artifact)) throw new CommitConflictException();
        if (current is null && request.Action == "Delete") return new(request.OperationId, Removed: true);
        if (current is null && request.Action == "Read") throw new CommitIncompleteException();
        using var marker = PrivateArchiveStageHost.OpenStandMarker(stand);
        PrivateOwnedFileScope.EnsureDirectory(Path.Combine(stand, "Saved"));
        string target = PrivateArchiveCommitProtocol.Resolve(stand, request.OperationId, request.Artifact);
        PrivateOwnedFileScope.RejectReparse(target);
        if (current is not null)
        {
            if (request.Action == "Delete")
            {
                if (!current.FileCreated && (File.Exists(target) || Directory.Exists(target))) throw new CommitIncompleteException();
                File.Delete(target); File.Delete(recordPath); return new(request.OperationId, Removed: true);
            }
            if (current.State != "Sealed") throw new CommitIncompleteException();
            VerifiedArtifactFiles.Verify(target, current.Artifact); return new(request.OperationId, Sealed: true);
        }
        CheckCapacity(records, request.Artifact);
        string source = PrivateArchiveStageHost.RequireSealedStage(root, stand, request.ArchiveId, request.OperationId,
            request.StageToken, request.Artifact);
        current = new(request.OperationId, request.ArchiveId, rootHash, request.StageToken, request.Artifact, "Copying", false);
        WriteRecord(recordPath, current, overwrite: false);
        VerifiedArtifactFiles.Copy(source, target, current.Artifact, () =>
        {
            current = current with { FileCreated = true }; WriteRecord(recordPath, current, overwrite: true);
        });
        VerifiedArtifactFiles.Verify(target, current.Artifact);
        WriteRecord(recordPath, current with { State = "Sealed" }, overwrite: true);
        return new(request.OperationId, Sealed: true);
    }

    /// <summary>Закрепляет точное защищённое владение и доступ чтения окончательного файла для независимой проверки средствами формата.</summary>
    /// <remarks>Transfers root/marker/file leases to the caller; the inspector checks length/hash/pages once
    /// while these leases stay held. Ownership validation alone never confirms content or document rights.</remarks>
    internal static CanonicalReadLease OpenForProbe(PrivateArchiveCommitRequest request)
    {
        PrivateArchiveCommitProtocol.Validate(request);
        if (request.Action != "Read") throw new ArgumentException("Only canonical observation may open a native probe.");
        FileStream? rootLease = null, marker = null, guard = null; bool transferred = false;
        try
        {
            string root = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot);
            string stand = PrivateArchiveStageProtocol.ValidateStandRoot(request.StandRoot);
            PrivateOwnedFileScope.Initialize(root, ".docview-save-artifacts", PrivateSaveArtifactProtocol.Marker);
            string lockPath = Path.Combine(root, ".artifact-lock"); PrivateOwnedFileScope.RejectReparse(lockPath);
            rootLease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            string records = Path.Combine(root, "Commits"); PrivateOwnedFileScope.RejectReparse(records);
            var current = ReadRecord(Path.Combine(records, request.OperationId.ToString("N") + ".json"));
            if (current is null || current.State != "Sealed") throw new OwnedCanonicalReadException("Incomplete");
            if (current.RootSha256 != PrivateArchiveStageHost.RootFingerprint(stand) || current.ArchiveId != request.ArchiveId ||
                current.StageToken != request.StageToken || current.Artifact != request.Artifact) throw new OwnedCanonicalReadException("Conflict");
            marker = PrivateArchiveStageHost.OpenStandMarker(stand);
            string path = PrivateArchiveCommitProtocol.Resolve(stand, request.OperationId, request.Artifact);
            PrivateOwnedFileScope.RejectReparse(path);
            guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (guard.Length != current.Artifact.Bytes) throw new InvalidDataException("Canonical length differs from sealed ownership.");
            var result = new CanonicalReadLease(path, rootLease, marker, guard); transferred = true; return result;
        }
        finally { if (!transferred) { guard?.Dispose(); marker?.Dispose(); rootLease?.Dispose(); } }
    }

    /// <summary>Резервирует байты окончательного дискового хранения без очистки частичного и завершённого владения.</summary>
    private static void CheckCapacity(string records, PrivateSaveArtifactDescriptor artifact)
    {
        if (Directory.EnumerateFileSystemEntries(records).Take(2 * PrivateSaveArtifactProtocol.MaximumOperations + 1).Count() >
            2 * PrivateSaveArtifactProtocol.MaximumOperations) throw new CommitCapacityException();
        var paths = Directory.EnumerateFiles(records, "*.json").Take(PrivateSaveArtifactProtocol.MaximumOperations + 1).ToArray();
        if (paths.Length >= PrivateSaveArtifactProtocol.MaximumOperations) throw new CommitCapacityException();
        long reserved = 0;
        foreach (string path in paths) reserved = checked(reserved + (ReadRecord(path) ?? throw new InvalidDataException()).Artifact.Bytes);
        if (reserved > PrivateSaveArtifactProtocol.MaximumRetainedBytes - artifact.Bytes) throw new CommitCapacityException();
    }

    /// <summary>Читает ограниченное владение, привязанное к корню; неверные метаданные не дают физического доступа и удаления файла.</summary>
    private static CommitRecord? ReadRecord(string path)
    {
        PrivateOwnedFileScope.RejectReparse(path); if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Invalid canonical record size.");
        byte[] bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Canonical record changed during read.");
        var record = JsonSerializer.Deserialize<CommitRecord>(bytes, Json) ?? throw new InvalidDataException();
        if (record.Version != 1 || record.OperationId == Guid.Empty || record.StageToken == Guid.Empty || record.ArchiveId <= 0 ||
            record.RootSha256 is null || record.RootSha256.Length != 64 || record.RootSha256.Any(value => !char.IsAsciiHexDigit(value)) ||
            record.State is not ("Copying" or "Sealed") || record.State == "Sealed" && !record.FileCreated ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) || id != record.OperationId)
            throw new InvalidDataException("Invalid canonical ownership.");
        PrivateSaveArtifactProtocol.ValidateDescriptor(record.Artifact); return record;
    }

    /// <summary>Сбрасывает полные технические метаданные на носитель до условной публикации в том же каталоге под общей блокировкой.</summary>
    private static void WriteRecord(string target, CommitRecord record, bool overwrite)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        if (bytes.Length > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded canonical record.");
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
            { output.Write(bytes); output.Flush(flushToDisk: true); }
            PrivateOwnedFileScope.RejectReparse(target); File.Move(temporary, target, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Только закрытое скалярное владение содержимым; идентичность и свойства БД и повторно исполнимые запросы отсутствуют.</summary>
    private sealed record CommitRecord(Guid OperationId, int ArchiveId, string RootSha256, Guid StageToken,
        PrivateSaveArtifactDescriptor Artifact, string State, bool FileCreated, int Version = 1);
    private sealed class CommitConflictException : Exception;
    private sealed class CommitIncompleteException : Exception;
    private sealed class CommitCapacityException : Exception;
}

/// <summary>Удерживает точное чтение окончательного файла во владении рабочего процесса; декодеры формата заимствуют Path до гарантированного освобождения.</summary>
internal sealed class CanonicalReadLease(string path, FileStream rootLease, FileStream marker, FileStream guard) : IDisposable
{
    /// <summary>Доверенный закрытый путь; не аргумент командной строки, запись журнала и квитанция полномочий документа.</summary>
    internal string Path { get; } = path;
    /// <summary>Освобождает доступ чтения окончательного файла до блокировки отметки и владения корнем; содержимое не создаёт и не удаляет.</summary>
    public void Dispose() { guard.Dispose(); marker.Dispose(); rootLease.Dispose(); }
}

/// <summary>Ошибка владения из замкнутого набора без закрытых пути, записи и исходного сообщения исключения.</summary>
internal sealed class OwnedCanonicalReadException(string code) : IOException("Canonical ownership observation failed.")
{
    internal string Code { get; } = code;
}
