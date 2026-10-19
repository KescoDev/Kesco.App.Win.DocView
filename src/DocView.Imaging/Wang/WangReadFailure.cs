using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Creates content-free read/render refusal facts; never authorizes skipping an annotation.</summary>
internal static class WangReadFailure
{
    internal static UnsupportedDocumentFeaturesException Refuse(string stage, string reason, string? feature = null,
        WangAnnotationMark? mark = null, int? codePage = null, long? expected = null, long? actual = null) =>
        new() { Diagnostic = new(stage, reason, feature, expected, actual, mark?.Ordinal, mark?.Attributes?.Kind, codePage) };
}
