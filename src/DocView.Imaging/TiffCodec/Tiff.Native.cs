using System.Runtime.ExceptionServices;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DocView.Imaging.TiffCodec;

internal sealed unsafe class Tiff : IDisposable
{
    private static readonly Lazy<DocView.Imaging.Contracts.TiffBackendIdentity> identity = new(CreateIdentity);
    internal static DocView.Imaging.Contracts.TiffBackendIdentity Identity() => identity.Value;
    private static DocView.Imaging.Contracts.TiffBackendIdentity CreateIdentity()
    {
        Native.EnsureLoaded();
        (int Scheme, string Name)[] codecs = [(1,"None"),(3,"CCITT-G3"),(4,"CCITT-G4"),(5,"LZW"),(6,"OldJPEG"),(7,"JPEG"),(8,"Deflate"),(32773,"PackBits")];
        return new("Native", Marshal.PtrToStringUTF8(Native.dv_version()) ?? throw new InvalidDataException("Native libtiff version is unavailable."), Native.dv_abi(), false,
            codecs.Where(codec => Native.dv_codec(codec.Scheme) != 0).Select(codec => codec.Name).ToArray());
    }
    private readonly Handle handle;
    private static TResult Timed<TResult>(string stage, Func<TResult> action) { using var timing = TiffDiagnostics.Measure(stage); return action(); }
    private readonly State state;
    private Tiff(Handle handle, State state) { this.handle = handle; this.state = state; }
    internal static Tiff? Open(string path, string mode)
    {
        using var timing = TiffDiagnostics.Measure("MetadataDirectory");
        var stream = new FileStream(path, mode.StartsWith('r') ? FileMode.Open : FileMode.Create,
            mode.StartsWith('r') ? FileAccess.Read : FileAccess.ReadWrite, mode.StartsWith('r') ? FileShare.Read : FileShare.None, bufferSize: 1);
        try
        {
            if (mode.StartsWith('r'))
            {
                Span<byte> header = stackalloc byte[4]; stream.ReadExactly(header); stream.Position = 0;
                if (header.SequenceEqual(new byte[] { 73, 73, 43, 0 }) || header.SequenceEqual(new byte[] { 77, 77, 0, 43 }))
                    throw new NotSupportedException("BigTIFF is outside DocView's classic TIFF capability.");
            }
            return ClientOpen("DocView-private-file", mode, stream, new TiffStream());
        }
        catch { stream.Dispose(); throw; }
    }
    internal static Tiff? ClientOpen(string name, string mode, object data, TiffStream stream)
    {
        _ = name;
        try
        {
            if (mode.StartsWith('r'))
            {
                byte[] header = new byte[4]; int count = 0;
                stream.Seek(data, 0, SeekOrigin.Begin);
                while (count < header.Length)
                {
                    int read = stream.Read(data, header, count, header.Length - count);
                    if (read == 0) throw new EndOfStreamException();
                    count += read;
                }
                stream.Seek(data, 0, SeekOrigin.Begin);
                if (header.AsSpan().SequenceEqual(new byte[] { 73, 73, 43, 0 }) || header.AsSpan().SequenceEqual(new byte[] { 77, 77, 0, 43 }))
                    throw new NotSupportedException("BigTIFF is outside DocView's classic TIFF capability.");
            }
        }
        catch { stream.Close(data); throw; }
        Native.EnsureLoaded();
        var state = new State(data, stream);
        var root = GCHandle.Alloc(state);
        // The duplicated synchronous read handle keeps Unicode/share-read admission and avoids
        // a managed callback for every tiny directory read. Bounded writers still use rooted callbacks.
        IntPtr pointer;
        try
        {
            pointer = mode.StartsWith('r') && stream.GetType() == typeof(TiffStream) && data is FileStream source && !source.IsAsync && OperatingSystem.IsWindows()
                ? Native.dv_open_file(source.SafeFileHandle, GCHandle.ToIntPtr(root), Native.Read, Native.Write, Native.Seek, Native.Close, Native.Size)
                : Native.dv_open(mode, GCHandle.ToIntPtr(root), Native.Read, Native.Write, Native.Seek, Native.Close, Native.Size);
        }
        catch
        {
            root.Free();
            stream.Close(data);
            throw;
        }
        if (pointer == IntPtr.Zero)
        {
            root.Free();
            try { state.ThrowPending(); } finally { stream.Close(data); }
            return null;
        }
        return new(new Handle(pointer, root), state);
    }
    private int Result(int result) { state.ThrowPending(); return result; }
    private int SizeResult(long result) { state.ThrowPending(); return result >= 0 && result <= int.MaxValue ? (int)result : throw new InvalidDataException("TIFF size exceeds the supported codec boundary."); }
 internal int NumberOfDirectories() => Timed("MetadataDirectory",()=>SizeResult(Native.dv_count(handle)));
 internal bool SetDirectory(short index) => Timed("MetadataDirectory",()=>Result(Native.dv_directory(handle, index)) != 0);
 internal bool SetSubDirectory(long offset) => Timed("MetadataDirectory",()=>Result(Native.dv_subdirectory(handle, offset)) != 0);
    internal long CurrentDirOffset() { using var timing = TiffDiagnostics.Measure("MetadataDirectory"); var result = Native.dv_offset(handle); state.ThrowPending(); return result; }
 internal bool ReadDirectory() => Timed("MetadataDirectory",()=>Result(Native.dv_read_directory(handle)) != 0);
    internal bool IsTiled() => Native.dv_is_tiled(handle) != 0;
    internal bool IsMSB2LSB() => Native.dv_is_msb(handle) != 0;
    internal int ScanlineSize() => SizeResult(Native.dv_scanline(handle));
    internal int TileRowSize() => SizeResult(Native.dv_tile_row(handle));
    internal int NumberOfTiles() => SizeResult(Native.dv_tiles(handle));
    internal bool IsMissingRasterBlock(int index)
    {
        using var timing = TiffDiagnostics.Measure("MetadataDirectory");
        int result = Result(Native.dv_missing_block(handle, index));
        return result >= 0 ? result != 0 : throw new InvalidDataException("Invalid TIFF block table.");
    }
    internal bool ReadRGBAStrip(int row, int[] pixels) { using var timing = TiffDiagnostics.Measure("ReadDecodeCombined"); fixed (int* p = pixels) return Result(Native.dv_rgba_strip(handle, row, p, pixels.Length)) != 0; }
    internal bool ReadRGBATile(int x, int y, int[] pixels) { using var timing = TiffDiagnostics.Measure("ReadDecodeCombined"); fixed (int* p = pixels) return Result(Native.dv_rgba_tile(handle, x, y, p, pixels.Length)) != 0; }
 internal int ReadEncodedStrip(int index, byte[] bytes, int offset, int count) => Timed("ReadDecodeCombined",()=>ReadEncoded(0, index, bytes, offset, count));
 internal int ReadEncodedTile(int index, byte[] bytes, int offset, int count) => Timed("ReadDecodeCombined",()=>ReadEncoded(1, index, bytes, offset, count));
    internal int ReadEncodedStripStrict(int index, byte[] bytes, int count)
    {
        if (count < 0 || count > bytes.Length) throw new ArgumentOutOfRangeException(nameof(count));
        using var timing = TiffDiagnostics.Measure("ReadDecodeCombined");
        try { fixed (byte* p = bytes) { long result = Native.dv_read_encoded_strict(handle, index, p, count); state.ThrowPending(); return checked((int)result); } }
        catch (EntryPointNotFoundException) { throw new UnsupportedDocumentFeaturesException(DocView.Imaging.Contracts.NativeOutputRefusal.TiffSamples); }
    }
    private int ReadEncoded(int tiled, int index, byte[] bytes, int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset); ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset > bytes.Length - count) throw new ArgumentOutOfRangeException(nameof(count));
        fixed (byte* p = bytes) { long result = Native.dv_read_encoded(handle, tiled, index, p + offset, count); state.ThrowPending(); return checked((int)result); }
    }
    internal int WriteEncodedTile(int index, byte[] bytes, int count)
    {
        using var timing = TiffDiagnostics.Measure("Encode", inclusive: true);
        if (count < 0 || count > bytes.Length) throw new ArgumentOutOfRangeException(nameof(count));
        fixed (byte* p = bytes) { long result = Native.dv_write_tile(handle, index, p, count); state.ThrowPending(); return checked((int)result); }
    }
 internal bool WriteDirectory() => Timed("Encode",()=>Result(Native.dv_write_directory(handle)) != 0);
 internal FieldValue[]? GetField(TiffTag tag) => Get(tag, false);
 internal FieldValue[]? GetFieldDefaulted(TiffTag tag) => Get(tag, true);
    private FieldValue[]? Get(TiffTag tag, bool defaulted)
    {
        using var timing = TiffDiagnostics.Measure("MetadataDirectory");
        uint number = (uint)tag;
        if (Result(Native.dv_get_integer(handle, number, defaulted ? 1 : 0, out uint integer)) != 0) return [new(integer)];
        if (tag is TiffTag.XRESOLUTION or TiffTag.YRESOLUTION)
            return Result(Native.dv_get_float(handle, number, out double value)) != 0 ? [new(value)] : null;
        if (tag == TiffTag.PAGENUMBER)
            return Result(Native.dv_get_pair(handle, number, out ushort a, out ushort b)) != 0 ? [new(a), new(b)] : null;
        if (tag == TiffTag.COLORMAP)
        {
            Result(Native.dv_get_integer(handle, (uint)TiffTag.BITSPERSAMPLE, 1, out uint nativeBits));
            int bits = checked((int)nativeBits);
            if (bits is < 1 or > 16) return null;
            var r = new ushort[1 << bits]; var g = new ushort[r.Length]; var b = new ushort[r.Length];
            fixed (ushort* rp = r, gp = g, bp = b)
                return Result(Native.dv_get_colormap(handle, rp, gp, bp, r.Length)) > 0 ? [new(r), new(g), new(b)] : null;
        }
        if (tag == TiffTag.EXTRASAMPLES)
        {
            ushort[] values = new ushort[16]; int count;
            fixed (ushort* p = values) count = Result(Native.dv_get_extras(handle, p, values.Length));
            return count >= 0 ? [new(count), new(values[..count])] : null;
        }
        if (tag == TiffTag.IMAGEDESCRIPTION)
        {
            byte[] text = new byte[4096]; int count;
            fixed (byte* p = text) count = Result(Native.dv_get_text(handle, p, text.Length));
            return count > 0 ? [new(Encoding.UTF8.GetString(text, 0, count - 1))] : null;
        }
        if (number is 291 or 301 or 318 or 319 or 342 or 34675)
            return Result(Native.dv_present(handle, number)) != 0 ? [new(true)] : null;
        return null;
    }
    internal bool SetField(TiffTag tag, params object[] values)
    {
        using var timing = TiffDiagnostics.Measure("MetadataDirectory");
        if (tag is TiffTag.XRESOLUTION or TiffTag.YRESOLUTION)
            return Result(Native.dv_set_float(handle, (uint)tag, Convert.ToDouble(values[0]))) != 0;
        if (tag == TiffTag.PAGENUMBER || (uint)tag == 530)
            return Result(Native.dv_set_pair(handle, (uint)tag, Convert.ToUInt16(values[0]), Convert.ToUInt16(values[1]))) != 0;
        if ((uint)tag == 32932 && values.Length == 2 && values[1] is byte[] bytes)
        {
            int count = Convert.ToInt32(values[0]);
            if (count < 0 || count > bytes.Length) throw new ArgumentOutOfRangeException(nameof(values));
            fixed (byte* p = bytes) return Result(Native.dv_set_wang(handle, p, (uint)count)) != 0;
        }
        return Result(Native.dv_set_integer(handle, (uint)tag, Convert.ToUInt32(values[0]))) != 0;
    }
    internal void MergeFieldInfo(TiffFieldInfo[] fields, int count)
    {
        if (count != 1 || fields.Length != 1 || (uint)fields[0].Tag != 32932 || fields[0].Type != TiffType.BYTE ||
            fields[0].ReadCount != -3 || fields[0].WriteCount != -3 || !fields[0].PassCount)
            throw new NotSupportedException("Only DocView's typed Wang byte-array field is registered by this ABI.");
        if (Result(Native.dv_register_wang(handle)) == 0) throw new InvalidDataException("Wang TIFF field registration failed.");
    }
    public void Dispose() { handle.Dispose(); state.ThrowPending(); }
    internal static void EncodeDeflateTile(Stream output, byte[] pixels, int bits, int channels, int tileSize)
    {
        if (pixels.Length > 1024 * 1024 || tileSize != 256 || bits is not (1 or 2 or 4 or 8 or 16) || channels is < 1 or > 4)
            throw new NotSupportedException("Native tile encode exceeds the bounded sample contract.");
        using var timing = TiffDiagnostics.Measure("Encode");
        byte[] buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
        try
        {
        using var memory = new MemoryStream(buffer, 0, 1024 * 1024, writable: true, publiclyVisible: true);
        memory.SetLength(0);
        var stream = new TileStream();
        ulong offset, length;
        using (var writer = ClientOpen("DocView-private-tile", "wl", memory, stream) ?? throw new InvalidDataException("Native TIFF tile creation failed."))
        {
            bool ok = writer.SetField(TiffTag.IMAGEWIDTH, tileSize) && writer.SetField(TiffTag.IMAGELENGTH, tileSize) &&
                writer.SetField(TiffTag.TILEWIDTH, tileSize) && writer.SetField(TiffTag.TILELENGTH, tileSize) &&
                writer.SetField(TiffTag.BITSPERSAMPLE, bits) && writer.SetField(TiffTag.SAMPLESPERPIXEL, channels) &&
                writer.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG) && writer.SetField(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE) &&
                writer.SetField(TiffTag.PHOTOMETRIC, channels == 1 ? Photometric.MINISBLACK : Photometric.RGB);
            if (!ok || Native.dv_zip_quality(writer.handle, 1) == 0)
                throw new InvalidDataException("Native lossless tile settings failed.");
            long written;
            fixed (byte* p = pixels) written = Native.dv_write_tile(writer.handle, 0, p, pixels.Length);
            writer.state.ThrowPending();
            if (written != pixels.Length ||
                Native.dv_tile_range(writer.handle, out offset, out length) == 0)
                throw new InvalidDataException("Native lossless tile encode failed.");
        }
        if (length == 0 || offset > (ulong)memory.Length || length > (ulong)memory.Length - offset)
            throw new InvalidDataException("Native encoded tile is outside its bound.");
        output.Write(buffer, checked((int)offset), checked((int)length));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }
    private sealed class TileStream : TiffStream
    {
        public override void Close(object data) { }
        public override void Write(object data, byte[] bytes, int offset, int count)
        {
            if (((Stream)data).Position > 1024 * 1024 - count) throw new InvalidDataException("Native TIFF tile exceeded 1 MiB.");
            base.Write(data, bytes, offset, count);
        }
        public override long Seek(object data, long offset, SeekOrigin origin)
        {
            var stream = (Stream)data;
            long position = checked(offset + (origin == SeekOrigin.Current ? stream.Position : origin == SeekOrigin.End ? stream.Length : 0));
            if (position is < 0 or > 1024 * 1024) throw new InvalidDataException("Native TIFF tile seek exceeded its bound.");
            return stream.Seek(offset, origin);
        }
    }
    private sealed class Handle : SafeHandleZeroOrMinusOneIsInvalid
    {
        private readonly GCHandle root;
        internal Handle(IntPtr pointer, GCHandle root) : base(true) { this.root = root; SetHandle(pointer); }
        protected override bool ReleaseHandle() { Native.dv_close(handle); if (root.IsAllocated) root.Free(); return true; }
    }
    private sealed class State(object data, TiffStream stream)
    {
        internal readonly object Data = data;
        internal readonly TiffStream Stream = stream;
        private byte[]? buffer;
        internal byte[] Buffer => buffer ??= new byte[65536];
        private ExceptionDispatchInfo? pending;
        internal void Capture(Exception error) => pending ??= ExceptionDispatchInfo.Capture(error);
        internal void ThrowPending() => pending?.Throw();
    }
    private static class Native
    {
        private const string Dll = "DocView.Tiff.Native.dll";
        static Native()
        {
            NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == Dll ?
                NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, Dll)) : IntPtr.Zero);
        }
        internal static void EnsureLoaded() { if (dv_abi() != 1) throw new InvalidDataException("NATIVE_TIFF_ABI_MISMATCH"); }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate long IoCallback(IntPtr client, IntPtr buffer, long count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate ulong SeekCallback(IntPtr client, ulong offset, int origin);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate int CloseCallback(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate ulong SizeCallback(IntPtr client);
        internal static readonly IoCallback Read = ReadData, Write = WriteData;
        internal static readonly SeekCallback Seek = SeekData;
        internal static readonly CloseCallback Close = CloseData;
        internal static readonly SizeCallback Size = SizeData;
        private static State GetState(IntPtr pointer) => (State)GCHandle.FromIntPtr(pointer).Target!;
        private static long ReadData(IntPtr client, IntPtr buffer, long count)
        {
            var state = GetState(client);
            try
            {
                if (count < 0 || count > 64 * 1024 * 1024) return -1;
                if (state.Stream.GetType() == typeof(TiffStream) && state.Data is FileStream file)
                    return file.ReadAtLeast(new Span<byte>((void*)buffer, checked((int)count)), checked((int)count), throwOnEndOfStream: false);
                if (state.Stream is TileStream && state.Data is MemoryStream memory)
                    return memory.Read(new Span<byte>((void*)buffer, checked((int)count)));
                long total = 0;
                while (total < count)
                {
                    int n = state.Stream.Read(state.Data, state.Buffer, 0, (int)Math.Min(count - total, state.Buffer.Length));
                    if (n <= 0) break;
                    Marshal.Copy(state.Buffer, 0, buffer + checked((int)total), n); total += n;
                }
                return total;
            }
            catch (Exception error) { state.Capture(error); return -1; }
        }
        private static long WriteData(IntPtr client, IntPtr buffer, long count)
        {
            var state = GetState(client);
            try
            {
                if (count < 0 || count > 64 * 1024 * 1024) return -1;
                if (state.Stream is TileStream && state.Data is MemoryStream memory)
                {
                    if (memory.Position > 1024 * 1024 - count) throw new InvalidDataException("Native TIFF tile exceeded 1 MiB.");
                    memory.Write(new ReadOnlySpan<byte>((void*)buffer, checked((int)count)));
                    return count;
                }
                long total = 0;
                while (total < count)
                {
                    int n = (int)Math.Min(count - total, state.Buffer.Length);
                    Marshal.Copy(buffer + checked((int)total), state.Buffer, 0, n);
                    state.Stream.Write(state.Data, state.Buffer, 0, n); total += n;
                }
                return total;
            }
            catch (Exception error) { state.Capture(error); return -1; }
        }
        private static ulong SeekData(IntPtr client, ulong offset, int origin)
        {
            var state = GetState(client);
            try { return checked((ulong)state.Stream.Seek(state.Data, unchecked((long)offset), (SeekOrigin)origin)); }
            catch (Exception error) { state.Capture(error); return ulong.MaxValue; }
        }
        private static int CloseData(IntPtr client)
        {
            var state = GetState(client);
            try { state.Stream.Close(state.Data); return 0; }
            catch (Exception error) { state.Capture(error); return -1; }
        }
        private static ulong SizeData(IntPtr client)
        {
            var state = GetState(client);
            try { return checked((ulong)state.Stream.Size(state.Data)); }
            catch (Exception error) { state.Capture(error); return 0; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_abi")] private static extern int Call_dv_abi();
        internal static int dv_abi()
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_abi(); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_version")] private static extern IntPtr Call_dv_version();
        internal static IntPtr dv_version()
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_version(); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_codec")] private static extern int Call_dv_codec(int scheme);
        internal static int dv_codec(int scheme)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_codec(scheme); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_open")] private static extern IntPtr Call_dv_open([MarshalAs(UnmanagedType.LPUTF8Str)] string mode, IntPtr client, IoCallback read, IoCallback write, SeekCallback seek, CloseCallback close, SizeCallback size);
        internal static IntPtr dv_open([MarshalAs(UnmanagedType.LPUTF8Str)] string mode, IntPtr client, IoCallback read, IoCallback write, SeekCallback seek, CloseCallback close, SizeCallback size)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_open(mode, client, read, write, seek, close, size); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_open_file")] private static extern IntPtr Call_dv_open_file(SafeFileHandle file, IntPtr client, IoCallback read, IoCallback write, SeekCallback seek, CloseCallback close, SizeCallback size);
        internal static IntPtr dv_open_file(SafeFileHandle file, IntPtr client, IoCallback read, IoCallback write, SeekCallback seek, CloseCallback close, SizeCallback size)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_open_file(file, client, read, write, seek, close, size); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_close")] private static extern void Call_dv_close(IntPtr handle);
        internal static void dv_close(IntPtr handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { Call_dv_close(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_directory")] private static extern int Call_dv_directory(Handle handle, int index);
        internal static int dv_directory(Handle handle, int index)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_directory(handle, index); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_subdirectory")] private static extern int Call_dv_subdirectory(Handle handle, long offset);
        internal static int dv_subdirectory(Handle handle, long offset)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_subdirectory(handle, offset); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_offset")] private static extern long Call_dv_offset(Handle handle);
        internal static long dv_offset(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_offset(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_read_directory")] private static extern int Call_dv_read_directory(Handle handle);
        internal static int dv_read_directory(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_read_directory(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_count")] private static extern int Call_dv_count(Handle handle);
        internal static int dv_count(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_count(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_is_tiled")] private static extern int Call_dv_is_tiled(Handle handle);
        internal static int dv_is_tiled(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_is_tiled(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_is_msb")] private static extern int Call_dv_is_msb(Handle handle);
        internal static int dv_is_msb(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_is_msb(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_scanline")] private static extern long Call_dv_scanline(Handle handle);
        internal static long dv_scanline(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_scanline(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_tile_row")] private static extern long Call_dv_tile_row(Handle handle);
        internal static long dv_tile_row(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_tile_row(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_tiles")] private static extern long Call_dv_tiles(Handle handle);
        internal static long dv_tiles(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_tiles(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_rgba_strip")] private static extern int Call_dv_rgba_strip(Handle handle, int row, int* pixels, int capacity);
        internal static int dv_rgba_strip(Handle handle, int row, int* pixels, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_rgba_strip(handle, row, pixels, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_rgba_tile")] private static extern int Call_dv_rgba_tile(Handle handle, int x, int y, int* pixels, int capacity);
        internal static int dv_rgba_tile(Handle handle, int x, int y, int* pixels, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_rgba_tile(handle, x, y, pixels, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_read_encoded_strict")] private static extern long Call_dv_read_encoded_strict(Handle handle, int index, byte* bytes, int count);
        internal static long dv_read_encoded_strict(Handle handle, int index, byte* bytes, int count)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_read_encoded_strict(handle, index, bytes, count); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_read_encoded")] private static extern long Call_dv_read_encoded(Handle handle, int tiled, int index, byte* bytes, int count);
        internal static long dv_read_encoded(Handle handle, int tiled, int index, byte* bytes, int count)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_read_encoded(handle, tiled, index, bytes, count); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_write_tile")] private static extern long Call_dv_write_tile(Handle handle, int index, byte* bytes, int count);
        internal static long dv_write_tile(Handle handle, int index, byte* bytes, int count)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_write_tile(handle, index, bytes, count); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_write_directory")] private static extern int Call_dv_write_directory(Handle handle);
        internal static int dv_write_directory(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_write_directory(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_integer")] private static extern int Call_dv_get_integer(Handle handle, uint tag, int defaulted, out uint value);
        internal static int dv_get_integer(Handle handle, uint tag, int defaulted, out uint value)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_integer(handle, tag, defaulted, out value); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_float")] private static extern int Call_dv_get_float(Handle handle, uint tag, out double value);
        internal static int dv_get_float(Handle handle, uint tag, out double value)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_float(handle, tag, out value); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_pair")] private static extern int Call_dv_get_pair(Handle handle, uint tag, out ushort a, out ushort b);
        internal static int dv_get_pair(Handle handle, uint tag, out ushort a, out ushort b)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_pair(handle, tag, out a, out b); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_colormap")] private static extern int Call_dv_get_colormap(Handle handle, ushort* r, ushort* g, ushort* b, int capacity);
        internal static int dv_get_colormap(Handle handle, ushort* r, ushort* g, ushort* b, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_colormap(handle, r, g, b, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_extras")] private static extern int Call_dv_get_extras(Handle handle, ushort* values, int capacity);
        internal static int dv_get_extras(Handle handle, ushort* values, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_extras(handle, values, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_get_text")] private static extern int Call_dv_get_text(Handle handle, byte* bytes, int capacity);
        internal static int dv_get_text(Handle handle, byte* bytes, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_get_text(handle, bytes, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_present")] private static extern int Call_dv_present(Handle handle, uint tag);
        internal static int dv_present(Handle handle, uint tag)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_present(handle, tag); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_set_integer")] private static extern int Call_dv_set_integer(Handle handle, uint tag, uint value);
        internal static int dv_set_integer(Handle handle, uint tag, uint value)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_set_integer(handle, tag, value); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_set_float")] private static extern int Call_dv_set_float(Handle handle, uint tag, double value);
        internal static int dv_set_float(Handle handle, uint tag, double value)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_set_float(handle, tag, value); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_set_pair")] private static extern int Call_dv_set_pair(Handle handle, uint tag, ushort a, ushort b);
        internal static int dv_set_pair(Handle handle, uint tag, ushort a, ushort b)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_set_pair(handle, tag, a, b); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_register_wang")] private static extern int Call_dv_register_wang(Handle handle);
        internal static int dv_register_wang(Handle handle)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_register_wang(handle); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_set_wang")] private static extern int Call_dv_set_wang(Handle handle, byte* bytes, uint count);
        internal static int dv_set_wang(Handle handle, byte* bytes, uint count)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_set_wang(handle, bytes, count); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_read_raw_tile")] private static extern long Call_dv_read_raw_tile(Handle handle, byte* bytes, int capacity);
        internal static long dv_read_raw_tile(Handle handle, byte* bytes, int capacity)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_read_raw_tile(handle, bytes, capacity); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_zip_quality")] private static extern int Call_dv_zip_quality(Handle handle, int quality);
        internal static int dv_zip_quality(Handle handle, int quality)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_zip_quality(handle, quality); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_missing_block")] private static extern int Call_dv_missing_block(Handle handle, int index);
        internal static int dv_missing_block(Handle handle, int index)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_missing_block(handle, index); }
            catch { interval?.Failed(); throw; }
        }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "dv_tile_range")] private static extern int Call_dv_tile_range(Handle handle, out ulong offset, out ulong count);
        internal static int dv_tile_range(Handle handle, out ulong offset, out ulong count)
        {
            using var interval = TiffDiagnostics.MeasureLibrary("NativeLibtiffShim");
            try { return Call_dv_tile_range(handle, out offset, out count); }
            catch { interval?.Failed(); throw; }
        }
    }
}
