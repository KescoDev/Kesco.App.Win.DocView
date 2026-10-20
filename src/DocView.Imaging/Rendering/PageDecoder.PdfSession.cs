using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

public sealed partial class PageDecoder
{
    private ReadOnlyPdfSession? readOnlyPdf;
    /// <summary>Retains one parsed read-only PDF; source views are borrowed only for the current serialized request.</summary>
    /// <remarks>PDFium's custom reader copies requested ranges into codec-owned buffers. No document byte array,
    /// source file handle or mapped view is retained while idle. Editing/color projections use separate documents.</remarks>
    private sealed unsafe class ReadOnlyPdfSession : IDisposable
    {
        private readonly FPDF_FILEACCESS access;
        private readonly PDFiumCore.Delegates.Func_int___IntPtr_ulong_bytePtr_ulong reader;
        private SourceSnapshotStream? current;
        private readonly long length;
        internal Guid Generation { get; }
        internal FpdfDocumentT? Document { get; private set; }
        internal long ReadCalls { get; private set; }
        internal long ReadBytes { get; private set; }
        internal ReadOnlyPdfSession(Guid generation, long length)
        {
            Generation = generation; this.length = length;
            reader = ReadBlock;
            access = new() { MFileLen = checked((ulong)length), MGetBlock = reader, MParam = IntPtr.Zero };
        }
        internal FpdfDocumentT Bind(SourceSnapshotStream source)
        {
            if (current is not null || source.Length != length) throw new InvalidOperationException("PDF source lifetime mismatch.");
            current = source;
            ReadCalls = ReadBytes = 0;
            try { return Document ??= fpdfview.FPDF_LoadCustomDocument(access, null) ?? throw new InvalidDataException("PDF cannot be opened."); }
            catch { current = null; throw; }
        }
        internal void Unbind() => current = null;
        private int ReadBlock(IntPtr _, ulong position, byte* destination, ulong count)
        {
            try
            {
                if (current is null || position > (ulong)length || count > (ulong)length - position || count > long.MaxValue) return 0;
                Buffer.MemoryCopy((byte*)current.Address + checked((long)position), destination, checked((long)count), checked((long)count));
                ReadCalls++;
                ReadBytes = checked(ReadBytes + (long)count);
                return 1;
            }
            catch { return 0; } // Managed exceptions must never cross the native callback boundary.
        }
        public void Dispose()
        {
            try { if (Document is { } document) { Document = null; fpdfview.FPDF_CloseDocument(document); } }
            finally { current = null; access.Dispose(); GC.KeepAlive(reader); }
        }
    }
}
