using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходный поиск соответствия изображения документу только для чтения, отдельный от проверки разрешения доступа.</summary>
public interface ILegacyLaunchTargetReader
{
    /// <summary>Определяет фактическую исходную строку изображения; отсутствующие и неразрешённые изображения дают null.</summary>
    Task<int?> ReadImageDocumentIdAsync(int imageId, CancellationToken token);
}

/// <summary>Сохраняет исходный приоритет идентификатора изображения, затем заново проверяет доступ к фактическому документу в контексте Document.</summary>
public sealed class LegacyLaunchTargetService(ILegacyLaunchTargetReader images,
    Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read)
{
    /// <summary>Не предполагает принадлежность Work и не считает идентификаторы команд выдачей прав.</summary>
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
