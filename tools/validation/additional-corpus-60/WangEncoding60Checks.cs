using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using DocView.Imaging;

internal static class WangEncoding60Checks
{
    internal static int Run()
    {
        var checks = new List<string>();
        void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); checks.Add(label); }
        var utf8 = new UTF8Encoding(false, true);
        var cp1251 = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
        const string original = "Русская заметка";
        var utfTag = Tag(utf8.GetBytes(original));
        var utf = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(utfTag), 65001);
        Check(utf.SourceCodePage == 65001 && !utf.UsedEncodingFallback && utf.Marks[0].Text!.Value == original, "ValidUtf8RemainsUtf8");
        var winTag = Tag(cp1251.GetBytes(original));
        var win = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(winTag), 65001);
        Check(win.SourceCodePage == 1251 && win.UsedEncodingFallback && win.Marks[0].Text!.Value == original, "InvalidUtf8FallsBackTo1251");
        var explicitWin = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(winTag), 1251);
        Check(!explicitWin.UsedEncodingFallback && explicitWin.Marks[0].Text!.Value == original, "Explicit1251Preserved");
        var unknown = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(winTag), 0);
        Check(!unknown.UsedEncodingFallback && unknown.Marks[0].Issues.Contains(WangAnnotationValueIssue.UnsupportedEncoding), "ExplicitUnknownDoesNotGuess");
        var malformed = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(winTag[..^2]), 65001);
        Check(!malformed.UsedEncodingFallback && malformed.Original.Issue != WangAnnotationEnvelopeIssue.None, "MalformedStructureDoesNotTriggerFallback");
        byte[] unchanged = WangAnnotationValueWriter.Rewrite(win, new Dictionary<int, WangAnnotationPatch>(), [], []);
        Check(unchanged.SequenceEqual(winTag), "UneditedTagRemainsByteIdentical");
        const string replacement = "Исправленная заметка";
        byte[] rewritten = WangAnnotationValueWriter.Rewrite(win,
            new Dictionary<int, WangAnnotationPatch> { [0] = new(Text: win.Marks[0].Text! with { Value = replacement }) }, [], []);
        var reread = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(rewritten), 65001);
        Check(reread.SourceCodePage == 1251 && reread.Marks[0].Text!.Value == replacement, "RewriteUsesResolved1251");
        byte[] newUtf = WangAnnotationValueWriter.Rewrite(utf,
            new Dictionary<int, WangAnnotationPatch> { [0] = new(Text: utf.Marks[0].Text! with { Value = "Unicode 😀" }) }, [], []);
        var rereadUtf = WangAnnotationValueReader.Read(WangAnnotationEnvelope.Read(newUtf), 65001);
        Check(rereadUtf.SourceCodePage == 65001 && rereadUtf.Marks[0].Text!.Value == "Unicode 😀", "Utf8RewriteRetainsUnicode");
        Console.WriteLine(JsonSerializer.Serialize(new { Passed = true, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static byte[] Tag(byte[] text)
    {
        using var data = new MemoryStream(); using var writer = new BinaryWriter(data, Encoding.ASCII, true);
        writer.Write(196612); writer.Write(1); writer.Write(5); writer.Write(164);
        byte[] attributes = new byte[164];
        foreach (var (offset, value) in new[] { (0, 7), (4, 10), (8, 10), (12, 100), (16, 80) })
            BinaryPrimitives.WriteInt32LittleEndian(attributes.AsSpan(offset), value);
        writer.Write(attributes);
        byte[] payload = new byte[16 + text.Length + 1];
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(12), text.Length + 1); text.CopyTo(payload, 16);
        writer.Write(6); writer.Write(12); writer.Write(Encoding.ASCII.GetBytes("OiAnText")); writer.Write(payload.Length); writer.Write(payload);
        return data.ToArray();
    }
}
