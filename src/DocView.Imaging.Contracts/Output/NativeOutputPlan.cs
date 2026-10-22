using System.Collections.Immutable;

namespace DocView.Imaging.Contracts;

/// <summary>Private immutable native source facts; path/hash never enter presentation or operational logging.</summary>
/// <remarks>The enclosing provider lends a sealed artifact. This descriptor grants no access/save permission;
/// native preparation additionally rechecks bytes/hash/page count while holding a read guard.</remarks>
public sealed record NativeOutputSource(string FilePath, long ExpectedBytes, int ExpectedPages, string Sha256);

/// <summary>Explicit output-layer policy, separate from any viewer selection/group visibility.</summary>
public enum NativeAnnotationOutput
{
    /// <summary>Preserve retained source layers; modified appearance needs its own supported adapter.</summary>
    Keep,
    /// <summary>Explicit burn intent; unsupported until the complete appearance contract is implemented.</summary>
    Burn,
    /// <summary>Explicit current-authorized removal of all source layers, never a renderer fallback.</summary>
    Remove
}

/// <summary>One included PDF/TIFF output page referencing a captured private source, with no pixels or native ownership.</summary>
/// <remarks>Source selects the plan descriptor; Page retains original native geometry/index. Removed ordinals
/// must be explicit original identities. HasModifiedLayers prevents returning an unedited source as an edited
/// output; supported TIFF Wang patches/new records are separate bounded edit metadata with an explicit
/// codepage. PDF appearance/Burn and native Wang geometry changes remain separate capabilities. Output has
/// no view filter and explicit Remove carries no authoring edits.</remarks>
public sealed record NativeOutputPage(int Source, NativeEditingPage Page, PageRenderRegion Crop, int QuarterTurns,
    NativeAnnotationOutput Annotations = NativeAnnotationOutput.Keep, ImmutableArray<int> RemovedOrdinals = default,
    bool HasModifiedLayers = false, NativePixelColor Color = NativePixelColor.Preserve, ImmutableArray<NativeAnnotationEdit> Edits = default)
{
    /// <summary>Optional frozen external appearances; null means the original native behavior, including already baked editor inputs.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NativeExternalPageOverlays? ExternalOverlays { get; init; }
}

/// <summary>Worker-only included-page preparation into a caller-reserved exclusive private output path.</summary>
/// <remarks>Provider owns the parent deadline/job, source leases and every registered partial output. This
/// immutable plan is not an IPC frame by itself or an Application save request. Native content preservation
/// is separate from DB-stamp preparation, authority and B13 server publication.</remarks>
public sealed record NativeOutputPlan(ImmutableArray<NativeOutputSource> Sources, ImmutableArray<NativeOutputPage> Pages,
    string OutputPath, long MaximumBytes = SourcePreparationProtocol.MaximumSourceBytes, string Format = "PDF",
    int? SourceCodePage = null, int? FirstSaveUnixSeconds = null)
{
    /// <summary>Optional actual audit mark, written/read back before a finished receipt; grants no authority.</summary>
    public NativeArchiveReleaseMark? ReleaseMark { get; init; }
}

/// <summary>Physical private preparation evidence after closed-stream reopen, not a server/persistence receipt.</summary>
/// <remarks>The caller owns the prepared file and must retain cleanup ownership. Structural checks do not
/// establish every text/AP/resource fidelity property; stage tests and later accepted inspection do that.</remarks>
public sealed record PreparedNativeOutput(long Bytes, string Sha256, int PageCount, bool OriginalPassthrough,
    ImmutableArray<NativeEditingPage> Pages);
