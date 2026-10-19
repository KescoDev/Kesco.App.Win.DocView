using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Text.RegularExpressions;
using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace DocView.Infrastructure;

/// <summary>Необязательные физические метаданные монитора Windows, отдельные от переносимой геометрии редактора и логического DPI WPF.</summary>
/// <remarks>Reads only current-session display metadata and the exact monitor's protected HKLM EDID value.
/// Enumeration is capped at 32 adapters/two bindings, the binary value at 32 KiB, and all handles are owned/disposed
/// within one off-UI call. Remote/mirrored/ambiguous/unsupported displays return unknown. Caller serializes requests
/// and supplies its deadline. Cancellation cannot interrupt an in-progress synchronous OS/driver call; its Task is
/// always observed until that call returns. No display setting, registry value, driver or document is changed.</remarks>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsPhysicalDisplayReader(ILogger<WindowsPhysicalDisplayReader> logger) : IPhysicalDisplayReader
{
    /// <summary>Выполняет ограниченные синхронные вызовы метаданных ОС в собственном рабочем потоке, а не Dispatcher представления.</summary>
    public async Task<PhysicalDisplayDensity?> ReadAsync(PhysicalDisplayRegion region, CancellationToken cancellationToken)
    {
        region.Validate(); var operation = Guid.NewGuid(); long started = Stopwatch.GetTimestamp();
        logger.LogDebug("Display metadata {OperationId} started", operation);
        try
        {
            var result = await Task.Run(() => Read(region, cancellationToken), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogDebug("Display metadata {OperationId} ended {Outcome} in {ElapsedMs} ms", operation,
                result is null ? "Unknown" : "Reported", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("Display metadata {OperationId} ended {Outcome} in {ElapsedMs} ms", operation,
                "Cancelled", Stopwatch.GetElapsedTime(started).TotalMilliseconds); throw;
        }
        catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException or ExternalException)
        {
            logger.LogWarning("Display metadata {OperationId} unavailable with {ErrorType} in {ElapsedMs} ms", operation,
                error.GetType().Name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return null;
        }
    }

    /// <summary>Фиксирует и перепроверяет точные привязку и режим монитора; имя и серийный номер не выходят из адаптера.</summary>
    private static PhysicalDisplayDensity? Read(PhysicalDisplayRegion region, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Native.GetSystemMetrics(0x1000) != 0) return null; // Удалённый сеанс не является физической областью просмотра локальной панели.
        var bounds = new Native.Rectangle(region.Left, region.Top, region.Left + region.Width, region.Top + region.Height);
        nint handle = Native.MonitorFromRect(ref bounds, 0);
        if (handle == 0 || !TryBinding(handle, bounds, token, out var first)) return null;
        var match = MonitorInterface().Match(first.Interface);
        if (!match.Success) return null;
        string hardware = match.Groups[1].Value, instance = match.Groups[2].Value;
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{hardware}\{instance}\Device Parameters", writable: false);
        if (key is null) return null;
        // Настройки драйвера могут переопределять исходный EDID и предпочтительный режим. Адаптер отказывает, а не игнорирует их.
        using var overrides = key.OpenSubKey("EDID_OVERRIDE", writable: false);
        if (overrides is not null) return null;
        token.ThrowIfCancellationRequested(); var data = ReadBinary(key.Handle);
        if (data is null) return null;
        var density = EdidPhysicalDisplay.Read(data, hardware, checked((int)first.Width), checked((int)first.Height), first.Rotation);
        token.ThrowIfCancellationRequested();
        nint currentHandle = Native.MonitorFromRect(ref bounds, 0);
        return density is not null && currentHandle == handle && TryBinding(handle, bounds, token, out var after) && after == first ? density : null;
    }

    /// <summary>Отклоняет области на нескольких мониторах, неизвестное состояние адаптера, несколько привязок мониторов и несогласованный режим рабочего стола.</summary>
    private static bool TryBinding(nint monitor, Native.Rectangle bounds, CancellationToken token, out Binding binding)
    {
        binding = default; var info = Native.MonitorInfo.Create();
        if (!Native.GetMonitorInfoW(monitor, ref info) || bounds.Left < info.Monitor.Left || bounds.Top < info.Monitor.Top ||
            bounds.Right > info.Monitor.Right || bounds.Bottom > info.Monitor.Bottom) return false;
        bool found = false;
        for (uint i = 0; i < 32; i++)
        {
            token.ThrowIfCancellationRequested(); var adapter = Native.DisplayDevice.Create();
            if (!Native.EnumDisplayDevicesW(null, i, ref adapter, 0)) break;
            if (!string.Equals(adapter.Name, info.Device, StringComparison.Ordinal)) continue;
            if ((adapter.Flags & 1) == 0 || (adapter.Flags & (8 | 0x04000000 | 0x08000000)) != 0) return false;
            if (found) return false; found = true;
        }
        if (!found) return false;
        var panel = Native.DisplayDevice.Create();
        if (!Native.EnumDisplayDevicesW(info.Device, 0, ref panel, 1) || (panel.Flags & 1) == 0 || (panel.Flags & 8) != 0) return false;
        var additional = Native.DisplayDevice.Create();
        if (Native.EnumDisplayDevicesW(info.Device, 1, ref additional, 1)) return false;
        var mode = Native.DisplayMode.Create();
        token.ThrowIfCancellationRequested();
        if (!Native.EnumDisplaySettingsW(info.Device, -1, ref mode) || (mode.Fields & 0x001800A0) != 0x001800A0 ||
            mode.Width == 0 || mode.Height == 0 || mode.Width > 16384 || mode.Height > 16384 || mode.Rotation > 3 ||
            (mode.DisplayFlags & 2) != 0 || mode.Left != info.Monitor.Left || mode.Top != info.Monitor.Top ||
            (long)info.Monitor.Right - info.Monitor.Left != mode.Width || (long)info.Monitor.Bottom - info.Monitor.Top != mode.Height)
            return false;
        binding = new(info.Device, panel.Id, mode.Width, mode.Height, mode.Rotation); return true;
    }

    /// <summary>Определяет размер двоичного EDID до выделения памяти; изменение размера и типа вызывает отказ без неограниченного повтора.</summary>
    private static byte[]? ReadBinary(SafeRegistryHandle handle)
    {
        uint size = 0;
        if (Native.RegQueryValueExW(handle, "EDID", 0, out uint kind, null, ref size) != 0 || kind != 3 || size is < 128 or > 32768) return null;
        var buffer = new byte[size]; uint actual = size;
        return Native.RegQueryValueExW(handle, "EDID", 0, out kind, buffer, ref actual) == 0 && kind == 3 && actual == size ? buffer : null;
    }

    // Only the OS's closed monitor-interface grammar is admitted; no arbitrary registry path is accepted.
    [GeneratedRegex(@"\A\\\\\?\\DISPLAY#([A-Z]{3}[0-9A-F]{4})#([A-Z0-9&_-]{1,100})#\{E6F07B5F-EE97-4A90-B076-33F57BF4EAA7\}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex MonitorInterface();

    /// <summary>Временное подтверждение равенства для перепроверки топологии экранов; не выдаётся, не кэшируется и не журналируется.</summary>
    private readonly record struct Binding(string Device, string Interface, uint Width, uint Height, uint Rotation);

    /// <summary>Только определения ABI Win32 без владения контекстом GDI и неуправляемыми ресурсами.</summary>
    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rectangle(int left, int top, int right, int bottom)
        { internal int Left = left, Top = top, Right = right, Bottom = bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct MonitorInfo
        {
            internal uint Size; internal Rectangle Monitor, Work; internal uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Device;
            internal static MonitorInfo Create() => new() { Size = (uint)Marshal.SizeOf<MonitorInfo>(), Device = "" };
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct DisplayDevice
        {
            internal uint Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Description;
            internal uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Key;
            internal static DisplayDevice Create() => new() { Size = (uint)Marshal.SizeOf<DisplayDevice>(), Name = "", Description = "", Id = "", Key = "" };
        }

        [StructLayout(LayoutKind.Explicit, Size = 220)]
        internal struct DisplayMode
        {
            [FieldOffset(68)] internal ushort Size;
            [FieldOffset(72)] internal uint Fields;
            [FieldOffset(76)] internal int Left;
            [FieldOffset(80)] internal int Top;
            [FieldOffset(84)] internal uint Rotation;
            [FieldOffset(172)] internal uint Width;
            [FieldOffset(176)] internal uint Height;
            [FieldOffset(180)] internal uint DisplayFlags;
            internal static DisplayMode Create() => new() { Size = 220 };
        }

        [DllImport("user32.dll", ExactSpelling = true)] internal static extern nint MonitorFromRect(ref Rectangle rectangle, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumDisplayDevicesW(string? name, uint index, ref DisplayDevice device, uint flags);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumDisplaySettingsW(string name, int index, ref DisplayMode mode);
        [DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern int RegQueryValueExW(SafeRegistryHandle key, string name, nint reserved, out uint kind,
            [Out] byte[]? data, ref uint size);
    }
}
