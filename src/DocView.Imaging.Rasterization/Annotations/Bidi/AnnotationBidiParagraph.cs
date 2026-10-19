using System.Buffers;
using System.Globalization;
using System.Text;
using DocView.Imaging.Contracts;
using DocView.Imaging.Rasterization.BidiVendor;
using DocView.Imaging.Rasterization.BidiVendor.Utils;
using HarfBuzzSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>One immutable source paragraph's scalar levels and grapheme/script mapping for bounded line fitting.</summary>
/// <remarks>Created by AnnotationTextLayout off the UI thread. The managed bidi engine and its buffers are
/// operation-owned, never a retained text cache. Full paragraph context survives every measured line prefix;
/// L1 trailing reset and L2 visual run ordering apply only to the line view. HarfBuzz shapes each run with
/// explicit direction/script; source Unicode and native annotation metadata are never reversed or rewritten.</remarks>
internal sealed class AnnotationBidiParagraph
{
    private readonly string text;
    private readonly int[] starts;
    private readonly Directionality[] scalarTypes;
    private readonly sbyte[] scalarLevels;
    private readonly int[] scalarForGrapheme;
    private readonly Script[] scripts;

    /// <summary>Number of indivisible layout units; combining and supplementary sequences stay in their source grapheme.</summary>
    internal int Count => starts.Length;

    /// <summary>Resolves one admitted paragraph off the UI thread; cancellation discards its operation-owned arrays.</summary>
    internal AnnotationBidiParagraph(string text, AnnotationTextLayout.WorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); budget.Charge(text.Length);
        if (text.Length > AnnotationInspectionProtocol.MaximumTextCharacters)
            throw new NotSupportedException("Annotation paragraph length exceeded.");
        this.text = text; starts = StringInfo.ParseCombiningCharacters(text);
        var scalars = new List<int>(text.Length); var offsets = new List<int>(text.Length);
        for (int position = 0; position < text.Length;)
        {
            token.ThrowIfCancellationRequested();
            if (Rune.DecodeFromUtf16(text.AsSpan(position), out var rune, out int consumed) != OperationStatus.Done)
                throw new NotSupportedException("Malformed annotation Unicode.");
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control && rune.Value != '\t')
                throw new NotSupportedException("Unsupported annotation text control.");
            offsets.Add(position); scalars.Add(rune.Value); position += consumed;
        }
        scalarTypes = new Directionality[scalars.Count]; scalarLevels = new sbyte[scalars.Count];
        var bracketTypes = new PairedBracketType[scalars.Count]; var bracketValues = new int[scalars.Count];
        var properties = UnicodeBidiProperties.Instance;
        for (int index = 0; index < scalars.Count; index++)
        {
            (scalarTypes[index], bracketTypes[index], bracketValues[index]) = properties.Get(scalars[index]);
        }
        if (scalars.Count != 0)
        {
            // Default GDI StringFormat has no RTL paragraph flag: explicit controls can still introduce RTL runs.
            new Bidi().Process(new(scalarTypes), new(bracketTypes), new(bracketValues), 0,
                hasBrackets: null, hasEmbeddings: null, hasIsolates: null, outLevels: new Slice<sbyte>(scalarLevels));
            if (scalarLevels.Any(level => level is < 0 or > 126))
                throw new NotSupportedException("Invalid annotation bidi level.");
        }
        token.ThrowIfCancellationRequested();
        scalarForGrapheme = new int[starts.Length + 1]; scripts = new Script[starts.Length];
        int scalarIndex = 0;
        // Native UnicodeFunctions.Default is immutable and borrowed, not disposed by a paragraph.
        var unicode = UnicodeFunctions.Default;
        for (int index = 0; index < starts.Length; index++)
        {
            token.ThrowIfCancellationRequested(); scalarForGrapheme[index] = scalarIndex;
            int end = EndOffset(index + 1); Script script = Script.Common;
            while (scalarIndex < scalars.Count && offsets[scalarIndex] < end)
            {
                var candidate = unicode.GetScript(scalars[scalarIndex++]);
                if (IsContextual(script) && !IsContextual(candidate)) script = candidate;
            }
            scripts[index] = script;
        }
        scalarForGrapheme[^1] = scalars.Count;
        ResolveContextualScripts();
    }

    /// <summary>Whitespace break opportunities are inspected without modifying or dropping source characters.</summary>
    internal bool IsWhitespace(int grapheme) => char.IsWhiteSpace(text, starts[grapheme]);

    /// <summary>Builds visual, grapheme-aligned directional/script runs for one fitted line; no native allocation is retained.</summary>
    internal List<Run> Runs(int begin, int end, CancellationToken token)
    {
        if (begin < 0 || end <= begin || end > Count) throw new ArgumentOutOfRangeException(nameof(end));
        int trailing = scalarForGrapheme[end];
        while (trailing > scalarForGrapheme[begin] && IsL1Whitespace(scalarTypes[trailing - 1])) trailing--;
        var runs = new List<Run>();
        for (int index = begin; index < end; index++)
        {
            token.ThrowIfCancellationRequested();
            int scalar = scalarForGrapheme[index]; sbyte level = scalar >= trailing ? (sbyte)0 : scalarLevels[scalar];
            bool tab = text[starts[index]] == '\t'; var script = scripts[index];
            if (!tab && runs.Count > 0 && !runs[^1].Tab && runs[^1].Level == level && runs[^1].Script == script)
                runs[^1] = runs[^1] with { End = index + 1 };
            else runs.Add(new(index, index + 1, level, script, tab));
        }
        int maximum = runs.Max(run => run.Level);
        int lowestOdd = runs.Where(run => (run.Level & 1) != 0).Select(run => (int)run.Level).DefaultIfEmpty(127).Min();
        // L2 reverses level sequences, not characters; HarfBuzz owns RTL glyph order and mirroring inside each run.
        for (int level = maximum; level >= lowestOdd; level--)
        {
            token.ThrowIfCancellationRequested();
            for (int index = 0; index < runs.Count;)
            {
                if (runs[index].Level < level) { index++; continue; }
                int first = index; while (index < runs.Count && runs[index].Level >= level) index++;
                runs.Reverse(first, index - first);
            }
        }
        return runs;
    }

    /// <summary>Removes only directional formatting from the local glyph view; ZWJ/ZWNJ and other shaping input remain intact.</summary>
    internal string GlyphText(Run run)
    {
        string value = text[starts[run.Begin]..EndOffset(run.End)];
        if (!value.Any(IsDirectionalControl)) return value;
        var result = new StringBuilder(value.Length);
        foreach (char character in value) if (!IsDirectionalControl(character)) result.Append(character);
        return result.ToString();
    }

    /// <summary>Original UTF-16 charge includes invisible controls and tabs, so repeated fitting cannot bypass the work budget.</summary>
    internal int Characters(int begin, int end) => EndOffset(end) - starts[begin];
    private int EndOffset(int end) => end == Count ? text.Length : starts[end];
    private static bool IsDirectionalControl(char value) => value is '\u061c' or '\u200e' or '\u200f'
        or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069';
    private static bool IsContextual(Script value) => value == Script.Common || value == Script.Inherited || value == Script.Unknown;
    private static bool IsL1Whitespace(Directionality value) => value is Directionality.WS or Directionality.BN
        or Directionality.LRE or Directionality.RLE or Directionality.LRO or Directionality.RLO or Directionality.PDF
        or Directionality.LRI or Directionality.RLI or Directionality.FSI or Directionality.PDI;

    /// <summary>Attaches neutral/inherited scripts within one paragraph level sequence, independently of line prefix length.</summary>
    private void ResolveContextualScripts()
    {
        for (int begin = 0; begin < Count;)
        {
            int end = begin + 1; sbyte level = scalarLevels[scalarForGrapheme[begin]];
            while (end < Count && scalarLevels[scalarForGrapheme[end]] == level) end++;
            Script previous = Script.Common;
            for (int index = begin; index < end; index++)
            {
                if (IsContextual(scripts[index])) scripts[index] = previous; else previous = scripts[index];
            }
            Script next = Script.Common;
            for (int index = end - 1; index >= begin; index--)
            {
                if (IsContextual(scripts[index])) scripts[index] = next; else next = scripts[index];
            }
            begin = end;
        }
    }

    /// <summary>Borrowed source slice with resolved level/script; tab has advance only and is never a font glyph.</summary>
    internal readonly record struct Run(int Begin, int End, sbyte Level, Script Script, bool Tab);
}
