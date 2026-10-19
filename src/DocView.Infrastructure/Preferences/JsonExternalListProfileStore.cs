using System.Text.Json;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Ограниченные локальные настройки текущего пользователя Windows по источникам; атомарная запись имеет уникальные собственные временные файлы.</summary>
public sealed class JsonExternalListProfileStore(string directory) : IExternalListProfileStore
{
    private readonly string root = Path.GetFullPath(directory);
    private const int MaximumBytes = 16384;
    private sealed record Snapshot(int Version, ExternalListProfile Profile);
    /// <inheritdoc />
    public async Task<ExternalListProfile?> ReadAsync(LegacyWorkspaceContext context, CancellationToken token)
    {
        string path = PathFor(context);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous);
            byte[] buffer = new byte[MaximumBytes + 1]; int count = 0;
            while (count < buffer.Length) { int length = await stream.ReadAsync(buffer.AsMemory(count), deadline.Token).ConfigureAwait(false); if (length == 0) break; count += length; }
            if (count > MaximumBytes) throw new InvalidDataException("External list profile exceeds capacity.");
            var value = JsonSerializer.Deserialize<Snapshot>(buffer.AsSpan(0, count));
            if (value is null || value.Version != 1 || value.Profile is null || value.Profile.Context != context) throw new InvalidDataException("External list profile source mismatch.");
            value.Profile.Validate(); return value.Profile;
        }
        catch (FileNotFoundException) { token.ThrowIfCancellationRequested(); return null; }
        catch (DirectoryNotFoundException) { token.ThrowIfCancellationRequested(); return null; }
        catch (JsonException error) { throw new InvalidDataException("Invalid external list profile JSON.", error); }
    }
    /// <inheritdoc />
    public async Task WriteAsync(ExternalListProfile profile, CancellationToken token)
    {
        profile.Validate(); string path = PathFor(profile.Context);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(5));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1, profile));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("External list profile exceeds capacity.");
        Directory.CreateDirectory(root); string temporary = Path.Combine(root, ".external-columns-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            { await stream.WriteAsync(bytes, deadline.Token).ConfigureAwait(false); await stream.FlushAsync(deadline.Token).ConfigureAwait(false); }
            deadline.Token.ThrowIfCancellationRequested(); File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private string PathFor(LegacyWorkspaceContext context)
    {
        if (context is not (LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut or LegacyWorkspaceContext.Scaner or LegacyWorkspaceContext.SystemFolder))
            throw new ArgumentException("Unsupported external source.", nameof(context));
        return Path.Combine(root, "external-columns-" + ((int)context).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
    }
}
