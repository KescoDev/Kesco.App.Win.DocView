using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One authorized synthetic image's stored metadata; only Tiff/Pdf formats are valid storage facts.</summary>
/// <remarks>Does not own a file, bitmap or decoder. SizeBytes is the recorded compressed file size.</remarks>
public sealed record SimulatedImageMetadata(int StorageId, int SizeBytes, int Pages, StoredImageFormatSelection Format);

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
        return (storageId, image) =>
        {
            if (!storages.All(x => x.storage.StorageId == 0 ? storageId > 0 : x.ids!.Contains(storageId))) return false;
            if (ranges.Length == 0 && formats.Length == 0) return true;
            if (image is null) throw new InvalidOperationException("Missing synthetic image metadata.");
            return ranges.All(x => x.Matches(x.Measurement == ImageMeasurement.SizeBytes ? image.SizeBytes : image.Pages)) &&
                formats.All(x => x.Selection == StoredImageFormatSelection.Any || x.Selection == image.Format);
        };
    }
}
