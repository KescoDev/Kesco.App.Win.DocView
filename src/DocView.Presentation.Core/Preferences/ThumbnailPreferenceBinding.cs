using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Владеет подпиской видимости одного представления, заимствуя существующего ограниченного локального владельца отображения.</summary>
/// <remarks>The caller initializes after loading display preferences and disposes before/at view close.
/// No async work, source reads, decoder/cache mutation or broadcast to other open views.</remarks>
public sealed class ThumbnailPreferenceBinding : IDisposable
{
    private readonly PreviewViewModel preview;
    private readonly WorkspaceDisplayViewModel display;
    private readonly Func<bool> canCapture;
    private bool initialized, applying, closed;
    /// <summary>Подключает одно представление; необязательная проверка времени жизни предотвращает фиксацию при завершении родителя.</summary>
    public ThumbnailPreferenceBinding(PreviewViewModel preview, WorkspaceDisplayViewModel display, Func<bool>? canCapture = null)
    {
        this.preview = preview; this.display = display; this.canCapture = canCapture ?? (() => true);
        preview.PropertyChanged += Changed;
    }
    /// <summary>Принимает только первый загруженный снимок; повторное открытие другого представления не меняет выбор этого.</summary>
    public void Initialize()
    {
        if (closed || initialized) return;
        initialized = applying = true;
        try { preview.ApplyThumbnailPreference(display.Current.Layout.ShowPagesPanel); }
        finally { applying = false; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closed || !initialized || applying || !canCapture() || args.PropertyName != nameof(PreviewViewModel.ThumbnailsVisible)) return;
        display.SetLayout(display.Current.Layout with { ShowPagesPanel = preview.ThumbnailsVisible });
    }
    /// <summary>Отсоединяет заимствованное представление и никогда не освобождает его просмотр или общего владельца отображения.</summary>
    public void Dispose() { if (closed) return; closed = true; preview.PropertyChanged -= Changed; }
}
