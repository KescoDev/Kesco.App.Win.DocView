using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task PdfPreparationRetainsDistinctBoxesRotationAndSourceSealAcrossReopenedPages()
    {
        string path = Path.Combine(directory, "boxes.pdf");
        WriteGeometryPdf(path, "[30 40 550 760]"); byte[] hash = SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        Assert.Equal(2, source.NativePages.Length); Assert.Equal(720, source.NativePages[0].Width); Assert.Equal(520, source.NativePages[0].Height);
        var native = (NativeEditingPage)source.GetType().GetMethod("NativePage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, [0])!;
        Assert.Equal(new NativePdfPage(1, new(10, 20, 610, 820), new(30, 40, 550, 760), new(30, 40, 550, 760)), native.Pdf);
        Assert.Equal(600, source.NativePages[1].Width); Assert.Equal(800, source.NativePages[1].Height);
        Assert.Equal(hash, SHA256.HashData(await File.ReadAllBytesAsync(path)));
        await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task MalformedPdfRefusesAndCleansPartialBeforeAnotherOrdinaryImport()
    {
        string path = Path.Combine(directory, "malformed.pdf"); await File.WriteAllTextAsync(path, "%PDF-1.4\ntruncated synthetic input\n");
        await using var provider = Provider(); using var choice = provider.RegisterImport(path);
        await Assert.ThrowsAsync<DocView.Application.DocumentContentException>(() => provider.OpenImportAsync(choice.Selection, default));
        Assert.Empty(Directory.GetFiles(Path.Combine(directory, "work"), "*", SearchOption.AllDirectories));
        WriteGeometryPdf(Path.Combine(directory, "valid.pdf"), "[30 40 550 760]");
        using var valid = provider.RegisterImport(Path.Combine(directory, "valid.pdf"));
        await using var source = await provider.OpenImportAsync(valid.Selection, default); Assert.Equal(2, source.NativePages.Length);
    }
    private static void WriteGeometryPdf(string path, string crop)
    {
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Count 2 /Kids [3 0 R 4 0 R] >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [10 20 610 820] /CropBox {crop} /Rotate 90 /Resources << >> /Contents 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << >> /Contents 5 0 R >>",
            "<< /Length 22 >>\nstream\n0 0 10 10 re 0.5 g f\n\nendstream"];
        using var file = new FileStream(path, FileMode.CreateNew); long[] offsets = new long[objects.Length + 1];
        void Write(string value) => file.Write(Encoding.ASCII.GetBytes(value));
        Write("%PDF-1.4\n");
        for (int i = 0; i < objects.Length; i++) { offsets[i + 1] = file.Position; Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        long xref = file.Position; Write($"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1)) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
}
