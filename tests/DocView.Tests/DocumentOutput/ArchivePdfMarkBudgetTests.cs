using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using PdfSharp.Pdf;

namespace DocView.Tests;

/// <summary>Precise bounded PDF metadata capability: refusal preserves the owned output and original.</summary>
public sealed class ArchivePdfMarkBudgetTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidPdfAboveOldByteOrPageLimitPreservesEntirePrefixAndIndependentReadback(bool pagesLimit)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-MarkBudget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string original = Path.Combine(root, "original.pdf"), output = Path.Combine(root, "prepared.pdf");
            int count = pagesLimit ? 1025 : 1;
            var fixture = ArchivePdfMarkFixture.Create(original, output, count, !pagesLimit);
            string originalHash = Hash(original);
            long bytes = new FileInfo(output).Length;
            string sealedHash = Hash(output);
            var result = ArchiveReleaseMetadataWriter.Write(fixture.Plan, fixture.Receipt);
            Assert.True(pagesLimit || bytes > 64L * 1024 * 1024);
            Assert.Equal(sealedHash, ArchivePdfMarkFixture.Hash(output, bytes)); Assert.Equal(originalHash, Hash(original));
            Assert.InRange(result.Bytes - bytes, 1, 4096); Assert.Equal(2, Directory.GetFiles(root).Length);
            using var document = UglyToad.PdfPig.PdfDocument.Open(output);
            Assert.Equal(count, document.NumberOfPages);
            Assert.Equal("existing keywords Ω " + fixture.Plan.ReleaseMark!.Value, document.Information.Keywords);
            Assert.Equal("preserved title", document.Information.Title);
            Assert.Contains("kept vector text", document.GetPage(1).Text);
            Assert.Contains(document.GetPage(1).GetAnnotations(), annotation => annotation.Content == "preserved note");
        }
        finally
        {
            string full = Path.GetFullPath(root);
            if (Path.GetDirectoryName(full) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())))
                throw new InvalidOperationException("Invalid owned PDF budget root.");
            Directory.Delete(full, true);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompressedInfoAndPredictorXrefKeepCustomMetadataAcrossTwoAppends(bool large)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-MarkXref-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string original = Path.Combine(root, "original.pdf"), output = Path.Combine(root, "prepared.pdf");
            var fixture = ArchivePdfMarkFixture.Create(original, output, 1, large, true);
            var first = ArchiveReleaseMetadataWriter.Write(fixture.Plan, fixture.Receipt);
            var second = ArchiveReleaseMetadataWriter.Write(fixture.Plan, first);
            Assert.Equal(fixture.Receipt.Sha256, ArchivePdfMarkFixture.Hash(output, fixture.Receipt.Bytes));
            using var document = UglyToad.PdfPig.PdfDocument.Open(output);
            Assert.Equal("existing keywords Ω " + fixture.Plan.ReleaseMark!.Value + " " + fixture.Plan.ReleaseMark.Value, document.Information.Keywords);
            Assert.Equal("preserved title", document.Information.Title);
            Assert.True(second.Bytes > first.Bytes);
            // The unknown nested information entry is copied verbatim rather than dropped by a metadata whitelist.
            using var file = File.OpenRead(output); file.Position = fixture.Receipt.Bytes;
            using var text = new StreamReader(file, System.Text.Encoding.Latin1);
            Assert.Contains("/Custom << /Nested (escaped \\( sentinel \\)) /Array [42 false <00FF>] >>", text.ReadToEnd());
        }
        finally { DeleteOwnedRoot(root); }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExhaustedOutputBudgetOrPrecancelCannotChangePreparedPrefix(bool cancelled)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-MarkXref-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            string original = Path.Combine(root, "original.pdf"), output = Path.Combine(root, "prepared.pdf");
            var fixture = ArchivePdfMarkFixture.Create(original, output, 1, false);
            if (cancelled)
            {
                using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
                Assert.Throws<OperationCanceledException>(() => ArchiveReleaseMetadataWriter.Write(fixture.Plan, fixture.Receipt, cancellation.Token));
            }
            else Assert.Throws<UnsupportedDocumentFeaturesException>(() => ArchiveReleaseMetadataWriter.Write(fixture.Plan with { MaximumBytes = fixture.Receipt.Bytes }, fixture.Receipt));
            Assert.Equal(fixture.Receipt.Sha256, Hash(output)); Assert.Equal(fixture.Receipt.Sha256, Hash(original));
            Assert.Equal(fixture.Receipt.Bytes, new FileInfo(output).Length);
        }
        finally { DeleteOwnedRoot(root); }
    }
    private static void DeleteOwnedRoot(string root)
    {
        string full = Path.GetFullPath(root), intended = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (Path.GetDirectoryName(full) != intended || !Path.GetFileName(full).StartsWith("DocView-MarkXref-", StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid owned PDF metadata fixture root.");
        Directory.Delete(full, true);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
