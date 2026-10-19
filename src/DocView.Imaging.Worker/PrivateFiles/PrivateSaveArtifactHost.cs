using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Изолированные потоковая передача и принудительный сброс подготовленного артефакта на носитель без кодеков, интерфейса и БД.</summary>
/// <remarks>One command owns its handles and process-wide root lock. Copying precedes exclusive file creation,
/// independent physical hash precedes Sealed, and interrupted files remain available for exact reconciliation.
/// Parent supplies finite process deadlines and accepts only complete acknowledgement plus actual zero exit.</remarks>
internal static class PrivateSaveArtifactHost
{
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    /// <summary>Читает ограниченный пакет и конец потока; stdout содержит только закрытое подтверждение из замкнутого набора.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid operation = Guid.Empty, artifact = Guid.Empty;
        PrivateSaveArtifactReply reply;
        try
        {
            input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (count is < 1 or > PrivateSaveArtifactProtocol.MaximumMessageBytes) return 3;
            byte[] bytes = new byte[count]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateSaveArtifactRequest>(bytes, Json) ?? throw new InvalidDataException();
            PrivateSaveArtifactProtocol.Validate(request); operation = request.OperationId; artifact = request.Artifact?.ArtifactId ?? Guid.Empty;
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing private artifact command.");
            reply = Execute(request);
        }
        catch (ArtifactConflictException) { reply = new(operation, artifact, Error: "Conflict"); }
        catch (ArtifactIncompleteException) { reply = new(operation, artifact, Error: "Incomplete"); }
        catch (ArtifactCapacityException) { reply = new(operation, artifact, Error: "Capacity"); }
        catch (UnauthorizedAccessException) { reply = new(operation, artifact, Error: "AccessDenied"); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException)
        { reply = new(operation, artifact, Error: "IntegrityViolation"); }
        catch { reply = new(operation, artifact, Error: "ArtifactIOFailed"); }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply);
            if (bytes.Length > PrivateSaveArtifactProtocol.MaximumMessageBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush(); return 0;
        }
        catch { return 4; }
    }

    /// <summary>Последовательно выполняет точные операции собственных записей и файлов без рекурсивного обхода и автоматического повторения копирования.</summary>
    private static PrivateSaveArtifactReply Execute(PrivateSaveArtifactRequest request)
    {
        string root = PrivateSaveArtifactProtocol.ValidateRoot(request.Root);
        PrivateOwnedFileScope.Initialize(root, ".docview-save-artifacts", PrivateSaveArtifactProtocol.Marker);
        string lockPath = Path.Combine(root, ".artifact-lock"); PrivateOwnedFileScope.RejectReparse(lockPath);
        using var rootLease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string records = Path.Combine(root, "Records"), files = Path.Combine(root, "Files");
        PrivateOwnedFileScope.EnsureDirectory(records); PrivateOwnedFileScope.EnsureDirectory(files);
        string recordPath = Path.Combine(records, request.OperationId.ToString("N") + ".json");
        var current = ReadRecord(recordPath);
        if (current is not null && request.Artifact is not null && current.Artifact != request.Artifact) throw new ArtifactConflictException();
        if (request.Action == "Delete")
        {
            if (current is null) return new(request.OperationId, request.Artifact?.ArtifactId ?? Guid.Empty, Removed: true);
            string target = PrivateSaveArtifactProtocol.Resolve(root, current.OperationId, current.Artifact);
            PrivateOwnedFileScope.RejectReparse(target);
            if (!current.FileCreated && (File.Exists(target) || Directory.Exists(target))) throw new ArtifactIncompleteException();
            File.Delete(target); File.Delete(recordPath);
            return new(request.OperationId, current.Artifact.ArtifactId, Removed: true);
        }
        if (current is not null)
        {
            if (current.State != "Sealed") throw new ArtifactIncompleteException();
            VerifiedArtifactFiles.Verify(PrivateSaveArtifactProtocol.Resolve(root, current.OperationId, current.Artifact), current.Artifact);
            return new(request.OperationId, current.Artifact.ArtifactId, Sealed: true);
        }
        if (request.Action == "Read") throw new ArtifactIncompleteException();
        // Прерванная публикация записи может оставить небольшие собственные временные файлы. Ограничиваем новый допуск, сохраняя
        // точное чтение и очистку владельцем для освобождения места; неизвестные записи не удаляем автоматически.
        if (Directory.EnumerateFileSystemEntries(records).Take(2 * PrivateSaveArtifactProtocol.MaximumOperations + 1).Count() >
            2 * PrivateSaveArtifactProtocol.MaximumOperations ||
            Directory.EnumerateFileSystemEntries(files).Take(PrivateSaveArtifactProtocol.MaximumOperations + 1).Count() >
            PrivateSaveArtifactProtocol.MaximumOperations)
            throw new ArtifactCapacityException();
        var paths = Directory.EnumerateFiles(records, "*.json").Take(PrivateSaveArtifactProtocol.MaximumOperations + 1).ToArray();
        if (paths.Length >= PrivateSaveArtifactProtocol.MaximumOperations) throw new ArtifactCapacityException();
        long reserved = 0;
        foreach (string path in paths) reserved = checked(reserved + (ReadRecord(path) ?? throw new InvalidDataException()).Artifact.Bytes);
        var descriptor = request.Artifact!;
        if (reserved > PrivateSaveArtifactProtocol.MaximumRetainedBytes - descriptor.Bytes) throw new ArtifactCapacityException();
        current = new(request.OperationId, descriptor, "Copying", false);
        WriteRecord(recordPath, current, overwrite: false);
        string source = PrivateArtifactCleanupProtocol.Resolve(new(request.SourceWorkspace!, descriptor.ArtifactId, descriptor.Format));
        string destination = PrivateSaveArtifactProtocol.Resolve(root, request.OperationId, descriptor);
        PrivateOwnedFileScope.RejectAncestors(request.SourceWorkspace!); PrivateOwnedFileScope.RejectReparse(source);
        PrivateOwnedFileScope.RejectReparse(destination);
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), OperatingSystem.IsWindows() ?
            StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new InvalidDataException("Source aliases private target.");
        VerifiedArtifactFiles.Copy(source, destination, descriptor, () =>
        {
            // Исключительное создание известно, но должно стать долговременным до копирования или разрешения дальнейшей очистки.
            current = current with { FileCreated = true };
            WriteRecord(recordPath, current, overwrite: true);
        });
        VerifiedArtifactFiles.Verify(destination, descriptor);
        WriteRecord(recordPath, current with { State = "Sealed" }, overwrite: true);
        return new(request.OperationId, descriptor.ArtifactId, Sealed: true);
    }

    /// <summary>Определяет точный защищённый источник промежуточного размещения стенда, пока вызывающая сторона удерживает блокировку корня хранилища.</summary>
    /// <remarks>Used only by PrivateArchiveStageHost. The lock must stay held through its copy so private cleanup
    /// cannot remove the source. This check binds persisted ownership to the descriptor before any stand IO.</remarks>
    internal static string RequireSealedPath(string root, Guid operationId, PrivateSaveArtifactDescriptor expected)
    {
        string records = Path.Combine(root, "Records"), files = Path.Combine(root, "Files");
        PrivateOwnedFileScope.RejectReparse(records); PrivateOwnedFileScope.RejectReparse(files);
        var record = ReadRecord(Path.Combine(records, operationId.ToString("N") + ".json"));
        if (record is null || record.State != "Sealed" || record.Artifact != expected)
            throw new InvalidDataException("Exact sealed private source is required.");
        string source = PrivateSaveArtifactProtocol.Resolve(root, operationId, expected);
        VerifiedArtifactFiles.Verify(source, expected); return source;
    }

    /// <summary>Читает ограниченное скалярное владение и связывает его с именем файла GUID до разрешения очистки.</summary>
    private static StoredRecord? ReadRecord(string path)
    {
        PrivateOwnedFileScope.RejectReparse(path);
        if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Invalid private record size.");
        byte[] bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Private record changed during read.");
        var record = JsonSerializer.Deserialize<StoredRecord>(bytes, Json) ?? throw new InvalidDataException();
        if (record.Version != 1 || record.OperationId == Guid.Empty || record.State is not ("Copying" or "Sealed") ||
            record.State == "Sealed" && !record.FileCreated ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) || id != record.OperationId)
            throw new InvalidDataException("Invalid private record identity.");
        PrivateSaveArtifactProtocol.ValidateDescriptor(record.Artifact); return record;
    }

    /// <summary>Сбрасывает исключительно созданную временную запись на носитель до публикации в том же каталоге под блокировкой корня.</summary>
    private static void WriteRecord(string target, StoredRecord record, bool overwrite)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        if (bytes.Length > PrivateSaveArtifactProtocol.MaximumRecordBytes) throw new InvalidDataException("Unbounded private artifact record.");
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
            { output.Write(bytes); output.Flush(flushToDisk: true); }
            PrivateOwnedFileScope.RejectReparse(target); File.Move(temporary, target, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Оболочка владения без персональных данных; не повторяет исходный запрос сохранения и не делает вывод о серверном завершении.</summary>
    private sealed record StoredRecord(Guid OperationId, PrivateSaveArtifactDescriptor Artifact, string State, bool FileCreated, int Version = 1);
    private sealed class ArtifactConflictException : Exception;
    private sealed class ArtifactIncompleteException : Exception;
    private sealed class ArtifactCapacityException : Exception;
}
