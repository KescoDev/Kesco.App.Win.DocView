using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Preserves legacy Image.Image correlation: all positive metadata conditions refer to the same image.</summary>
/// <remarks>Used only by SqlFoundSearchStore inside its existing transaction. Uses SQL2008R2 EXISTS,
/// fixed identifiers and integer parameters; catalog expansion is server-side, with no image-file access.</remarks>
internal static class ImageMetadataSearchSql
{
    /// <summary>Identifies predicates belonging to the same-image group; exclusion/distribution remain document predicates.</summary>
    internal static bool IsMember(DocumentCriterion criterion) => criterion is ImageRangeCriterion or ImageFormatCriterion or ImageStorageCriterion { Excluded: false };

    /// <summary>Compiles a nonempty closed group; each bound and format is a separate parameter.</summary>
    internal static string Compile(IReadOnlyList<DocumentCriterion> criteria, IDictionary<string,object?> parameters)
    {
        var conditions = new List<string>();
        for (int i = 0; i < criteria.Count; i++)
        {
            string key = "Image" + i;
            switch (criteria[i])
            {
                case ImageStorageCriterion storage:
                    conditions.Add(ImageStorageSearchSql.PositiveCondition(storage,key,parameters)); break;
                case ImageRangeCriterion range:
                    string column = range.Measurement == ImageMeasurement.SizeBytes ? "Размер" : "Страниц";
                    if (range.Minimum is { } min) { parameters[key+"Min"] = min; conditions.Add($"image.{column}>=@{key}Min"); }
                    if (range.Maximum is { } max) { parameters[key+"Max"] = max; conditions.Add($"image.{column}<=@{key}Max"); }
                    break;
                case ImageFormatCriterion format:
                    if (format.Selection != StoredImageFormatSelection.Any)
                    {
                        parameters[key] = format.Selection == StoredImageFormatSelection.Tiff ? "TIF" : "PDF";
                        conditions.Add($"image.ТипИзображения=@{key}");
                    }
                    break;
                default: throw new ArgumentException("Unsupported image metadata predicate.", nameof(criteria));
            }
        }
        return "EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image WHERE image.КодДокумента=d.КодДокумента" +
            (conditions.Count == 0 ? "" : " AND " + string.Join(" AND ",conditions)) + ")";
    }
}
