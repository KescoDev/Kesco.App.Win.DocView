using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class DocumentSavePageSelectionViewModel
{
    /// <summary>Finite free-entry metadata limit; a visual adapter also sets its text input maximum to this value.</summary>
    public const int MaximumMultipleTextCharacters = DocumentEditingState.MaximumPages * 8;

    /// <summary>Parses positive one-based comma/range input atomically, preserving duplicate/overlap union in linear time.</summary>
    /// <remarks>DIV-129 rejects source clipping/ignored invalid terms. A difference array bounds work to input
    /// length plus captured pages, even with thousands of repeated full-document intervals. No regex backtracking,
    /// intermediate expanded range lists, changed raw input or later page-number reinterpretation.</remarks>
    private bool TryParseMultiple(string text, out ImmutableArray<Guid> result)
    {
        result = [];
        if (string.IsNullOrWhiteSpace(text)) return true;
        var coverage = new int[included.Length + 1];
        var remaining = text.AsSpan();
        while (true)
        {
            int comma = remaining.IndexOf(',');
            var term = (comma < 0 ? remaining : remaining[..comma]).Trim();
            int hyphen = term.IndexOf('-');
            int first, last;
            if (hyphen < 0)
            {
                if (!int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out first)) return false;
                last = first;
            }
            else
            {
                if (term[(hyphen + 1)..].Contains('-') ||
                    !int.TryParse(term[..hyphen].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out first) ||
                    !int.TryParse(term[(hyphen + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out last)) return false;
            }
            if (first < 1 || last < first || last > included.Length) return false;
            coverage[first - 1]++; coverage[last]--;
            if (comma < 0) break;
            remaining = remaining[(comma + 1)..];
        }
        var chosen = ImmutableArray.CreateBuilder<Guid>(); int active = 0;
        for (int index = 0; index < included.Length; index++)
        { active += coverage[index]; if (active > 0) chosen.Add(included[index]); }
        result = chosen.ToImmutable(); return true;
    }

    /// <summary>Produces the source-style compact one-based range display for an explicit stable-ID selection.</summary>
    private string FormatMultiple()
    {
        var selected = multiple.ToHashSet(); var text = new StringBuilder(); int start = -1;
        for (int index = 0; index <= included.Length; index++)
        {
            bool chosen = index < included.Length && selected.Contains(included[index]);
            if (chosen && start < 0) start = index;
            if (chosen || start < 0) continue;
            if (text.Length > 0) text.Append(',');
            text.Append((start + 1).ToString(CultureInfo.InvariantCulture));
            if (index - 1 != start) text.Append('-').Append(index.ToString(CultureInfo.InvariantCulture));
            start = -1;
        }
        return text.ToString();
    }
}
