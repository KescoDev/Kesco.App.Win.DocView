using DocView.Imaging.Contracts;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Domain;
using DocView.DataAccess;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Native65RasterFixture
{
    internal static async Task RequireScannerConfigurationAsync(Native65NewPdfManifest manifest, SqlDatabaseExecutor database, CancellationToken token)
    {
        if (manifest.InputKind != "Tiff") return;
        var roots = await database.QueryAsync<string>("Validation.Native65.ScannerConfiguration", """
            SELECT СетевойПутьScan FROM АрхивыИзображений WHERE КодАрхиваИзображений = 1;
            """, null, token);
        if (roots.Count != 1 || !Path.IsPathFullyQualified(roots[0]) ||
            !Path.TrimEndingDirectorySeparator(Path.GetFullPath(roots[0])).Equals(manifest.SourceDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Actual archive1 scanner configuration differs from the fixture source directory.");
    }
    internal static void ValidateInput(Native65NewPdfManifest manifest)
    {
        if (!Path.IsPathFullyQualified(manifest.SourceDirectory) ||
            !Path.GetDirectoryName(Path.GetFullPath(manifest.InputPath))!.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(manifest.SourceDirectory)), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(manifest.InputPath).StartsWith("DOCVIEW-TEST-v1-A65-", StringComparison.Ordinal) ||
            Path.GetFullPath(manifest.InputPath).StartsWith(Native65Runtime.ArchiveRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Explicit owned source-directory fixture required.");
        if (manifest.InputKind == "Tiff" ? !Path.GetFullPath(manifest.SourceDirectory).Equals(@"C:\docView_migration\TestScan", StringComparison.OrdinalIgnoreCase) :
            !Path.GetFileName(Path.TrimEndingDirectorySeparator(manifest.SourceDirectory)).Equals("ExternalFixture", StringComparison.Ordinal))
            throw new InvalidDataException("TIFF uses the exact stand scanner directory; PNG uses an explicit ExternalFixture directory.");
        if (manifest.InputKind == "Tiff")
        {
            if (!Path.GetExtension(manifest.InputPath).Equals(".tif", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected TIFF fixture.");
            using var file = File.OpenRead(manifest.InputPath);
            var decoder = new TiffBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count != 3 || decoder.Frames.Any(page => page.PixelWidth != 64 || page.PixelHeight != 96))
                throw new InvalidDataException("Expected exactly three authored 64x96 TIFF pages.");
        }
        else
        {
            if (!Path.GetExtension(manifest.InputPath).Equals(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected PNG fixture.");
            using var file = File.OpenRead(manifest.InputPath); var header = new byte[26]; file.ReadExactly(header);
            if (!header.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}) ||
                !header.AsSpan(12, 4).SequenceEqual("IHDR"u8) || header[24] != 8 || header[25] != 2)
                throw new InvalidDataException("Only explicitly authored opaque RGB8 PNG / IHDR color2 is supported.");
            file.Position = 0;
            var decoder = new PngBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth != 64 || decoder.Frames[0].PixelHeight != 96)
                throw new InvalidDataException("Expected one authored 64x96 RGB8 page.");
        }
    }
}

internal sealed record Native65RasterAuthorManifest
{
    public int SchemaVersion { get; init; }
    public string InputKind { get; init; } = "";
    public string SourceDirectory { get; init; } = "";
    public string FileName { get; init; } = "";
    internal static Native65RasterAuthorManifest Read(string path)
    {
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path).Length is <= 0 or > 16384) throw new InvalidDataException("Bounded author manifest required.");
        var value = JsonSerializer.Deserialize<Native65RasterAuthorManifest>(File.ReadAllText(path), new JsonSerializerOptions
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false }) ?? throw new InvalidDataException("Missing author manifest.");
        if (value.SchemaVersion != 1 || value.InputKind is not ("Tiff" or "Rgb8Png") || !Path.IsPathFullyQualified(value.SourceDirectory) ||
            !Directory.Exists(value.SourceDirectory) || value.FileName != Path.GetFileName(value.FileName) ||
            (value.InputKind == "Tiff" ? !Path.GetFullPath(value.SourceDirectory).Equals(@"C:\docView_migration\TestScan", StringComparison.OrdinalIgnoreCase) :
                !Path.GetFileName(Path.TrimEndingDirectorySeparator(value.SourceDirectory)).Equals("ExternalFixture", StringComparison.Ordinal)) ||
            !value.FileName.StartsWith("DOCVIEW-TEST-v1-A65-", StringComparison.Ordinal) || value.FileName.Length > 180 ||
            !Path.GetExtension(value.FileName).Equals(value.InputKind == "Tiff" ? ".tif" : ".png", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFullPath(value.SourceDirectory).StartsWith(Native65Runtime.ArchiveRoot, StringComparison.OrdinalIgnoreCase) ||
            File.Exists(Path.Combine(value.SourceDirectory, value.FileName))) throw new InvalidDataException("Unused own marked fixture filename required outside archive.");
        return value;
    }
}

internal static partial class Program
{
    private static async Task RunSave65NativeNewRasterAsync(string path)
    {
        if (Native65NewPdfManifest.Read(path).IsPdf) throw new InvalidDataException("Raster suite cannot create PDF.");
        await RunSave65NativeNewPdfAsync(path);
    }
    private static async Task RunSave65NativeNewRasterVerifyAsync(string path)
    {
        var value = Native65NewPdfVerifyManifest.Read(path);
        if (value.Creation.IsPdf) throw new InvalidDataException("Raster readonly suite requires an authored raster input.");
        await RunSave65NativeNewPdfVerifyAsync(path);
    }
    private static Task RunSave65NativeRasterAuthorAsync(string path)
    {
        var manifest = Native65RasterAuthorManifest.Read(path);
        string target = Path.Combine(manifest.SourceDirectory, manifest.FileName);
        if (manifest.InputKind == "Tiff") FixtureCorpus.WriteTiff(target, 64, 96, 3);
        else
        {
            byte[] pixels = Enumerable.Range(0, 64 * 96).SelectMany(index => index % 64 < 32 ? new byte[] { 20, 40, 220 } : new byte[] { 200, 160, 30 }).ToArray();
            var bitmap = BitmapSource.Create(64, 96, 300, 300, PixelFormats.Bgr24, null, pixels, 64 * 3);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None); encoder.Save(file);
        }
        Native65RasterFixture.ValidateInput(new() { InputPath = target, InputKind = manifest.InputKind, SourceDirectory = manifest.SourceDirectory });
        outputs.Add(new { Case = "Save65NativeRasterAuthor", manifest.InputKind, InputPath = target, InputSha256 = Hash(target),
            manifest.SourceDirectory, RealSql = false, NativeArchiveRpc = false, HardwareScan = false, ActualTreeClick = false });
        Check(true, "Save65NativeRasterAuthor:OwnMarkedLosslessFixtureNoSqlNoHardwareNoOverwrite");
        Check(new FileInfo(target).Length > 0 && Hash(target).Length == 64, "Save65NativeRasterAuthor:PhysicalSourceAndExactSha256AvailableForApprovalManifest");
        return Task.CompletedTask;
    }
    private static async Task<PageFrame> Native65CreationExpectedAsync(Native65NewPdfManifest manifest, int page, int turns, CancellationToken token)
    {
        if (manifest.IsPdf) return await Save65RenditionNativePdfAsync(manifest.InputPath, page, turns, token);
        var type = typeof(ProcessEditingArtifactProvider).Assembly.GetType("DocView.Infrastructure.EditingWorkerTransport", true)!;
        var transport = Activator.CreateInstance(type, Instance, null, [worker, NullLogger.Instance], null)!;
        try
        {
            var request = new DocView.Imaging.Contracts.PageRequest(manifest.InputPath, page, 96, 96, turns, ExpectedPages: manifest.PageCount);
            return await (Task<PageFrame>)type.GetMethod("RenderAsync", Instance)!.Invoke(transport, [request, token])!;
        }
        finally { await (ValueTask)type.GetMethod("DisposeRenderSessionAsync", Instance)!.Invoke(transport, null)!; }
    }
}
