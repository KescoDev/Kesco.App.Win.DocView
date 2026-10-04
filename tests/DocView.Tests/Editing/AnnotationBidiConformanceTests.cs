using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DocView.Imaging.Rasterization;
using DocView.Imaging.Rasterization.BidiVendor;
using DocView.Imaging.Rasterization.BidiVendor.Utils;
using Xunit.Abstractions;

namespace DocView.Tests.Editing;

/// <summary>Offline official Unicode17 acceptance for the annotation paragraph engine and its pinned properties.</summary>
public sealed class AnnotationBidiConformanceTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false, "888BDFC8090652272D1F859CDB00AE659E2DC6C26740BE61EF1D03998A687620")]
    [InlineData(true, "A3E6E905AB5AFBE318A96DF5401D0372A04CD73EF139AB5E3CF0AE241C255488")]
    public void OfficialUnicode17LevelsAndVisualOrder(bool characters, string hash)
    {
        string name = characters ? "BidiCharacterTest" : "BidiTest";
        using var resource = typeof(AnnotationBidiConformanceTests).Assembly.GetManifestResourceStream(
            $"DocView.Tests.Editing.Unicode.{name}-17.0.0.txt.gz");
        Assert.NotNull(resource);
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)))));
        bytes.Position = 0;
        using var reader = new StreamReader(bytes, new UTF8Encoding(false, true));
        var watch = Stopwatch.StartNew();
        var engine = new Bidi();
        int[] levels = [], reorder = [];
        int lineNumber = 0, cases = 0, failures = 0;
        var samples = new List<string>();
        while (reader.ReadLine() is { } source)
        {
            lineNumber++;
            if (lineNumber % 4096 == 0) Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Bidi corpus deadline exceeded.");
            string line = source.Split('#', 2)[0].Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("@Levels:", StringComparison.Ordinal)) { levels = Numbers(line[8..]); continue; }
            if (line.StartsWith("@Reorder:", StringComparison.Ordinal)) { reorder = Numbers(line[9..]); continue; }
            if (line[0] == '@') continue;
            string[] fields = line.Split(';', StringSplitOptions.TrimEntries);
            Directionality[] types;
            PairedBracketType[] bracketTypes;
            int[] bracketValues;
            sbyte[] modes;
            int? paragraphLevel = null;
            if (characters)
            {
                int[] scalars = Tokens(fields[0]).Select(x => int.Parse(x, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
                var properties = scalars.Select(UnicodeBidiProperties.Instance.Get).ToArray();
                types = properties.Select(x => x.Type).ToArray();
                bracketTypes = properties.Select(x => x.BracketType).ToArray();
                bracketValues = properties.Select(x => x.BracketValue).ToArray();
                modes = [sbyte.Parse(fields[1], CultureInfo.InvariantCulture)];
                paragraphLevel = int.Parse(fields[2], CultureInfo.InvariantCulture);
                levels = Numbers(fields[3]); reorder = Numbers(fields[4]);
            }
            else
            {
                types = Tokens(fields[0]).Select(Enum.Parse<Directionality>).ToArray();
                bracketTypes = new PairedBracketType[types.Length]; bracketValues = new int[types.Length];
                int bits = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                modes = new sbyte[] { 2, 0, 1 }.Where((_, index) => (bits & (1 << index)) != 0).ToArray();
            }
            Assert.Equal(types.Length, levels.Length);
            foreach (sbyte mode in modes)
            {
                cases++;
                var actual = new sbyte[types.Length];
                engine.Process(new(types), new(bracketTypes), new(bracketValues), mode, null, null, null, new Slice<sbyte>(actual));
                bool equal = paragraphLevel is null || paragraphLevel == engine.ResolvedParagraphEmbeddingLevel;
                for (int index = 0; index < levels.Length; index++)
                    if (levels[index] >= 0 && levels[index] != actual[index]) equal = false;
                // Independent scalar L2 oracle adapter: expected values/order come solely from the official file.
                var visual = Enumerable.Range(0, actual.Length).Where(index => levels[index] >= 0).ToList();
                int max = visual.Select(index => (int)actual[index]).DefaultIfEmpty(0).Max();
                for (int level = max; level >= 1; level--)
                    for (int index = 0; index < visual.Count;)
                    {
                        if (actual[visual[index]] < level) { index++; continue; }
                        int first = index;
                        while (index < visual.Count && actual[visual[index]] >= level) index++;
                        visual.Reverse(first, index - first);
                    }
                equal &= visual.SequenceEqual(reorder);
                if (equal) continue;
                failures++;
                if (samples.Count < 8) samples.Add($"{name}:{lineNumber}, mode={mode}, expected [{string.Join(' ', levels)}], actual [{string.Join(' ', actual)}]");
            }
        }
        output.WriteLine($"{name}: {cases} cases; {failures} failures; {watch.ElapsedMilliseconds} ms.");
        Assert.True(cases > 90000, "The full corpus must be exercised.");
        Assert.True(failures == 0, $"{failures} failed cases:\n{string.Join('\n', samples)}");
    }

    private static string[] Tokens(string value) => value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    private static int[] Numbers(string value) => Tokens(value).Select(x => x == "x" ? -1 : int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
}
