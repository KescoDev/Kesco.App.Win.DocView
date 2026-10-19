using System.Globalization;
using System.IO.Pipes;
using System.Security.Cryptography;
using DocView.Domain;

namespace DocView.Infrastructure;

internal sealed record NetworkOutputCommand(string Operation, string Directory = "", string Name = "", long Length = 0,
    DiskOutputCollisionIntent Collision = DiskOutputCollisionIntent.CopyName, int Probes = 4096,
    DiskOutputIssue Approval = DiskOutputIssue.None, bool LoseCommitReply = false);
internal sealed record NetworkOutputResponse(string Stage, DiskOutputIssue Issue = DiskOutputIssue.None,
    DiskOutputStatus Status = DiskOutputStatus.Failed, string Name = "", string Digest = "", int NativeErrorCode = 0);

/// <summary>Собственный помощник удалённого ввода-вывода; сетевые файловые вызовы, исходные байты и дескрипторы драйвера не обрабатываются в интерфейсе.</summary>
public static class NetworkDiskOutputWorker
{
    /// <summary>Закрытая точка входа каналов до обычной сборки приложения и SQL; задание и срок принадлежат родителю.</summary>
    public static async Task<int> RunAsync(string pipeName)
    {
        if (!OperatingSystem.IsWindows() || !pipeName.StartsWith("docview-network-output-", StringComparison.Ordinal)) return 2;
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        FileStream? writer = null, pin = null; string? staging = null, candidate = null;
        WindowsDiskOutputIdentity.Identity identity = default;
        bool hasStaging = false, committed = false, uncertain = false, resultSent = false; string digest = "";
        try
        {
            await pipe.ConnectAsync(lifetime.Token);
            var request = await NativePrintProtocol.ReadAsync<NetworkOutputCommand>(pipe, lifetime.Token);
            if (!ValidDirectory(request.Directory) || !Directory.Exists(request.Directory))
            { await Reply(new("refused", DiskOutputIssue.DestinationUnavailable)); return 0; }
            if (request.Operation == "validate") { await Reply(new("ready")); return 0; }
            if (request.Operation != "publish" || !ValidName(request.Name) || request.Length is <= 0 or > 2L * 1024 * 1024 * 1024 ||
                request.Probes is < 1 or > 4096 || !Enum.IsDefined(request.Collision)) return 2;
            staging = Path.Combine(request.Directory, ".docview-output-" + Guid.NewGuid().ToString("N") + ".tmp");
            writer = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            hasStaging = true; identity = WindowsDiskOutputIdentity.Read(writer.SafeFileHandle);
            await Reply(new("stream"));
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[65536]; long remaining = request.Length;
                while (remaining > 0)
                {
                    int count = (int)Math.Min(buffer.Length, remaining);
                    await pipe.ReadExactlyAsync(buffer.AsMemory(0, count), lifetime.Token);
                    await writer.WriteAsync(buffer.AsMemory(0, count), lifetime.Token);
                    hash.AppendData(buffer, 0, count); remaining -= count;
                }
                digest = Convert.ToHexString(hash.GetHashAndReset());
            }
            await writer.FlushAsync(lifetime.Token); await writer.DisposeAsync(); writer = null;
            pin = new(staging, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (WindowsDiskOutputIdentity.Read(pin.SafeFileHandle) != identity) throw new DiskOutputFilesystemException(DiskOutputIssue.ProtocolViolation);
            for (int probe = 0; probe < request.Probes; probe++)
            {
                lifetime.Token.ThrowIfCancellationRequested();
                string name = probe == 0 || request.Collision != DiskOutputCollisionIntent.CopyName ? request.Name :
                    Path.GetFileNameWithoutExtension(request.Name) + "_copy_" + probe.ToString(CultureInfo.InvariantCulture) + Path.GetExtension(request.Name);
                if (!ValidName(name)) { await Reply(new("result", DiskOutputIssue.UnsupportedName)); break; }
                candidate = Path.Combine(request.Directory, name);
                bool occupied = Occupied(candidate);
                if (occupied)
                {
                    if (request.Collision == DiskOutputCollisionIntent.CopyName) continue;
                    if (request.Collision == DiskOutputCollisionIntent.Skip) { await Reply(new("result", DiskOutputIssue.ExistingFileSkipped, DiskOutputStatus.Skipped)); break; }
                    if (request.Collision == DiskOutputCollisionIntent.Cancel) { await Reply(new("result", DiskOutputIssue.Cancelled, DiskOutputStatus.Cancelled)); break; }
                    if ((File.GetAttributes(candidate) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    { await Reply(new("result", DiskOutputIssue.UnsupportedCapability)); break; }
                    // MoveFileEx может вернуть отказ доступа для уже заблокированного назначения. Открытие с правом удаления
                    // даёт фактический код допуска совместного доступа или ACL без изменения и удаления назначения.
                    using var targetAdmission = WindowsNetworkOutputTargetGuard.Open(candidate);
                }
                await Reply(new("review", Name: name, Digest: digest));
                var approval = await NativePrintProtocol.ReadAsync<NetworkOutputCommand>(pipe, lifetime.Token);
                if (approval.Operation != "commit" || approval.Approval != DiskOutputIssue.None)
                { await Reply(new("result", approval.Approval == DiskOutputIssue.None ? DiskOutputIssue.ProtocolViolation : approval.Approval)); break; }
                try
                {
                    uncertain = true;
                    File.Move(staging, candidate, occupied && request.Collision == DiskOutputCollisionIntent.Replace);
                    hasStaging = false; committed = true; uncertain = false;
                    await Reply(request.LoseCommitReply ? new("result", DiskOutputIssue.PublicationUnconfirmed, DiskOutputStatus.Unknown) :
                        new("result", Status: DiskOutputStatus.Published, Name: name));
                    break;
                }
                catch (IOException error) when ((error.HResult & 0xffff) is 80 or 183)
                { uncertain = false; if (request.Collision != DiskOutputCollisionIntent.CopyName) { await Reply(new("result", DiskOutputIssue.DependencyFailure)); break; } }
                catch (Exception error)
                {
                    var issue = Classify(error);
                    uncertain = issue is DiskOutputIssue.DependencyFailure or DiskOutputIssue.DestinationUnavailable;
                    await Reply(uncertain ? new("result", DiskOutputIssue.PublicationUnconfirmed, DiskOutputStatus.Unknown, NativeErrorCode: Code(error)) : new("result", issue, NativeErrorCode: Code(error)));
                    break;
                }
            }
            if (!resultSent) await Reply(new("result", DiskOutputIssue.CollisionExhausted));
            // Один удерживаемый удалённый идентификатор переживает неизвестный ответ; сверка никогда не повторяет File.Move.
            while (true)
            {
                var command = await NativePrintProtocol.ReadAsync<NetworkOutputCommand>(pipe, lifetime.Token);
                if (command.Operation == "reconcile")
                {
                    if (candidate is not null && await SameFile(candidate))
                    { hasStaging = false; committed = true; uncertain = false; await Reply(new("result", Status: DiskOutputStatus.Published, Name: Path.GetFileName(candidate))); }
                    else if (staging is not null && await SameFile(staging))
                    { uncertain = false; await Reply(new("result", DiskOutputIssue.DependencyFailure)); }
                    else await Reply(new("result", DiskOutputIssue.PublicationUnconfirmed, DiskOutputStatus.Unknown));
                }
                else if (command.Operation == "release")
                {
                    if (uncertain) { await Reply(new("released", DiskOutputIssue.CleanupRequired)); continue; }
                    if (hasStaging) { WindowsDiskOutputIdentity.DeleteOwned(staging!, identity); hasStaging = false; }
                    if (pin is not null) { await pin.DisposeAsync(); pin = null; }
                    await Reply(new("released")); return 0;
                }
                else return 2;
            }
        }
        catch (Exception error)
        {
            // Обрыв родительского канала не оправдывает оставление известного собственного промежуточного файла до записи.
            if (pipe.IsConnected) try { await Reply(new("terminal", uncertain ? DiskOutputIssue.PublicationUnconfirmed : Classify(error), uncertain ? DiskOutputStatus.Unknown : DiskOutputStatus.Failed, NativeErrorCode: Code(error))); } catch { }
            return uncertain ? 3 : 0;
        }
        finally
        {
            if (writer is not null) await writer.DisposeAsync();
            if (hasStaging && !uncertain && !committed) WindowsDiskOutputIdentity.DeleteOwned(staging!, identity);
            if (pin is not null) await pin.DisposeAsync();
        }
        Task Reply(NetworkOutputResponse response)
        { if (response.Stage == "result") resultSent = true; return NativePrintProtocol.WriteAsync(pipe, response, lifetime.Token); }
        async Task<bool> SameFile(string path)
        {
            try
            {
                await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                return pin is not null && WindowsDiskOutputIdentity.Read(pin.SafeFileHandle) == identity && WindowsDiskOutputIdentity.Read(file.SafeFileHandle) == identity &&
                    Convert.ToHexString(await SHA256.HashDataAsync(file, lifetime.Token)) == digest;
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
    }
    internal static bool ValidDirectory(string directory) => Path.IsPathFullyQualified(directory) && directory.StartsWith("\\\\", StringComparison.Ordinal) &&
        !directory.StartsWith("\\\\?", StringComparison.Ordinal) && !directory.StartsWith("\\\\.", StringComparison.Ordinal) && directory.Length <= 2048 && !directory.Any(char.IsControl);
    internal static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !name.EndsWith('.') && !name.EndsWith(' ') && !new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Contains(name.Split('.')[0], StringComparer.OrdinalIgnoreCase) &&
        !(name.Split('.')[0].ToUpperInvariant() is var stem && stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9' or '¹' or '²' or '³');
    private static bool Occupied(string path) { try { _ = File.GetAttributes(path); return true; } catch (FileNotFoundException) { return false; } catch (DirectoryNotFoundException) { return false; } }
    internal static DiskOutputIssue Classify(Exception error) => error switch
    {
        DiskOutputFilesystemException typed => typed.Issue, UnauthorizedAccessException => DiskOutputIssue.AccessDenied,
        IOException when (error.HResult & 0xffff) is 32 or 33 => DiskOutputIssue.Locked,
        IOException when (error.HResult & 0xffff) == 5 => DiskOutputIssue.AccessDenied,
        IOException when (error.HResult & 0xffff) is 112 or 39 => DiskOutputIssue.DiskFull,
        FileNotFoundException or DirectoryNotFoundException => DiskOutputIssue.DestinationUnavailable,
        _ => DiskOutputIssue.DependencyFailure
    };
    private static int Code(Exception error) => error is DiskOutputFilesystemException typed ? typed.NativeErrorCode : error is IOException or UnauthorizedAccessException ? error.HResult & 0xffff : 0;
}
