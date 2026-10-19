using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Локальные профили отображения пользователя ОС с ограниченным JSON и асинхронной атомарной заменой файла.</summary>
/// <remarks>Composition supplies the current user's configuration path, optionally a TEMP simulator fixture.
/// This adapter owns each stream and temporary file; caller serializes writes. No registry import, DB access,
/// retries or background tasks. A five-second deadline bounds I/O; profile/schema validation is local JSON only.</remarks>
public sealed class JsonWorkspaceDisplayStore(string filePath) : IWorkspaceDisplayStore
{
    private readonly string path = Path.GetFullPath(filePath);
    private const int MaximumBytes = 65536;
    private sealed record Snapshot(int Version, WorkspaceLayoutPreference Layout, Profile[] Profiles, DocumentLinkDisplayPreference? Links = null,
        LastImageViewport? LastViewport = null, Profile? UnifiedProfile = null);
    private sealed record Profile(DocumentListStyle Style, DocumentSortTerm[] Sort, DocumentColumnPreference[] Columns);

    /// <inheritdoc />
    public async Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,4096,FileOptions.Asynchronous);
            if(stream.Length>MaximumBytes)throw new InvalidDataException("Display profile exceeds size limit.");
            byte[] bytes=new byte[MaximumBytes+1];int count=0;
            while(count<bytes.Length)
            {int read=await stream.ReadAsync(bytes.AsMemory(count),deadline.Token).ConfigureAwait(false);if(read==0)break;count+=read;}
            if(count>MaximumBytes)throw new InvalidDataException("Display profile exceeds size limit.");
            var data=JsonSerializer.Deserialize<Snapshot>(bytes.AsSpan(0,count))??throw new InvalidDataException("Missing display profile.");
            if(data.Version!=1||data.Profiles is null||data.Profiles.Any(x=>x is null||x.Sort is null||x.Columns is null))
                throw new InvalidDataException("Unknown display profile format.");
            var result=new WorkspaceDisplayPreferences(data.Layout,Array.AsReadOnly(data.Profiles.Select(x=>
                new DocumentListProfile(x.Style,new(x.Sort),Array.AsReadOnly(x.Columns))).ToArray()),data.Links)
                { LastViewport = data.LastViewport, UnifiedProfile = data.UnifiedProfile is { } unified
                    ? new(unified.Style, new(unified.Sort ?? throw new InvalidDataException("Missing unified sort.")),
                        Array.AsReadOnly(unified.Columns ?? throw new InvalidDataException("Missing unified columns."))) : null };result.Validate();return result;
        }
        catch(FileNotFoundException){token.ThrowIfCancellationRequested();return WorkspaceDisplayPreferences.Default;}
        catch(DirectoryNotFoundException){token.ThrowIfCancellationRequested();return WorkspaceDisplayPreferences.Default;}
        catch(JsonException error){throw new InvalidDataException("Invalid display profile JSON.",error);}
    }
    /// <inheritdoc />
    public async Task WriteAsync(WorkspaceDisplayPreferences preferences,CancellationToken token)
    {
        preferences.Validate();using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(5));
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1,preferences.Layout,preferences.Profiles.Select(x=>
            new Profile(x.Style,x.Sort.Terms.ToArray(),x.Columns.ToArray())).ToArray(),preferences.Links,preferences.LastViewport,
            preferences.UnifiedProfile is { } unified ? new(unified.Style, unified.Sort.Terms.ToArray(), unified.Columns.ToArray()) : null));
        if(bytes.Length>MaximumBytes)throw new InvalidDataException("Display profile exceeds size limit.");
        string directory=Path.GetDirectoryName(path)!;Directory.CreateDirectory(directory);string temporary=Path.Combine(directory,".display-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.Asynchronous))
            {await stream.WriteAsync(bytes,deadline.Token).ConfigureAwait(false);await stream.FlushAsync(deadline.Token).ConfigureAwait(false);}
            deadline.Token.ThrowIfCancellationRequested();File.Move(temporary,path,true);
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
