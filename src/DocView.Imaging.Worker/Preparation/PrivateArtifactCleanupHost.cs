using System.Buffers.Binary;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Однократная очистка изолирована от интерфейса и владельца, чтобы зависший вызов файловой системы ограничивался внешним сроком процесса.</summary>
/// <remarks>Deletes one GUID-addressed private artifact, never its source or a directory tree. Parent owns this
/// process, exact workspace/target identity and a five-second deadline; repeated absent-file cleanup is harmless.</remarks>
internal static class PrivateArtifactCleanupHost
{
    /// <summary>Обрабатывает одну ограниченную закрытую цель и подтверждает удаление без выдачи имён файлов и системного текста ошибок.</summary>
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput();
        Console.SetError(TextWriter.Null); byte[] prefix = new byte[4]; Guid id = Guid.Empty;
        PrivateArtifactCleanupReply reply; int exit = 0;
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > SourcePreparationProtocol.MaximumRequestBytes) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            var request = JsonSerializer.Deserialize<PrivateArtifactCleanupRequest>(json) ?? throw new InvalidDataException();
            string target = PrivateArtifactCleanupProtocol.Resolve(request); id = request.ArtifactId;
            File.Delete(target); reply = new(id, true);
        }
        catch (DirectoryNotFoundException) when (id != Guid.Empty) { reply = new(id, true); }
        catch (Exception error) { reply = new(id, false, "CleanupFailed") { FileFailureHResult = WorkerFileFailure.Capture(error) }; exit = 4; }
        try
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(reply); BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length);
            output.Write(prefix); output.Write(json); output.Flush();
        }
        catch { return 4; }
        return exit;
    }
}
