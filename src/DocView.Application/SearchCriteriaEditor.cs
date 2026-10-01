namespace DocView.Application;

/// <summary>One immutable original flat XML option exposed to the portable criterion editor.</summary>
/// <param name="Index">Zero-based position, valid only for the exact XML snapshot it came from.</param>
/// <param name="Name">Legacy contract name; unknown names remain visible and removable explicitly.</param>
/// <param name="Attributes">Owned read-only original attributes, including unrecognized metadata.</param>
/// <param name="Fixed">Legacy fixed=true prevents editing/removal/clear without changing external restrictions.</param>
public sealed record SearchEditorOption(int Index, string Name, IReadOnlyDictionary<string, string> Attributes, bool Fixed);

/// <summary>Bounded original source and option snapshots; opening the editor never normalizes or executes XML.</summary>
public sealed record SearchEditorDocument(string Xml, IReadOnlyList<SearchEditorOption> Options);

/// <summary>Pure XML editing boundary used by the queued MVC editor, with no persistence or UI dependency.</summary>
/// <remarks>Each call owns its temporary XML tree. Preserve unknown options/attributes and fixed restrictions.
/// Parsing/serialization is bounded; the caller schedules CPU work and awaits it. Returned XML is a draft,
/// never permission to skip invalid criteria or execute an unrestricted search.</remarks>
public interface ISearchCriteriaEditor
{
    /// <summary>Reads a safe flat Options envelope without repairing or modifying original source text.</summary>
    SearchEditorDocument Read(string xml);
    /// <summary>Adds an option or patches only supplied attributes on one nonfixed original position.</summary>
    SearchEditorDocument Apply(string xml, int? index, string name, IReadOnlyDictionary<string, string> attributes);
    /// <summary>Explicitly removes one nonfixed option; unknown options are removed only by this explicit action.</summary>
    SearchEditorDocument Remove(string xml, int index);
    /// <summary>Clears editable criteria while retaining every fixed restriction and its original attributes.</summary>
    SearchEditorDocument Clear(string xml);
}
