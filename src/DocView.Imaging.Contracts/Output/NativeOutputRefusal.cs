namespace DocView.Imaging.Contracts;

/// <summary>Bounded native-output capability reasons; contains no path, payload or codec message.</summary>
public enum NativeOutputRefusal
{
    /// <summary>The older capability gate supplies no narrower classification.</summary>
    Unspecified,
    /// <summary>The legacy whole-bitmap conversion would exceed its per-page allocation bound.</summary>
    RasterPageBudget,
    /// <summary>The legacy retained PDF image graph would exceed its aggregate allocation bound.</summary>
    RasterDocumentBudget,
    /// <summary>A TIFF tag has no lossless admitted mapping to PDF.</summary>
    TiffMetadata,
    /// <summary>Physical density is missing or unsupported.</summary>
    PhysicalGeometry,
    /// <summary>The streaming path cannot discard or approximate retained layers.</summary>
    RetainedLayers,
    /// <summary>The bounded TIFF sample decoder cannot represent the source losslessly.</summary>
    TiffSamples,
    /// <summary>The private output byte or PDF object bound was reached.</summary>
    OutputCapacity
}
