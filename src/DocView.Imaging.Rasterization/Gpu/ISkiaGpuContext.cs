using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Платформенный контекст, исключительно заимствованный переносимым средством просмотра внутри изолированного рабочего процесса.</summary>
/// <remarks>The factory transfers ownership on success. Create, use and dispose on one OS thread. Implementations
/// must reject software-only devices and keep the native context current for all Skia calls. A future EGL/Metal
/// adapter belongs here, not in WPF, Application or the imaging contracts assembly.</remarks>
public interface ISkiaGpuContext : IDisposable
{
    /// <summary>Контекст Skia во владении объекта, допустимый только пока этот платформенный контекст текущий.</summary>
    GRContext Context { get; }
    /// <summary>Повторно привязывает контекст и сообщает обнаруженную потерю или недоступность устройства.</summary>
    bool MakeCurrent();
}

