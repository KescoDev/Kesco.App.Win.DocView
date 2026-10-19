using System.Text.Json;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Ограниченное JSON-хранилище MessageOnEndSign пользователя; первоначальный импорт прежнего профиля выполняется отдельно.</summary>
/// <remarks>Composition owns this adapter until all chooser tasks finish. A semaphore permits one file operation;
/// callers own their cancellable tasks. Native file open/rename metadata have no asynchronous filesystem API,
/// so the bounded operation begins on a worker, with genuine asynchronous stream I/O for contents. No UI waits,
/// timers, unbounded workers or network paths are discovered. Temporary files are owned and removed on failure.</remarks>
public sealed class JsonSignaturePreferencesStore(string filePath) : ISignaturePreferencesStore, IDisposable
{
    private readonly string path = Path.GetFullPath(filePath);
    // Protects one file replacement/read and temporary-file ownership, not arbitrary application state.
    private readonly SemaphoreSlim operation = new(1, 1);
    private sealed record Snapshot(int Version, bool MessageOnEndSign);
    /// <inheritdoc />
    public Task<bool> ReadMessageOnEndSignAsync(CancellationToken token) => Run(async ct =>
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous);
            if (stream.Length > 4096) throw new InvalidDataException("Signature preferences exceed size limit.");
            byte[] buffer = new byte[4097]; int count = 0;
            while (count < buffer.Length) { int read = await stream.ReadAsync(buffer.AsMemory(count), ct).ConfigureAwait(false); if (read == 0) break; count += read; }
            if (count > 4096) throw new InvalidDataException("Signature preferences exceed size limit.");
            var snapshot = JsonSerializer.Deserialize<Snapshot>(buffer.AsSpan(0, count));
            if (snapshot is null || snapshot.Version != 1) throw new InvalidDataException("Unknown signature preference format.");
            return snapshot.MessageOnEndSign;
        }
        catch (FileNotFoundException) { ct.ThrowIfCancellationRequested(); return false; }
        catch (DirectoryNotFoundException) { ct.ThrowIfCancellationRequested(); return false; }
    }, token);
    /// <inheritdoc />
    public Task WriteMessageOnEndSignAsync(bool value, CancellationToken token) => Run(async ct =>
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1, value));
        string directory = Path.GetDirectoryName(path)!; Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, ".signature-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            { await stream.WriteAsync(bytes, ct).ConfigureAwait(false); await stream.FlushAsync(ct).ConfigureAwait(false); }
            ct.ThrowIfCancellationRequested(); File.Move(temporary, path, true); return true;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }, token);
    private async Task<T> Run<T>(Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        await operation.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => action(token), token).ConfigureAwait(false); }
        finally { operation.Release(); }
    }
    /// <summary>Вызывается сборкой зависимостей только после завершения всех принятых операций выбора.</summary>
    public void Dispose() => operation.Dispose();
}
