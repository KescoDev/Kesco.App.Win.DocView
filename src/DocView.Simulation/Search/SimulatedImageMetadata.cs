using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One authorized synthetic image's stored metadata; only Tiff/Pdf formats are valid storage facts.</summary>
/// <remarks>Does not own a file, bitmap or decoder. SizeBytes is the recorded compressed file size.</remarks>
public sealed record SimulatedImageMetadata(int StorageId, int SizeBytes, int Pages, StoredImageFormatSelection Format,
    int Creator=0,int Editor=0,int StorageEditor=0,DateTime? Archived=null,DateTime? Modified=null,DateTime? StorageModified=null);

/// <summary>Builds same-image matchers once per search rather than resolving subtrees for every document.</summary>
internal static class SimulatedImageMetadataSearch
{
    /// <summary>Captures positive storage sets, inclusive ranges and formats; the returned predicate borrows immutable facts.</summary>
    internal static Func<int,SimulatedImageMetadata?,bool> Compile(IReadOnlyList<DocumentCriterion> criteria, SimulatedStorageCatalog? catalog)
    {
        var storages = criteria.OfType<ImageStorageCriterion>().Select(storage => (storage,
            ids: storage.StorageId == 0 ? null : storage.Descendants
                ? (catalog ?? throw new InvalidOperationException("Missing synthetic storage catalog.")).Resolve(storage)
                : new HashSet<int> { storage.StorageId })).ToArray();
        var ranges = criteria.OfType<ImageRangeCriterion>().ToArray();
        var formats = criteria.OfType<ImageFormatCriterion>().ToArray();
        var actors=criteria.OfType<ImageActorCriterion>().ToArray();
        var dates=criteria.OfType<ImageDateCriterion>().ToArray();
        return (storageId, image) =>
        {
            if (!storages.All(x => x.storage.StorageId == 0 ? storageId > 0 : x.ids!.Contains(storageId))) return false;
            if (ranges.Length == 0 && formats.Length == 0 && actors.Length == 0 && dates.Length == 0) return true;
            if (image is null) throw new InvalidOperationException("Missing synthetic image metadata.");
            return ranges.All(x => x.Matches(x.Measurement == ImageMeasurement.SizeBytes ? image.SizeBytes : image.Pages)) &&
                formats.All(x => x.Selection == StoredImageFormatSelection.Any || x.Selection == image.Format) &&
                actors.All(x=>x.Employees.Contains(x.Role switch { ImageActorRole.Creator=>image.Creator,ImageActorRole.Editor=>image.Editor,_=>image.StorageEditor })) &&
                dates.All(x=> { DateTime? value=x.Role switch { ImageDateRole.Archived=>image.Archived,ImageDateRole.Modified=>image.Modified,_=>image.StorageModified };
                    return x.Bounds.Missing?value is null:value.HasValue && (x.Bounds.From is null || value>=x.Bounds.From) && (x.Bounds.Until is null || value<x.Bounds.Until); });
        };
    }
}
