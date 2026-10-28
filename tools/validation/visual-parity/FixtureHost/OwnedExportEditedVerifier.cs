using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Domain;
using DocView.Presentation.Core;

internal static partial class Program
{
    private sealed partial class OwnedLocalOutputFixture
    {
        private object? editedBefore, editedRotated, editedApplyCapture, editedApplied, editedPixelVerification;

        private async Task PrepareEditedFixtureAsync(ImageOutputViewModel model, Window window, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (model.Mode != OutputTransport.Download || model.Items.Count != 1 || model.Selected != model.Items[0] || model.Selected.Editor is not { } editor)
                throw new InvalidOperationException("Edited export requires one actual admitted local editor.");
            var row = model.Selected; var identity = row.DocumentIdentity;
            var original = editor.State?.Graph ?? throw new InvalidOperationException("Actual original editor graph is unavailable.");
            if (original.Pages.Length != 3 || original.Pages.Any(page => !page.IsIncluded || page.Transform.QuarterTurns != 0 || page.Transform.FlipX || page.Transform.FlipY ||
                page.Geometry.Width != 64 || page.Geometry.Height != 96 || page.Crop != page.Geometry.Bounds))
                throw new InvalidOperationException("Pinned edited-export source is not the unmodified three-page 64-by-96 graph.");
            editedBefore = EditedGraphFacts(row, original);
            var sourceTags = ReadEditedTiffTags(ArchiveFixtureInput);
            if (sourceTags.Length != 3 || sourceTags.Any(page => page.EmbeddedIccProfile || page.Width != 64 || page.Height != 96 || page.Orientation != 1 ||
                page.Compression != 5 || page.Samples != 3 || page.Photometric != 2 || !page.Bits.SequenceEqual(new[] { 8, 8, 8 })))
                throw new InvalidOperationException("Pinned RGB/LZW/orientation/profile source metadata differs from the approved fixture.");

            editor.SetSelection([original.Pages[0].Id], original.Pages[0].Id);
            if (!editor.RotateClockwiseCommand.CanExecute(null)) throw new InvalidOperationException("Actual rotate command is unavailable.");
            CaptureStage("EditedBeforePublicRotate");
            await editor.RotateClockwiseCommand.ExecuteAsync().WaitAsync(token);
            token.ThrowIfCancellationRequested();
            await WaitForObservableEditorReadinessAsync(model, window, token);
            var rotated = editor.State!.Graph; editedRotated = EditedGraphFacts(row, rotated);
            RequireEditedMembership(original, rotated, identity, row.DocumentIdentity);
            if (!rotated.IsDirty || rotated.Revision <= original.Revision || editor.RotateClockwiseCommand.Error.Length > 0 ||
                rotated.Pages[0].Transform.QuarterTurns != 1 || rotated.Pages.Skip(1).Any(page => page.Transform.QuarterTurns != 0))
                throw new InvalidOperationException("Actual rotate did not produce exactly the intended first-page edit.");

            // The same public parent capture/apply path used by the genuine shared form; no graph fields are assigned here.
            var capture = model.CaptureParameters(allImages: false);
            editedApplyCapture = new { ActualTargetCount = capture.Targets.Length,
                Targets = capture.Targets.Select(target => new { target.ItemId, target.Intent.Revision, target.Intent.Pages, target.Intent.Options }).ToArray(),
                Requested = new EditingOutputOptions(Color: EditingColorMode.Grayscale, Format: EditingOutputFormat.Tiff) };
            if (capture.Targets.Length != 1 || capture.Targets[0].ItemId != row.Source.Initial.CapturedFacts.ItemId ||
                capture.Targets[0].Intent.Revision != rotated.Revision || !capture.Targets[0].Intent.Pages.SequenceEqual(original.Pages.Select(page => page.Id)))
                throw new InvalidOperationException("Actual parent Apply capture does not refer to the original three included pages.");
            CaptureStage("EditedBeforePublicParentApply");
            await model.ApplyParametersAsync(capture, new EditingOutputOptions(Color: EditingColorMode.Grayscale, Format: EditingOutputFormat.Tiff)).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            await WaitForObservableEditorReadinessAsync(model, window, token);
            var applied = editor.State!.Graph;
            editedApplied = new { ActualGraph = EditedGraphFacts(row, applied), ActualParentStatus = model.Status,
                GraphColorModesAllGrayscale = applied.Pages.All(page => page.Color == EditingColorMode.Grayscale),
                ActualCommandError = editor.ApplyOutputOptionsCommand.Error, ColorEffectAcceptance = "Determined by independent pixels after actual publication, never by assigning graph state." };
            RequireEditedMembership(original, applied, identity, row.DocumentIdentity);
            if (!applied.IsDirty || applied.Format != EditingOutputFormat.Tiff || editor.ApplyOutputOptionsCommand.Error.Length > 0 ||
                applied.Pages[0].Transform.QuarterTurns != 1 || applied.Pages.Skip(1).Any(page => page.Transform.QuarterTurns != 0))
                throw new InvalidOperationException("Actual parent Apply lost the original page membership or rotation.");
            CaptureStage("EditedAfterPublicParentApply");
            VerifyOutputFixtureInput(ArchiveFixtureInput);
        }

        private static object EditedGraphFacts(ImageOutputRow row, DocumentEditingSnapshot graph) => new
        {
            row.DocumentIdentity, graph.Revision, graph.IsDirty, graph.CanUndo, graph.CanRedo, Format = graph.Format.ToString(),
            Pages = graph.Pages.Select(page => new { page.Id, page.ArtifactId, page.SourcePageIndex, page.IsIncluded,
                page.Geometry.Width, page.Geometry.Height, page.Geometry.DpiX, page.Geometry.DpiY, page.Crop,
                page.Transform.QuarterTurns, page.Transform.FlipX, page.Transform.FlipY, Color = page.Color.ToString(),
                Annotations = page.AnnotationOutput.ToString(), Stamps = page.StampOutput.ToString() }).ToArray()
        };

        private static void RequireEditedMembership(DocumentEditingSnapshot original, DocumentEditingSnapshot current,
            DocView.Application.OutputDocumentIdentity originalIdentity, DocView.Application.OutputDocumentIdentity currentIdentity)
        {
            if (originalIdentity != currentIdentity || current.Pages.Length != original.Pages.Length) throw new InvalidOperationException("Actual local document membership changed.");
            for (int index = 0; index < original.Pages.Length; index++)
            {
                var before = original.Pages[index]; var after = current.Pages[index];
                if (after.Id != before.Id || after.ArtifactId != before.ArtifactId || after.SourcePageIndex != before.SourcePageIndex ||
                    after.Geometry != before.Geometry || after.Crop != before.Crop || after.IsIncluded != before.IsIncluded ||
                    after.Transform.FlipX != before.Transform.FlipX || after.Transform.FlipY != before.Transform.FlipY ||
                    after.AnnotationOutput != before.AnnotationOutput || after.StampOutput != before.StampOutput)
                    throw new InvalidOperationException("Public editing changed an unrequested page identity/order/geometry/layer choice.");
            }
        }
    }

    /// <summary>Independent Windows WIC decode plus scalar oracle; no product renderer, writer or production color helper is called.</summary>
    private static object VerifyEditedPixels(string sourcePath, string outputPath, CancellationToken token, Action<object> observe)
    {
        observe(new { Status = "INDEPENDENT_METADATA_INSPECTION_STARTED", OriginalPixelBudget = 3 * 64 * 96 });
        VerifyOutputFixtureInput(sourcePath); outputPath = RequireOutputOwnedPath(outputPath);
        var originalTags = ReadEditedTiffTags(sourcePath); var outputTags = ReadEditedTiffTags(outputPath);
        if (originalTags.Length != 3 || outputTags.Length != 3 || originalTags.Concat(outputTags).Any(page => page.EmbeddedIccProfile || page.Orientation != 1))
            throw new IOException("Independent edited raster inspection requires the audited unprofiled top-left three-page TIFFs.");
        for (int page = 0; page < 3; page++)
            if (originalTags[page].Width != 64 || originalTags[page].Height != 96 || outputTags[page].Width != (page == 0 ? 96 : 64) || outputTags[page].Height != (page == 0 ? 64 : 96))
                throw new IOException("Actual TIFF page dimensions/order do not match the intended first-page quarter turn.");
        using var source = File.OpenRead(sourcePath); using var output = File.OpenRead(outputPath);
        var options = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;
        var original = new TiffBitmapDecoder(source, options, BitmapCacheOption.OnLoad);
        var actual = new TiffBitmapDecoder(output, options, BitmapCacheOption.OnLoad);
        observe(new { Status = "INDEPENDENT_WIC_DECODED", OriginalTags = originalTags, OutputTags = outputTags,
            SourceFrameCount = original.Frames.Count, ActualFrameCount = actual.Frames.Count });
        if (original.Frames.Count != 3 || actual.Frames.Count != 3) throw new IOException("Independent WIC decoder did not expose exactly three pages.");
        const int pixelsPerPage = 64 * 96, pageBytes = pixelsPerPage * 4;
        // Reused buffers: two complete small frames plus one expected row, below the approved 3-frame pixel-byte bound.
        var sourcePixels = new byte[pageBytes]; var outputPixels = new byte[pageBytes]; var expectedRow = new byte[96 * 4];
        var pages = new List<object>(); long coloredSourcePixels = 0, grayChangedPixels = 0, directionDiscriminatingPixels = 0;
        for (int page = 0; page < 3; page++)
        {
            token.ThrowIfCancellationRequested(); var input = original.Frames[page]; var result = actual.Frames[page];
            int width = page == 0 ? 96 : 64, height = page == 0 ? 64 : 96;
            if (input.PixelWidth != 64 || input.PixelHeight != 96 || result.PixelWidth != width || result.PixelHeight != height)
                throw new IOException("Independent WIC dimensions differ from actual TIFF directory geometry.");
            var inputBgra = new FormatConvertedBitmap(input, PixelFormats.Bgra32, null, 0);
            var outputBgra = new FormatConvertedBitmap(result, PixelFormats.Bgra32, null, 0);
            inputBgra.CopyPixels(sourcePixels, 64 * 4, 0); outputBgra.CopyPixels(outputPixels, width * 4, 0);
            using var expectedHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long pageColored = 0, pageGrayChanged = 0;
            int GrayAt(int x, int y)
            { int at = (y * 64 + x) * 4; return (30 * sourcePixels[at + 2] + 59 * sourcePixels[at + 1] + 11 * sourcePixels[at]) / 100; }
            for (int y = 0; y < height; y++)
            {
                token.ThrowIfCancellationRequested();
                for (int x = 0; x < width; x++)
                {
                    int sourceX = page == 0 ? y : x, sourceY = page == 0 ? 95 - x : y;
                    int from = (sourceY * 64 + sourceX) * 4, to = (y * width + x) * 4, rowAt = x * 4;
                    int gray = GrayAt(sourceX, sourceY);
                    if (sourcePixels[from + 3] != 255) throw new IOException("Pinned RGB source unexpectedly has nonopaque samples.");
                    if (sourcePixels[from] != sourcePixels[from + 1] || sourcePixels[from + 1] != sourcePixels[from + 2]) pageColored++;
                    if (sourcePixels[from] != gray || sourcePixels[from + 1] != gray || sourcePixels[from + 2] != gray) pageGrayChanged++;
                    if (page == 0 && gray != GrayAt(63 - y, x)) directionDiscriminatingPixels++;
                    if (outputPixels[to] != gray || outputPixels[to + 1] != gray || outputPixels[to + 2] != gray || outputPixels[to + 3] != 255)
                    {
                        observe(new { Status = "INDEPENDENT_PIXEL_MISMATCH", Page = page, X = x, Y = y, SourceX = sourceX, SourceY = sourceY,
                            ExpectedGray = gray, ExpectedAlpha = 255, ActualBlue = outputPixels[to], ActualGreen = outputPixels[to + 1],
                            ActualRed = outputPixels[to + 2], ActualAlpha = outputPixels[to + 3], CompletedPages = pages.ToArray(),
                            OriginalTags = originalTags, OutputTags = outputTags });
                        throw new IOException($"Independent edited pixel mismatch at page {page}, x {x}, y {y}.");
                    }
                    expectedRow[rowAt] = expectedRow[rowAt + 1] = expectedRow[rowAt + 2] = (byte)gray; expectedRow[rowAt + 3] = 255;
                }
                expectedHash.AppendData(expectedRow, 0, width * 4);
            }
            string expected = Convert.ToHexString(expectedHash.GetHashAndReset()); string observed = Convert.ToHexString(SHA256.HashData(outputPixels));
            if (expected != observed) throw new IOException("Independent expected/actual edited raster digests differ.");
            coloredSourcePixels += pageColored; grayChangedPixels += pageGrayChanged;
            pages.Add(new { Page = page, WicWidth = width, WicHeight = height, InputPixelFormat = input.Format.ToString(), OutputPixelFormat = result.Format.ToString(),
                InputColorContextCount = input.ColorContexts?.Count ?? 0, OutputColorContextCount = result.ColorContexts?.Count ?? 0,
                OriginalBgraSha256 = Convert.ToHexString(SHA256.HashData(sourcePixels)), ExpectedBgraSha256 = expected, ActualBgraSha256 = observed,
                AllPixelsMatched = true, ComparedPixels = pixelsPerPage, ColoredSourcePixels = pageColored, GrayscaleChangedPixels = pageGrayChanged,
                ExpectedTransform = page == 0 ? "Clockwise90 then integer grayscale" : "Original page/order/coordinates with the explicitly applied integer grayscale" });
        }
        string outputSha; using (var file = File.OpenRead(outputPath)) outputSha = Convert.ToHexString(SHA256.HashData(file));
        if (outputSha == ArchiveFixtureSha || coloredSourcePixels == 0 || grayChangedPixels == 0) throw new IOException("Edited output has no independently observable physical edit.");
        return new { Status = "ALL_FIXED_PIXELS_MATCH", Decoder = "Windows WIC through TiffBitmapDecoder, independent of DocView native TIFF writer/renderer",
            SourceProfileAudit = "ICC tag34675 absent in all original and output directories before enabling IgnoreColorProfile",
            PixelRule = "BGRA32; floor((30R+59G+11B)/100), opaque alpha; page0 inverse source map(y,95-x), other pages unchanged coordinates",
            TotalComparedPixels = 3 * pixelsPerPage, MaximumManagedPixelBufferBytes = sourcePixels.Length + outputPixels.Length + expectedRow.Length,
            OriginalTags = originalTags, OutputTags = outputTags, Pages = pages.ToArray(), ColoredSourcePixels = coloredSourcePixels, GrayscaleChangedPixels = grayChangedPixels,
            ClockwiseVersusCounterclockwiseDiscriminatingPixels = directionDiscriminatingPixels, SourceSha256 = ArchiveFixtureSha,
            ActualOutputBytes = new FileInfo(outputPath).Length, ActualOutputSha256 = outputSha, SourceShaAfterVerification = VerifyOutputFixtureInput(sourcePath) };
    }

    private sealed record EditedTiffTags(int Page, int Width, int Height, int Orientation, bool OrientationTagPresent, int Compression,
        int[] Bits, int Samples, int Photometric, bool EmbeddedIccProfile);

    /// <summary>Bounded classic-TIFF directory inspection only, independent of both image decoders.</summary>
    private static EditedTiffTags[] ReadEditedTiffTags(string path)
    {
        var file = new FileInfo(path); if (!file.Exists || file.Length < 8 || file.Length > 1024 * 1024) throw new IOException("Edited TIFF directory inspection exceeded its fixed byte budget.");
        byte[] bytes = File.ReadAllBytes(path); bool little = bytes[0] == 73 && bytes[1] == 73;
        if (!little && !(bytes[0] == 77 && bytes[1] == 77)) throw new IOException("Edited TIFF byte order is invalid.");
        void Range(int offset, int count) { if (offset < 0 || count < 0 || offset > bytes.Length - count) throw new IOException("Edited TIFF directory lies outside its file."); }
        ushort U16(int at) { Range(at, 2); return little ? (ushort)(bytes[at] | bytes[at + 1] << 8) : (ushort)(bytes[at] << 8 | bytes[at + 1]); }
        uint U32(int at) { Range(at, 4); return little ? (uint)(bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24) : (uint)(bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3]); }
        if (U16(2) != 42) throw new IOException("Fixed tiny edited TIFF requires the actual classic directory encoding.");
        uint next = U32(4); var seen = new HashSet<uint>(); var pages = new List<EditedTiffTags>();
        while (next != 0)
        {
            if (pages.Count >= 3 || !seen.Add(next)) throw new IOException("Edited TIFF has extra or cyclic directories.");
            int at = checked((int)next), count = U16(at); if (count > 128) throw new IOException("Edited TIFF tag count exceeds its fixed bound.");
            Range(at + 2, checked(count * 12 + 4)); var fields = new Dictionary<ushort, (ushort Type, uint Count, int Inline)>();
            for (int entry = 0; entry < count; entry++)
            {
                int slot = at + 2 + entry * 12; ushort tag = U16(slot);
                if (!fields.TryAdd(tag, (U16(slot + 2), U32(slot + 4), slot + 8))) throw new IOException("Edited TIFF contains duplicate tags.");
            }
            int[] Values(ushort tag)
            {
                if (!fields.TryGetValue(tag, out var value)) return [];
                if (value.Count is < 1 or > 4 || value.Type is not (3 or 4)) throw new IOException("Unexpected fixed TIFF scalar/sample tag shape.");
                int size = value.Type == 3 ? 2 : 4, length = checked((int)value.Count), offset = length * size <= 4 ? value.Inline : checked((int)U32(value.Inline));
                Range(offset, length * size); return Enumerable.Range(0, length).Select(index => value.Type == 3 ? U16(offset + index * size) : checked((int)U32(offset + index * size))).ToArray();
            }
            int Scalar(ushort tag, int fallback = -1) { var values = Values(tag); return values.Length == 0 ? fallback : values[0]; }
            pages.Add(new(pages.Count, Scalar(256), Scalar(257), Scalar(274, 1), fields.ContainsKey(274), Scalar(259), Values(258), Scalar(277), Scalar(262), fields.ContainsKey(34675)));
            next = U32(at + 2 + count * 12);
        }
        return pages.ToArray();
    }
}
