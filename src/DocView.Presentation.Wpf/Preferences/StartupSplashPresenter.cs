using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Системная заставка WPF с прежним шкафом: один владелец Dispatcher без SQL, таймеров, DoEvents и вспомогательного процесса.</summary>
public sealed class StartupSplashPresenter : IStartupSplashLifecycle
{
    private readonly Dispatcher dispatcher;
    private readonly Action<string>? observe;
    private readonly TaskCompletionSource firstPaint = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Window? window;
    private Image? cabinet;
    private TextBlock? caption;
    private bool terminal, started;
    private string language;
    /// <summary>Наблюдаемое ContentRendered, а не только Show и создание объекта.</summary>
    public bool HasFirstPaint { get; private set; }
    /// <summary>Число фактических закрытий собственного системного окна, не более одного.</summary>
    public int ClosedCount { get; private set; }
    /// <summary>Первая конечная причина имеет приоритет среди готовности, ошибки, отмены и завершения.</summary>
    public StartupSplashCompletion? Completion { get; private set; }
    /// <summary>Текущая собственная заставка; проверка разрешена только в её Dispatcher.</summary>
    public Window? Window => window;
    /// <summary>Необязательное наблюдение содержит только ограниченные метаданные стадий, а не значения пользователя и поставщика.</summary>
    public StartupSplashPresenter(Dispatcher dispatcher, string? language = "ru", Action<string>? observe = null)
    {
        dispatcher.VerifyAccess(); this.dispatcher = dispatcher; this.language = Normalize(language); this.observe = observe;
        dispatcher.ShutdownStarted += DispatcherShutdown;
    }
    /// <inheritdoc />
    public async Task PresentAsync(CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            await dispatcher.InvokeAsync(Show, DispatcherPriority.Send, token);
            await firstPaint.Task.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { await CompleteAsync(StartupSplashCompletion.Cancelled).ConfigureAwait(false); throw; }
        catch { await CompleteAsync(StartupSplashCompletion.FatalError).ConfigureAwait(false); throw; }
    }
    private void Show()
    {
        dispatcher.VerifyAccess(); if (terminal) throw new ObjectDisposedException(nameof(StartupSplashPresenter));
        if (started) return; started = true;
        // Точные данные GIF являются встроенным ресурсом WPF: без зависимости от прежней папки, GDI и времени жизни потока.
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/DocView.Presentation.Wpf;component/Assets/Startup/LegacyCabinet.gif"))
            ?? throw new InvalidDataException("Startup cabinet resource unavailable.");
        BitmapSource bitmap;
        using (resource.Stream)
        {
            var decoder = new GifBitmapDecoder(resource.Stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            bitmap = decoder.Frames[0]; bitmap.Freeze();
        }
        cabinet = new Image { Source = bitmap, Width = 209, Height = 218, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,6,0,0) };
        AutomationProperties.SetAutomationId(cabinet,"Startup.Splash.Cabinet");
        caption = new TextBlock { Text = Caption(language), FontFamily = new FontFamily("Verdana"), FontSize = 23, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8,0,8,0), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(caption,"Startup.Splash.Caption"); AutomationProperties.SetName(caption,caption.Text);
        var layout = new Grid { Width = 336, Height = 272, Background = InterfaceBrushes.Control };
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(230) }); layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        layout.Children.Add(cabinet); Grid.SetRow(caption,1); layout.Children.Add(caption);
        var work = SystemParameters.WorkArea; double scale = Math.Min(1,Math.Min(work.Width/336,work.Height/272));
        window = new Window { Title = Caption(language), WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, ShowActivated = false, Topmost = false, Width = 336*scale, Height = 272*scale,
            Left = work.Left+(work.Width-336*scale)/2, Top = work.Top+(work.Height-272*scale)/2,
            Content = new Viewbox { Child = layout, Stretch = Stretch.Uniform }, Background = InterfaceBrushes.Control };
        AutomationProperties.SetAutomationId(window,"Startup.Splash.Window");
        window.ContentRendered += ContentRendered; window.Closed += WindowClosed; window.Show(); Observe("SplashShown");
    }
    private void ContentRendered(object? sender, EventArgs args)
    {
        if (terminal || HasFirstPaint) return;
        HasFirstPaint = true; Observe("SplashFirstPaint"); firstPaint.TrySetResult();
    }
    /// <inheritdoc />
    public async Task UpdateLanguageAsync(string? language)
    {
        if (dispatcher.HasShutdownStarted) return;
        await dispatcher.InvokeAsync(() =>
        {
            this.language = Normalize(language);
            if (caption is not null) { caption.Text = Caption(this.language); AutomationProperties.SetName(caption,caption.Text); }
            if (window is not null) window.Title = Caption(this.language);
        });
    }
    /// <inheritdoc />
    public async Task CompleteAsync(StartupSplashCompletion completion)
    {
        if (!Enum.IsDefined(completion)) throw new ArgumentOutOfRangeException(nameof(completion));
        if (dispatcher.CheckAccess()) { Close(completion); return; }
        if (!dispatcher.HasShutdownStarted) await dispatcher.InvokeAsync(() => Close(completion),DispatcherPriority.Send);
    }
    private void Close(StartupSplashCompletion completion)
    {
        dispatcher.VerifyAccess(); if (terminal) return; terminal = true; Completion = completion;
        dispatcher.ShutdownStarted -= DispatcherShutdown;
        if (!HasFirstPaint) firstPaint.TrySetCanceled();
        if (window is not null) { window.ContentRendered -= ContentRendered; window.Close(); }
        Release();
    }
    private void WindowClosed(object? sender, EventArgs args)
    {
        if (sender is Window closed) { closed.Closed -= WindowClosed; closed.ContentRendered -= ContentRendered; }
        ClosedCount++; if (!terminal) { terminal = true; Completion = StartupSplashCompletion.Cancelled; dispatcher.ShutdownStarted -= DispatcherShutdown; firstPaint.TrySetCanceled(); Observe("SplashCancelled"); }
        Release(); Observe("SplashClosed");
    }
    private void Release() { if (cabinet is not null) cabinet.Source = null; if (window is not null) window.Content = null; cabinet = null; caption = null; window = null; }
    private void DispatcherShutdown(object? sender, EventArgs args) => Close(StartupSplashCompletion.Shutdown);
    private void Observe(string stage) { try { observe?.Invoke(stage); } catch { /* Наблюдение не может заменить результат запуска. */ } }
    private static string Normalize(string? value) => value?.ToLowerInvariant() is "en" or "et" ? value.ToLowerInvariant() : "ru";
    private static string Caption(string value) => value switch { "en" => "Archive of documents", "et" => "Dokumentide arhiiv", _ => "Архив документов" };
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(CompleteAsync(StartupSplashCompletion.Shutdown));
}
