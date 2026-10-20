using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DocView.Imaging.Contracts;

/// <summary>Worker-local section reference without document bytes or source paths; decoder rights are read-only.</summary>
public sealed record SourceSnapshotReference(Guid Generation, long SectionHandle, long Bytes, PageFileStamp Stamp);

/// <summary>Owns one worker-local view of an anonymous memory section and closes the transferred handle.</summary>
/// <remarks>The sender duplicates only SECTION_MAP_READ rights. The section has no public name or backing file.
/// A request owns its view until all native readers, including PDFium documents, have closed.</remarks>
public sealed unsafe class SourceSnapshotStream : UnmanagedMemoryStream
{
    private readonly SafeFileHandle section;
    private readonly IntPtr view;
    private int released;
    private SourceSnapshotStream(SourceSnapshotReference source, bool admission = false)
    {
        section = new(new IntPtr(source.SectionHandle), ownsHandle: true);
        try
        {
            if (!OperatingSystem.IsWindows() || source.Generation == Guid.Empty || source.SectionHandle is 0 or -1 ||
                source.Bytes <= 0 || source.Stamp.Bytes != source.Bytes || !source.Stamp.IsValid)
                throw new InvalidDataException("Invalid source snapshot reference.");
            view = MapViewOfFile(section, admission ? 2u : 4u, 0, 0, checked((nuint)source.Bytes));
            if (view == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            Initialize((byte*)view, source.Bytes, source.Bytes, admission ? FileAccess.Write : FileAccess.Read);
        }
        catch { released = 1; if (view != IntPtr.Zero) UnmapViewOfFile(view); section.Dispose(); throw; }
    }
    /// <summary>Consumes exactly one transferred worker-local handle, including on failed admission.</summary>
    public static SourceSnapshotStream Open(SourceSnapshotReference source) => new(source);
    /// <summary>Consumes a write-only section handle in the one-shot admission host, before publication.</summary>
    public static SourceSnapshotStream OpenForAdmission(SourceSnapshotReference source) => new(source, admission: true);
    /// <summary>Address borrowed only while this stream remains alive; PDFium must close before disposal.</summary>
    public IntPtr Address => view;
    /// <summary>Borrows an independent seek cursor; the containing snapshot must outlive this reader.</summary>
    public Stream CreateReader() => new UnmanagedMemoryStream((byte*)view, Length, Length, FileAccess.Read);
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Interlocked.Exchange(ref released, 1) == 0)
        { if (view != IntPtr.Zero) UnmapViewOfFile(view); section?.Dispose(); }
    }
    ~SourceSnapshotStream() { Dispose(false); }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(SafeFileHandle file, uint access, uint high, uint low, nuint bytes);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnmapViewOfFile(IntPtr address);
}
