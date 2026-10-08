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
    public void OversizedOrOverpagePreparedPdfRefusesWithoutModifyingBytes(bool pagesLimit)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-MarkBudget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string original = Path.Combine(root, "original.pdf"), output = Path.Combine(root, "prepared.pdf");
            int count = pagesLimit ? 1025 : 1;
            using (var document = new PdfDocument())
            {
                for (int index = 0; index < count; index++) { var page = document.AddPage(); page.Width = PdfSharp.Drawing.XUnit.FromPoint(72); page.Height = PdfSharp.Drawing.XUnit.FromPoint(72); }
                document.Save(original);
            }
            string originalHash = Hash(original);
            File.Copy(original, output);
            if (!pagesLimit) using (var file = File.Open(output, FileMode.Open, FileAccess.Write, FileShare.None)) file.SetLength(64L * 1024 * 1024 + 1);
            long bytes = new FileInfo(output).Length;
            string sealedHash = Hash(output);
            var native = Enumerable.Range(0, count).Select(index => new NativeEditingPage(index, 72, 72, null, null,
                Pdf: new(0, new(0, 0, 72, 72), null, new(0, 0, 72, 72)))).ToImmutableArray();
            var plan = new NativeOutputPlan([new(original, new FileInfo(original).Length, count, originalHash)],
                native.Select(page => new NativeOutputPage(0, page, new(0, 0, 72, 72), 0)).ToImmutableArray(), output)
            { ReleaseMark = new(1, 1, 1) };
            var receipt = new PreparedNativeOutput(bytes, sealedHash, count, false, native);
            Assert.Throws<UnsupportedDocumentFeaturesException>(() => ArchiveReleaseMetadataWriter.Write(plan, receipt));
            Assert.Equal(sealedHash, Hash(output)); Assert.Equal(originalHash, Hash(original));
            Assert.Equal(bytes, new FileInfo(output).Length); Assert.Equal(2, Directory.GetFiles(root).Length);
        }
        finally
        {
            string full = Path.GetFullPath(root);
            if (Path.GetDirectoryName(full) != Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())))
                throw new InvalidOperationException("Invalid owned PDF budget root.");
            Directory.Delete(full, true);
        }
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
