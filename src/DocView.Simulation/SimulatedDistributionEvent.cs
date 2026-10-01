using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Synthetic visible image-log row for search contract tests; no real email, printer or fax is invoked.</summary>
/// <remarks>Successful/Outgoing filter fax events only, matching the existing combined log view.
/// Caller supplies visibility; the simulator does not reproduce production ACLs or database collation.</remarks>
public sealed record SimulatedDistributionEvent(int DocumentId, int ImageId, ImageDistributionChannel Channel,
    int? EmployeeId, DateTime? At, string Destination, bool Successful = true, bool Outgoing = true);

/// <summary>In-memory counterpart of distribution predicates, including same-image/same-channel employee conjunction.</summary>
internal sealed class SimulatedDistributionMatcher(ImageDistributionCriterion criterion)
{
    private readonly string? pattern = criterion.Destination.Length == 0 ? null : PreparePattern(criterion.Destination, criterion.ContainsText);

    /// <summary>Evaluates one visible document snapshot; absence of a matching event satisfies the negative criterion.</summary>
    internal bool Matches(IReadOnlyList<SimulatedDistributionEvent> events)
    {
        bool positive = events.GroupBy(x => x.ImageId).Any(image =>
            new[] { ImageDistributionChannel.Email, ImageDistributionChannel.Download, ImageDistributionChannel.Print, ImageDistributionChannel.Fax }
            .Where(channel => criterion.Channels.HasFlag(channel)).Any(channel =>
            {
                var matching = image.Where(e => e.Channel == channel &&
                    (channel != ImageDistributionChannel.Fax || e.Successful && e.Outgoing) &&
                    (!criterion.From.HasValue || e.At >= criterion.From) && (!criterion.Until.HasValue || e.At < criterion.Until) &&
                    (pattern is null || Like(e.Destination, pattern))).ToArray();
                return criterion.Employees.Count == 0 ? matching.Length > 0 : criterion.EveryEmployee
                    ? criterion.Employees.All(id => matching.Any(e => e.EmployeeId == id))
                    : matching.Any(e => e.EmployeeId.HasValue && criterion.Employees.Contains(e.EmployeeId.Value));
            }));
        return criterion.Negated ? !positive : positive;
    }

    /// <summary>Emulates fn_ReplaceKeySymbols → fn_SplitWords and the SpreadOutWhere override (not generic TextOption).</summary>
    /// <remarks>Those legacy functions strip bracket escapes; residual percent/underscore remain wildcards.
    /// This preserves the existing text contract rather than silently replacing it with literal substring matching.</remarks>
    private static string PreparePattern(string raw, bool contains)
    {
        string value = raw.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Replace('\u00a0', ' ')
            .Replace("[", "[[]").Replace("_", "[_]").Replace("%", "[%]");
        if (value.Length > 4000) value = value[..4000];
        const string separators = "'\"`(){}[]/\\.,;:!?@&$";
        value = new string(value.Select(c => separators.Contains(c) ? ' ' : c).ToArray());
        value = string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (contains ? "%" : "") + value + "%";
    }

    /// <summary>Bounded-allocation percent/underscore matching for synthetic ASCII/Cyrillic fixtures; not a collation emulator.</summary>
    private static bool Like(string text, string mask)
    {
        int position = 0, part = 0, star = -1, retry = 0;
        while (position < text.Length)
        {
            if (part < mask.Length && mask[part] != '%' && (mask[part] == '_' || char.ToUpperInvariant(mask[part]) == char.ToUpperInvariant(text[position])))
            { position++; part++; }
            else if (part < mask.Length && mask[part] == '%') { star = part++; retry = position; }
            else if (star >= 0) { part = star + 1; position = ++retry; }
            else return false;
        }
        while (part < mask.Length && mask[part] == '%') part++;
        return part == mask.Length;
    }
}
