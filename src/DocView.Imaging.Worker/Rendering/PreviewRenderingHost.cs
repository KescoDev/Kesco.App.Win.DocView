using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Граница подключения необязательной аппаратной отрисовки рабочего процесса; вывод средствами формата эту фабрику не использует.</summary>
internal static class PreviewRenderingHost
{
    /// <summary>Возвращает отложенно создаваемое средство отрисовки во владении потока; родительский признак восстановления CPU подавляет даже инициализацию драйвера.</summary>
    internal static SkiaPreviewRenderer Create() => new(
        () => OperatingSystem.IsWindows() ? WindowsWglContext.TryCreate() : null,
        enabled: !string.Equals(Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND"), "cpu", StringComparison.OrdinalIgnoreCase));
}
