using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Program
{
    // Only this authored dataset changes the expected count. No editor graph/count is assigned.
    private sealed record OwnedPageCountSource(string Path, int PageCount, long Bytes, string Sha256, string OriginalSha256, string[] OriginalFramePixelSha256)
    {
        internal void Verify()
        {
            RequireOutputOwnedPath(Path);
            if (new FileInfo(Path).Length != Bytes) throw new IOException("Generated QA TIFF length changed.");
            using var stream = File.OpenRead(Path);
            if (Convert.ToHexString(SHA256.HashData(stream)) != Sha256) throw new IOException("Generated QA TIFF hash changed.");
        }
    }

    private static OwnedPageCountSource CreateOwnedPageCountSource(string root, int count)
    {
        if (count is not (119 or 1000)) throw new ArgumentOutOfRangeException(nameof(count));
        VerifyOutputFixtureInput(ArchiveFixtureInput);
        string path = RequireOutputOwnedPath(System.IO.Path.Combine(root, "input", $"DOCVIEW-TEST-v1-A66-{count}.tif"));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var original = File.OpenRead(ArchiveFixtureInput);
        var options = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;
        var source = new TiffBitmapDecoder(original, options, BitmapCacheOption.OnLoad);
        if (source.Frames.Count != 3 || source.Frames.Any(frame => frame.PixelWidth != 64 || frame.PixelHeight != 96))
            throw new IOException("Authored three-frame source dimensions changed.");
        string[] pixels = source.Frames.Select(PagePixelsSha).ToArray();
        var encoder = new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw };
        for (int page = 0; page < count; page++) encoder.Frames.Add(BitmapFrame.Create(source.Frames[page % 3]));
        using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) encoder.Save(destination);
        long bytes = new FileInfo(path).Length;
        if (bytes <= 0 || bytes > 20 * 1024 * 1024) throw new IOException("Generated QA TIFF exceeded its 20 MiB source budget.");
        using var generated = File.OpenRead(path);
        string sha = Convert.ToHexString(SHA256.HashData(generated)); generated.Position = 0;
        var decoded = new TiffBitmapDecoder(generated, options, BitmapCacheOption.OnLoad);
        if (decoded.Frames.Count != count) throw new IOException("Independent WIC generated page count differs.");
        for (int page = 0; page < count; page++)
            if (decoded.Frames[page].PixelWidth != 64 || decoded.Frames[page].PixelHeight != 96 || PagePixelsSha(decoded.Frames[page]) != pixels[page % 3])
                throw new IOException("Generated QA TIFF pixels/order differ from repeated authored source frames.");
        VerifyOutputFixtureInput(ArchiveFixtureInput);
        var result = new OwnedPageCountSource(path, count, bytes, sha, ArchiveFixtureSha, pixels);
        File.WriteAllText(RequireOutputOwnedPath(System.IO.Path.Combine(root, "generated-pagecount-source.json")),
            JsonSerializer.Serialize(new { Source = result, Generator = "Windows WIC TIFF LZW; original frames repeated in order modulo3", IndependentWicFrameCount = decoded.Frames.Count,
                AllFramePixelHashesVerified = true, GraphCountInjected = false, NativeAdmissionStillRequired = true }, new JsonSerializerOptions { WriteIndented = true }));
        return result;
    }

    private static string PagePixelsSha(BitmapSource frame)
    {
        if (frame.PixelWidth != 64 || frame.PixelHeight != 96) throw new IOException("Only authored 64x96 QA frames are allowed.");
        var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        byte[] pixels = new byte[64 * 96 * 4]; converted.CopyPixels(pixels, 64 * 4, 0);
        return Convert.ToHexString(SHA256.HashData(pixels));
    }
}
