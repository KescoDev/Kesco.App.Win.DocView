using System.IO;
using System.Text;
using DocView.Application;
using DocView.Domain;

internal static class Fixtures
{
    internal static void Pdf(string path, int pages = 96)
    {
        using var file = File.Create(path); var offsets = new List<long> { 0 };
        void Write(string value) => file.Write(Encoding.ASCII.GetBytes(value));
        void Object(int id, string value) { offsets.Add(file.Position); Write($"{id} 0 obj\n{value}\nendobj\n"); }
        Write("%PDF-1.4\n"); Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Object(2, $"<< /Type /Pages /Count {pages} /Kids [{string.Join(' ', Enumerable.Range(0, pages).Select(p => $"{3 + 2 * p} 0 R"))}] >>");
        for (int p = 0; p < pages; p++)
        {
            int id = 3 + 2 * p;
            Object(id, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << >> /Contents {id + 1} 0 R >>");
            string stream = $"{(p % 2 == 0 ? "0.8 0.2 0.1" : "0.1 0.3 0.8")} rg 0 0 600 800 re f\n";
            Object(id + 1, $"<< /Length {stream.Length} >>\nstream\n{stream}endstream");
        }
        long xref = file.Position; Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Skip(1)) Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
    internal static void Tiff(string path, int pages = 96)
    {
        using var file = new BinaryWriter(File.Create(path));
        const int width = 64, height = 96, bytes = width * height, entries = 9, ifdBytes = 2 + entries * 12 + 4;
        file.Write((ushort)0x4949); file.Write((ushort)42); file.Write((uint)8);
        for (int p = 0; p < pages; p++)
        {
            uint offset = (uint)(8 + p * (ifdBytes + bytes)); file.Write((ushort)entries);
            void Tag(ushort id, ushort type, uint count, uint value) { file.Write(id); file.Write(type); file.Write(count); file.Write(value); }
            Tag(256, 4, 1, width); Tag(257, 4, 1, height); Tag(258, 3, 1, 8); Tag(259, 3, 1, 1);
            Tag(262, 3, 1, 1); Tag(273, 4, 1, offset + ifdBytes); Tag(277, 3, 1, 1); Tag(278, 4, 1, height); Tag(279, 4, 1, bytes);
            file.Write(p + 1 == pages ? 0u : offset + ifdBytes + bytes);
            file.Write(Enumerable.Repeat((byte)(p % 2 == 0 ? 40 : 180), bytes).ToArray());
        }
    }
}

internal sealed class FixtureReader(DocumentImageMetadata image, string root) : IDocumentContentReader, IArchiveLocationProvider, IDocumentPageRotationReader
{
    internal long Reads;
    public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
    { Reads++; token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentContentSnapshot?>(new(image.DocumentId, image.ImageId, false, [image])); }
    public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int source, int page, CancellationToken token)
    { Reads++; token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentImagePage?>(new(image, 0)); }
    Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int document, int source, CancellationToken token)
    { Reads++; token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "owned fixture", root, true)]); }
    public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int source, IReadOnlyList<int> pages, CancellationToken token)
    { Reads++; token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyDictionary<int, int>>(pages.ToDictionary(p => p, _ => 0)); }
}

internal sealed class Authors : IEditingAnnotationAuthorReader
{ public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Task.FromResult<EditingAnnotationAuthor?>(null); }
internal sealed class Drafts : DocView.Presentation.Core.IEditingDraftInteraction
{ public Task<DocView.Presentation.Core.EditingDraftChoice> ReviewAsync(DocView.Presentation.Core.EditingDraftReview review, CancellationToken token) => Task.FromResult(DocView.Presentation.Core.EditingDraftChoice.Cancel); }
