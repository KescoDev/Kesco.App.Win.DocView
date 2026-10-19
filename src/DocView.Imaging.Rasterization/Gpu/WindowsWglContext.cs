using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Аппаратный контекст OpenGL только Windows для изолированного рисования, без зависимостей от WPF, WinForms и GDI+.</summary>
/// <remarks>Owns an invisible private CS_OWNDC window, device context, HGLRC, Skia interface/context and one
/// system-library reference. All resources are created/disposed on the worker's single thread. GDI functions
/// only select the native pixel format; no document is drawn through GDI. Context creation failure is an
/// ordinary CPU fallback. Driver stalls/crashes are contained by the parent's worker job/deadline.</remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsWglContext : ISkiaGpuContext
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly string className = "DocView.PrivateGpu." + Guid.NewGuid().ToString("N");
    private readonly WindowProcedure procedure = DefWindowProc;
    private IntPtr window, dc, gl, module;
    private readonly IntPtr instance = GetModuleHandle(null);
    private ushort windowClass;
    private GRGlInterface? api;
    private GRContext? context;

    private WindowsWglContext() { }

    /// <summary>Создаёт контекст драйвера. Возвращает null при отсутствующем, неподдерживаемом и только программном драйвере.</summary>
    /// <remarks>No adapter name is logged or used as proof of compatibility. The renderer performs the actual
    /// Skia target/readback probe after this factory. The returned value transfers disposal to that renderer.</remarks>
    public static ISkiaGpuContext? TryCreate()
    {
        var result = new WindowsWglContext();
        try
        {
            // Фиксированный путь ОС исключает поиск DLL в рабочем каталоге. Сторонние собственные пакеты не загружаются.
            result.module = NativeLibrary.Load(Path.Combine(Environment.SystemDirectory, "opengl32.dll"));
            var descriptor = new WindowClass { Style = 0x20, Procedure = Marshal.GetFunctionPointerForDelegate(result.procedure), ClassName = result.className, Instance = result.instance };
            result.windowClass = RegisterClass(ref descriptor);
            if (result.windowClass == 0) throw new NotSupportedException("GPU window class unavailable.");
            result.window = CreateWindowEx(0, result.className, "", 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, result.instance, IntPtr.Zero);
            if (result.window == IntPtr.Zero) throw new NotSupportedException("GPU window unavailable.");
            result.dc = GetDC(result.window);
            var format = new PixelFormat { Size = 40, Version = 1, Flags = 0x24, ColorBits = 32, AlphaBits = 8 };
            int index = ChoosePixelFormat(result.dc, ref format);
            if (index == 0 || DescribePixelFormat(result.dc, index, 40, out format) == 0 ||
                (format.Flags & 0x40) != 0 || (format.Flags & 0x24) != 0x24 || !SetPixelFormat(result.dc, index, ref format))
                throw new NotSupportedException("Hardware pixel format unavailable.");
            result.gl = wglCreateContext(result.dc);
            if (result.gl == IntPtr.Zero || !result.MakeCurrent()) throw new NotSupportedException("Hardware context unavailable.");
            string renderer = Marshal.PtrToStringAnsi(glGetString(0x1F01)) ?? "";
            if (renderer.Length == 0 || new[] { "llvmpipe", "softpipe", "swiftshader", "software", "gdi generic" }
                .Any(value => renderer.Contains(value, StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("Software OpenGL is not hardware acceleration.");
            result.api = GRGlInterface.CreateOpenGl(result.Resolve) ?? throw new NotSupportedException("Skia GL interface unavailable.");
            result.context = GRContext.CreateGl(result.api) ?? throw new NotSupportedException("Skia GL context unavailable.");
            return result;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { result.Dispose(); return null; }
    }

    /// <inheritdoc/>
    public GRContext Context => context ?? throw new ObjectDisposedException(nameof(WindowsWglContext));
    /// <inheritdoc/>
    public bool MakeCurrent() => thread == Environment.CurrentManagedThreadId && gl != IntPtr.Zero && wglMakeCurrent(dc, gl);

    /// <summary>Определяет точки входа расширений и ядра из текущего драйвера, затем явно загруженного модуля ОС.</summary>
    private IntPtr Resolve(string name)
    {
        IntPtr address = wglGetProcAddress(name);
        if (address != IntPtr.Zero && address != (IntPtr)1 && address != (IntPtr)2 && address != (IntPtr)3 && address != (IntPtr)(-1)) return address;
        return NativeLibrary.TryGetExport(module, name, out address) ? address : IntPtr.Zero;
    }

    /// <summary>Закрывает ресурсы в обратном порядке зависимостей. Графический контекст другого потока не уничтожает.</summary>
    public void Dispose()
    {
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("GPU context thread mismatch.");
        try
        {
            if (context is not null && !MakeCurrent()) context.AbandonContext();
            context?.Dispose(); context = null; api?.Dispose(); api = null;
        }
        finally
        {
            if (gl != IntPtr.Zero) { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(gl); gl = IntPtr.Zero; }
            if (dc != IntPtr.Zero) { ReleaseDC(window, dc); dc = IntPtr.Zero; }
            if (window != IntPtr.Zero) { DestroyWindow(window); window = IntPtr.Zero; }
            if (windowClass != 0) { UnregisterClass(className, instance); windowClass = 0; }
            if (module != IntPtr.Zero) { NativeLibrary.Free(module); module = IntPtr.Zero; }
            GC.KeepAlive(procedure);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style; public IntPtr Procedure; public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background, MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
    }
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct PixelFormat
    {
        [FieldOffset(0)] public ushort Size;
        [FieldOffset(2)] public ushort Version;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(9)] public byte ColorBits;
        [FieldOffset(16)] public byte AlphaBits;
    }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode)] private static extern ushort RegisterClass(ref WindowClass value);
    [DllImport("user32.dll", EntryPoint = "UnregisterClassW", CharSet = CharSet.Unicode)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint exStyle, string className, string name, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("gdi32.dll")] private static extern int ChoosePixelFormat(IntPtr dc, ref PixelFormat format);
    [DllImport("gdi32.dll")] private static extern int DescribePixelFormat(IntPtr dc, int index, uint size, out PixelFormat format);
    [DllImport("gdi32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetPixelFormat(IntPtr dc, int index, ref PixelFormat format);
    [DllImport("opengl32.dll")] private static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
    [DllImport("opengl32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool wglDeleteContext(IntPtr context);
    [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr wglGetProcAddress(string name);
    [DllImport("opengl32.dll")] private static extern IntPtr glGetString(uint name);
}
