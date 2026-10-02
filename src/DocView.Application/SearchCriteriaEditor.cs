using DocView.Domain;

namespace DocView.Application;

/// <summary>One immutable original flat XML option exposed to the portable criterion editor.</summary>
/// <param name="Index">Zero-based position, valid only for the exact XML snapshot it came from.</param>
/// <param name="Name">Legacy contract name; unknown names remain visible and removable explicitly.</param>
/// <param name="Attributes">Owned read-only original attributes, including unrecognized metadata.</param>
/// <param name="Fixed">Legacy fixed=true prevents editing/removal/clear without changing external restrictions.</param>
public sealed record SearchEditorOption(int Index, string Name, IReadOnlyDictionary<string, string> Attributes, bool Fixed);

/// <summary>Bounded original source and option snapshots; opening the editor never normalizes or executes XML.</summary>
public sealed record SearchEditorDocument(string Xml, IReadOnlyList<SearchEditorOption> Options)
{
    /// <summary>Original root metadata, including groupIndex; selection display must not normalize stored XML on opening.</summary>
    public IReadOnlyDictionary<string, string> RootAttributes { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}

/// <summary>Selection outcome with the exact unchanged source on conflict/no-op; contains no persistence side effects.</summary>
public sealed record SearchEditorSelection(SearchEditorDocument Document, SearchSelectionProblem Problem, string? ProblemCondition);

/// <summary>Pure XML editing boundary used by the queued MVVM editor, with no persistence or UI dependency.</summary>
/// <remarks>Each call owns its temporary XML tree. Preserve unknown options/attributes and fixed restrictions.
/// Parsing/serialization is bounded; the caller schedules CPU work and awaits it. Returned XML is a draft,
/// never permission to skip invalid criteria or execute an unrestricted search.</remarks>
public interface ISearchCriteriaEditor
{
    /// <summary>Reads a safe flat Options envelope without repairing or modifying original source text.</summary>
    SearchEditorDocument Read(string xml);
    /// <summary>Changes only the explicit category selection (0–7), preserving fixed conditions and all other root metadata.</summary>
    SearchEditorDocument SelectCategory(string xml, int categoryId);
    /// <summary>Applies the whole audited checkbox transition including dependencies/Separate or returns its unchanged source.</summary>
    /// <remarks>Fixed nodes are protected for all dependent mutations. Unknown options and root metadata survive.
    /// Activating a criterion precedes its child editor; cancelling that child does not undo activation.</remarks>
    SearchEditorSelection SetSelected(string xml, string name, bool selected);
    /// <summary>Adds an option or patches only supplied attributes on one nonfixed original position.</summary>
    SearchEditorDocument Apply(string xml, int? index, string name, IReadOnlyDictionary<string, string> attributes);
    /// <summary>Explicitly removes one nonfixed option; unknown options are removed only by this explicit action.</summary>
    SearchEditorDocument Remove(string xml, int index);
    /// <summary>Clears editable criteria while retaining every fixed restriction and its original attributes.</summary>
    SearchEditorDocument Clear(string xml);
}
