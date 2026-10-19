using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Владелец непрозрачного отдельного каталога только файловой системы; предметная проверка и реальные полномочия сохранения остаются вне рабочего процесса.</summary>
/// <remarks>One private framed exchange under a cross-process exclusive lock. Parent owns process deadlines.
/// Flush precedes same-directory CAS publication; unknown responses never authorize replay or cleanup.
/// Reads/writes are bounded to two MiB. This command initializes neither codecs nor GPU/native DB state.</remarks>
internal static class PrivateStandCatalogHost
{
    private const string MarkerName = ".docview-save-simulator-catalog";
    // Private stdio only, never HTML: avoid six-byte JSON escaping of '+' in bounded base64 frames.
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Принимает одни конечные данные и конец потока, выдаёт только совпадающее закрытое подтверждение или замкнутый код ошибки.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid requestId = Guid.Empty;
        PrivateStandCatalogReply reply;
        try
        {
            input.ReadExactly(prefix); int count = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (count is < 1 or > PrivateStandCatalogProtocol.MaximumMessageBytes) return 3;
            byte[] bytes = new byte[count]; input.ReadExactly(bytes);
            var request = JsonSerializer.Deserialize<PrivateStandCatalogRequest>(bytes, Json) ?? throw new InvalidDataException();
            PrivateStandCatalogProtocol.Validate(request); requestId = request.RequestId;
            if (input.ReadByte() != -1) throw new InvalidDataException("Trailing private catalog command.");
            reply = Execute(request);
        }
        catch (CatalogConflictException) { reply = new(requestId, Error: "Conflict"); }
        catch (CatalogCapacityException) { reply = new(requestId, Error: "Capacity"); }
        catch (UnauthorizedAccessException) { reply = new(requestId, Error: "AccessDenied"); }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException or FormatException)
        { reply = new(requestId, Error: "IntegrityViolation"); }
        catch { reply = new(requestId, Error: "CatalogIOFailed"); }
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(reply, Json);
            if (bytes.Length > PrivateStandCatalogProtocol.MaximumMessageBytes) return 4;
            BinaryPrimitives.WriteInt32LittleEndian(prefix, bytes.Length); output.Write(prefix); output.Write(bytes); output.Flush(); return 0;
        }
        catch { return 4; }
    }

    /// <summary>Читает или условно публикует непрозрачные байты под владением закрытыми корнем, отметкой и блокировкой.</summary>
    private static PrivateStandCatalogReply Execute(PrivateStandCatalogRequest request)
    {
        string root = PrivateStandCatalogProtocol.ValidateRoot(request.Root);
        PrivateOwnedFileScope.Initialize(root, MarkerName, PrivateStandCatalogProtocol.Marker);
        using var marker = new FileStream(Path.Combine(root, MarkerName), FileMode.Open, FileAccess.Read, FileShare.Read);
        string lockPath = Path.Combine(root, ".catalog-lock"); PrivateOwnedFileScope.RejectReparse(lockPath);
        using var lease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string target = Path.Combine(root, "catalog.bin");
        var before = Read(target); string? hash = before is null ? null : Convert.ToHexString(SHA256.HashData(before));
        if (request.Action == "Read") return new(request.RequestId, before is null ? null : Convert.ToBase64String(before), hash);
        if (!string.Equals(hash, request.ExpectedSha256, StringComparison.OrdinalIgnoreCase)) throw new CatalogConflictException();
        CheckTemporaryCapacity(root);
        byte[] payload = PrivateStandCatalogProtocol.DecodePayload(request.PayloadBase64!);
        byte[] afterDigest = SHA256.HashData(payload); string afterHash = Convert.ToHexString(afterDigest);
        string temporary = Path.Combine(root, "catalog." + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
            { created = true; stream.Write(payload); stream.Flush(flushToDisk: true); }
            PrivateOwnedFileScope.RejectReparse(target); File.Move(temporary, target, overwrite: before is not null);
            byte[] actual = Read(target) ?? throw new InvalidDataException("Catalog publication unavailable.");
            if (actual.Length != payload.Length || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(actual), afterDigest))
                throw new InvalidDataException("Catalog publication changed.");
            return new(request.RequestId, Sha256: afterHash, Written: true);
        }
        finally
        {
            // Только исключительный CreateNew этого вызова даёт временное владение; другие прерванные файлы остаются нетронутыми.
            if (created && File.Exists(temporary)) { PrivateOwnedFileScope.RejectReparse(temporary); File.Delete(temporary); }
        }
    }

    /// <summary>Читает полный ограниченный закрытый снимок без выдачи заимствованного потока и перехода по перенаправлениям.</summary>
    private static byte[]? Read(string path)
    {
        PrivateOwnedFileScope.RejectReparse(path); if (!File.Exists(path)) return null;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > PrivateStandCatalogProtocol.MaximumPayloadBytes) throw new InvalidDataException("Invalid private catalog length.");
        byte[] bytes = new byte[checked((int)input.Length)]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Private catalog grew during observation.");
        return bytes;
    }

    /// <summary>Отклоняет неограниченное прерванное хранение; не очищает подтверждения и не принимает неизвестные записи во владение.</summary>
    private static void CheckTemporaryCapacity(string root)
    {
        int temporaryCount = 0, count = 0;
        foreach (string path in Directory.EnumerateFileSystemEntries(root))
        {
            if (++count > PrivateStandCatalogProtocol.MaximumTemporaryFiles + 3) throw new CatalogCapacityException();
            PrivateOwnedFileScope.RejectReparse(path); string name = Path.GetFileName(path);
            if (name is MarkerName or ".catalog-lock" or "catalog.bin") continue;
            if (name.Length != 44 || !name.StartsWith("catalog.", StringComparison.Ordinal) || !name.EndsWith(".tmp", StringComparison.Ordinal) ||
                !Guid.TryParseExact(name[8..^4], "N", out var id) || id == Guid.Empty || Directory.Exists(path))
                throw new InvalidDataException("Unknown private catalog entry.");
            if (++temporaryCount >= PrivateStandCatalogProtocol.MaximumTemporaryFiles) throw new CatalogCapacityException();
            if (new FileInfo(path).Length > PrivateStandCatalogProtocol.MaximumPayloadBytes)
                throw new InvalidDataException("Unbounded interrupted private catalog file.");
        }
    }

    private sealed class CatalogConflictException : Exception;
    private sealed class CatalogCapacityException : Exception;
}
