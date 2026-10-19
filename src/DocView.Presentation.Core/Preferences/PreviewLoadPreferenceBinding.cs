using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Представление заимствует загруженные настройки; только главное фиксирует успешные изображения в ограниченной локальной очереди сохранения.</summary>
public sealed class PreviewLoadPreferenceBinding : IDisposable
{
    private readonly PreviewViewModel preview;
    private readonly WorkspaceDisplayViewModel display;
    private readonly bool capture;
    private readonly Func<bool> active;
    private bool initialized, closed;
    /// <summary>Дочерние представления могут восстановить настройки, но не перезаписывают сохранённую последнюю область главного просмотра.</summary>
    public PreviewLoadPreferenceBinding(PreviewViewModel preview, WorkspaceDisplayViewModel display, bool capture,
        Func<bool>? active = null)
    { this.preview = preview; this.display = display; this.capture = capture; this.active = active ?? (() => true);
        preview.PropertyChanged += Changed; preview.ViewportPositionCaptured += ScrollCaptured; }
    /// <summary>Инициализация профиля не выполняет переходов и отрисовки и не меняет текущее изображение.</summary>
    public void Initialize()
    { if (closed || initialized) return; initialized = true; Apply(); }
    /// <summary>Явное подтверждённое изменение настроек по умолчанию без изменения активной области просмотра.</summary>
    public void Apply()
    { if (!closed && active()) preview.ApplyLoadPreferences(display.Current.Layout, capture ? display.Current.LastViewport : null); }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PreviewViewModel.Frame) or nameof(PreviewViewModel.IsBusy)) Capture();
    }
    private void ScrollCaptured(object? sender, EventArgs args) => Capture();
    private void Capture()
    {
        if (closed || !initialized || !capture || !active()) return;
        if (preview.CaptureLastViewport() is { } value) display.SetLastViewport(value);
    }
    /// <summary>Удаляет только заимствованную подписку этого представления.</summary>
    public void Dispose() { if (closed) return; closed = true; preview.PropertyChanged -= Changed; preview.ViewportPositionCaptured -= ScrollCaptured; }
}
