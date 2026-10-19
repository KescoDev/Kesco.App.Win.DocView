using DocView.Domain;

namespace DocView.Application;

/// <summary>Original image-to-document identity lookup, read-only and separate from access authorization.</summary>
public interface ILegacyLaunchTargetReader
{
    /// <summary>Resolves the actual original image row; missing/unauthorized images return null.</summary>
    Task<int?> ReadImageDocumentIdAsync(int imageId, CancellationToken token);
}

/// <summary>Preserves source image-ID precedence, then reauthorizes the actual document in its Document context.</summary>
public sealed class LegacyLaunchTargetService(ILegacyLaunchTargetReader images,
    Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read)
{
    /// <summary>Never assumes Work membership or treats command identities as a permission grant.</summary>
    public async Task<(DocumentReadContext Context, int DocumentId)> ResolveAsync(OpenDocumentLaunch request, CancellationToken token)
    {
        request.Validate();
        int? id = request.ImageId is > 0 ? await images.ReadImageDocumentIdAsync(request.ImageId.Value, token) : request.DocumentId;
        if (id is not > 0) throw new LegacyLaunchException("LaunchImageUnavailable");
        var context = new DocumentNodeContext(id.Value);
        var details = await read(context, id.Value, token);
        if (details?.DocumentId != id.Value) throw new LegacyLaunchException("LaunchDocumentUnavailable");
        return (context, id.Value);
    }
}
