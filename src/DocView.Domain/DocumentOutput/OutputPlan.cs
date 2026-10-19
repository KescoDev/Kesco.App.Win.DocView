using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Typed planning outcome; no failure is represented by a successful empty plan.</summary>
public enum OutputPlanStatus
{
    /// <summary>A metadata plan was produced; release must still recheck source and rights.</summary>
    Valid,
    /// <summary>Malformed, contradictory, duplicate, empty or unbounded draft.</summary>
    InvalidSelection,
    /// <summary>Source/name/facts or a mixed-rights selection needs explicit review.</summary>
    ReviewRequired,
    /// <summary>The chosen transport is denied for the complete selected set.</summary>
    RightsDenied,
    /// <summary>Exact request capability is unavailable or outside this slice's proven semantics.</summary>
    UnsupportedCapability
}

/// <summary>Safe refusal details, independent of document strings, OS exceptions or provider messages.</summary>
public enum OutputPlanIssue
{
    /// <summary>Success; there is no refusal diagnostic.</summary>
    None,
    /// <summary>Missing/default/unknown values or contradictory input.</summary>
    InvalidShape,
    /// <summary>A bounded metadata reservation was exceeded; nothing is silently truncated.</summary>
    CapacityExceeded,
    /// <summary>No selected file or no eligible page in a paged item.</summary>
    EmptyOutput,
    /// <summary>Repeated slot, source image, artifact, page or annotation identity.</summary>
    DuplicateIdentity,
    /// <summary>Unknown/excluded/out-of-range page or inconsistent graph.</summary>
    InvalidPage,
    /// <summary>Empty, nonfinite, off-page or multi-page fragment.</summary>
    InvalidFragment,
    /// <summary>Source changed, is unavailable or no longer matches the capture.</summary>
    SourceChanged,
    /// <summary>Current observations were absent, mismatched, unavailable or timed out.</summary>
    FactsUnavailable,
    /// <summary>Logical basename would encode a path or an empty/dot component.</summary>
    UnsafeLogicalName,
    /// <summary>Download has no reason of at least two nonpadding characters.</summary>
    ReasonRequired,
    /// <summary>One or more selected items has no chosen-transport authorization.</summary>
    TransportDenied,
    /// <summary>Allowed and denied items need explicit subset selection; none were silently removed.</summary>
    MixedRights,
    /// <summary>Adapter cannot handle the exact captured request.</summary>
    TransportUnsupported,
    /// <summary>A direct Email/Download fragment command is not yet source-backed.</summary>
    DirectFragmentUnsupported,
    /// <summary>Print rights were checked, but group filtering, copies and layout need the future B16 contract.</summary>
    PrintContractRequired
}

/// <summary>Validated output metadata for one selected image/file, preserving names and page order.</summary>
/// <remarks>Source resources/leases remain owned by Application. Original files have no format/pages;
/// paged items retain selected immutable page/annotation metadata. No renderer or release receipt is held.</remarks>
public sealed class OutputPlanItem
{
    internal OutputPlanItem(OutputSelectionItem selection, OutputItemFacts reviewedFacts, string basename,
        string extension, ImmutableArray<EditingPage> pages, ImmutableDictionary<Guid, EditingPageAnnotations> annotations)
    {
        ReviewedFacts = reviewedFacts; Name = selection.Name; LogicalBaseName = basename;
        Extension = extension; ContentKind = selection.ContentKind; Format = selection.Editing?.Format;
        PageChoice = selection.PageChoice; Fragment = selection.Fragment; Pages = pages; Annotations = annotations;
        Artifacts = selection.Artifacts;
    }

    /// <summary>Exact observation used during review, including source/version and independent rights.</summary>
    public OutputItemFacts ReviewedFacts { get; }
    /// <summary>Unmodified raw naming inputs; callers must not log these content strings.</summary>
    public OutputNameSelection Name { get; }
    /// <summary>Path-free logical basename; OS validity and collisions still belong to the destination adapter.</summary>
    public string LogicalBaseName { get; }
    /// <summary>Chosen enum spelling or exact original extension, without a leading dot.</summary>
    public string Extension { get; }
    /// <summary>Legacy concatenation, including an earlier extension already present in the raw basename.</summary>
    public string LogicalFileName => $"{LogicalBaseName}.{Extension}";
    /// <summary>Original local file versus paged encoding intent.</summary>
    public OutputContentKind ContentKind { get; }
    /// <summary>Explicit PDF/TIFF choice for paged output; null means original file.</summary>
    public EditingOutputFormat? Format { get; }
    /// <summary>Captured membership intent, retained even if All and Selected happen to yield the same pages.</summary>
    public OutputPageChoice PageChoice { get; }
    /// <summary>Explicit print fragment, separate from each page's existing persistent crop.</summary>
    public OutputFragment? Fragment { get; }
    /// <summary>Exact included pages in current edit order, with source indices and all output options preserved.</summary>
    public ImmutableArray<EditingPage> Pages { get; }
    /// <summary>Captured hydrated layer metadata for selected pages; absent rows retain lazy source ownership.</summary>
    public ImmutableDictionary<Guid, EditingPageAnnotations> Annotations { get; }
    /// <summary>Captured bounded artifact inspections used to validate source page indices; owns no artifact leases.</summary>
    public ImmutableArray<OutputArtifactFacts> Artifacts { get; }
}

/// <summary>Validated exact composition for future preparation; only OutputPlanBuilder can create it.</summary>
/// <remarks>Immutable and free of output effects. A valid plan is not an authorization receipt:
/// the future release owner must recheck source visibility, rights, options and resource leases.</remarks>
public sealed class OutputPlan
{
    internal OutputPlan(OutputTransport transport, string rawReason, ImmutableArray<OutputPlanItem> items)
    { Transport = transport; RawReason = rawReason; Items = items; }

    /// <summary>The operation whose rights were reviewed; not permission for another transport.</summary>
    public OutputTransport Transport { get; }
    /// <summary>Exact reason capture; later audit projection is a separate side effect.</summary>
    public string RawReason { get; }
    /// <summary>Exact selected composition in captured attachment order.</summary>
    public ImmutableArray<OutputPlanItem> Items { get; }
}

/// <summary>Mutually exclusive plan or typed refusal; constructors prevent success with a null/empty plan.</summary>
public sealed class OutputPlanResult
{
    private OutputPlanResult(OutputPlanStatus status, OutputPlanIssue issue, Guid? itemId, OutputPlan? plan)
    { Status = status; Issue = issue; ItemId = itemId; Plan = plan; }

    /// <summary>The category needed to decide whether to fix input, review, or report a denial/capability gap.</summary>
    public OutputPlanStatus Status { get; }
    /// <summary>Safe machine-readable detail, containing no raw content.</summary>
    public OutputPlanIssue Issue { get; }
    /// <summary>Optional stable selection slot that needs attention, never a filename.</summary>
    public Guid? ItemId { get; }
    /// <summary>Present only for Valid; caller still owns release checks and resource lifetime.</summary>
    public OutputPlan? Plan { get; }

    internal static OutputPlanResult Success(OutputPlan plan) => new(OutputPlanStatus.Valid, OutputPlanIssue.None, null, plan);

    /// <summary>Creates a typed failure without fabricated plan metadata; used also by Application facts-read classification.</summary>
    public static OutputPlanResult Refuse(OutputPlanStatus status, OutputPlanIssue issue, Guid? itemId = null)
    {
        if (!Enum.IsDefined(status) || status == OutputPlanStatus.Valid || !Enum.IsDefined(issue) ||
            issue == OutputPlanIssue.None || itemId == Guid.Empty)
            throw new ArgumentException("Invalid output refusal.");
        return new(status, issue, itemId, null);
    }
}
