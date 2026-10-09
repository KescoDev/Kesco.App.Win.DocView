using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class ArchiveImageDiskOutput
{
    /// <inheritdoc />
    public async Task<ImmutableArray<ArchiveDiskOutputChoice>> ReadRelatedChoicesAsync(ImmutableArray<int> documentIds, CancellationToken token)
    {
        if (documentIds.IsDefaultOrEmpty || documentIds.Length > 16 || documentIds.Distinct().Count() != documentIds.Length)
            throw new ArgumentException("Explicit bounded related roots required.");
        await operation.WaitAsync(token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (links is null || submitted || choices.IsDefault || documentIds.Any(id => !choices.Any(choice => choice.Image.DocumentId == id)))
                throw new InvalidOperationException("Related capture unavailable.");
            var added = ImmutableArray.CreateBuilder<ArchiveDiskOutputChoice>();
            var seen = choices.Select(choice => choice.Image.DocumentId).ToHashSet();
            int nodes = 0;
            foreach (int documentId in documentIds)
            {
                var root = choices.First(choice => choice.Image.DocumentId == documentId);
                foreach (var direction in new[] { CatalogLinkDirection.Bases, CatalogLinkDirection.Results })
                {
                    var groups = new Queue<DocumentLinkNodeKey?>(); groups.Enqueue(null);
                    var visited = new HashSet<DocumentLinkNodeKey>();
                    while (groups.TryDequeue(out var group))
                    {
                        int offset = 0;
                        while (true)
                        {
                            var page = await links.ReadLinkTreeAsync(root.Origin, documentId, direction, group,
                                new DocumentLinkViewPreferences(), new PageRequest(offset, 32), deadline.Token).ConfigureAwait(false);
                            if (page.Items.Count > 32 || page.HasMore && page.Items.Count == 0 || (nodes += page.Items.Count) > 256)
                                throw new DocumentContentException("Слишком много связанных документов. Уточните выбор.");
                            foreach (var node in page.Items)
                            {
                                if (!visited.Add(node.Key)) throw new DocumentContentException("Список связей изменился. Откройте выбор заново.");
                                if (node.Key.Kind is DocumentLinkNodeKind.Field or DocumentLinkNodeKind.Type)
                                {
                                    if (group is not null || node.DocumentId is not null)
                                        throw new InvalidDataException("Invalid related grouping.");
                                    groups.Enqueue(node.Key); continue;
                                }
                                if (node.Key.Kind != DocumentLinkNodeKind.Document || node.DocumentId is not > 0 || node.HasChildren)
                                    throw new InvalidDataException("Invalid related document.");
                                if (!seen.Add(node.DocumentId.Value)) continue;
                                if (seen.Count > 16) throw new DocumentContentException("Выберите не более 16 документов за одно сохранение.");
                                var relatedOrigin = new DocumentNodeContext(documentId, direction);
                                var before = await properties.ReadAsync(relatedOrigin, node.DocumentId.Value, deadline.Token).ConfigureAwait(false);
                                var catalog = await content.ReadAsync(relatedOrigin, node.DocumentId.Value, deadline.Token).ConfigureAwait(false);
                                var after = await properties.ReadAsync(relatedOrigin, node.DocumentId.Value, deadline.Token).ConfigureAwait(false);
                                if (before is null || after is null || catalog is null || before.ActorId != employeeId || !before.HasSameRevision(after))
                                    throw new DocumentContentException("Связанный документ недоступен или изменился.");
                                if (catalog.DocumentId != node.DocumentId || catalog.Images.Any(image => image.DocumentId != node.DocumentId || image.ImageId <= 0) ||
                                    catalog.Images.Select(image => image.ImageId).Distinct().Count() != catalog.Images.Count)
                                    throw new InvalidDataException("Invalid related image inventory.");
                                if (catalog.Images.Count > 16 - choices.Length - added.Count)
                                    throw new DocumentContentException("Выберите не более 16 изображений за одно сохранение.");
                                foreach (var image in catalog.Images) added.Add(new(Guid.NewGuid(), relatedOrigin, image, catalog.MainImageId, after));
                            }
                            if (!page.HasMore) break;
                            offset += page.Items.Count;
                        }
                    }
                }
            }
            deadline.Token.ThrowIfCancellationRequested();
            var result = added.ToImmutable();
            choices = choices.AddRange(result);
            return result;
        }
        finally { operation.Release(); }
    }
}
