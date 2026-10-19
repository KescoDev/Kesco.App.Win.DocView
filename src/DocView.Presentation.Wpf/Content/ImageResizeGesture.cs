using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Жизненный цикл перемещения и размера во владении представления; откладывает только новые геометрические запросы изображения, а не общий ввод и права.</summary>
internal static class ImageResizeGesture
{
    internal static readonly DependencyProperty IsDeferredProperty = DependencyProperty.RegisterAttached(
        "IsDeferred", typeof(bool), typeof(ImageResizeGesture),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, Changed));
    internal static bool IsDeferred(DependencyObject owner) => (bool)owner.GetValue(IsDeferredProperty);
    private static readonly DependencyProperty OperationProperty = DependencyProperty.RegisterAttached("Operation", typeof(Guid), typeof(ImageResizeGesture),
        new FrameworkPropertyMetadata(Guid.Empty, FrameworkPropertyMetadataOptions.Inherits));
    private static readonly DependencyProperty GenerationProperty = DependencyProperty.RegisterAttached("Generation", typeof(long), typeof(ImageResizeGesture),
        new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.Inherits));
    private static readonly DependencyProperty CounterProperty = DependencyProperty.RegisterAttached("Counter", typeof(long), typeof(ImageResizeGesture), new PropertyMetadata(0L));
    internal static Guid Operation(DependencyObject owner) => (Guid)owner.GetValue(OperationProperty);
    internal static long Generation(DependencyObject owner) => (long)owner.GetValue(GenerationProperty);
    internal static void Begin(DependencyObject owner)
    {
        long generation = (long)owner.GetValue(CounterProperty) + 1;
        owner.SetValue(CounterProperty, generation); owner.SetValue(OperationProperty, Guid.NewGuid()); owner.SetValue(GenerationProperty, generation);
        owner.SetValue(IsDeferredProperty, true);
    }
    internal static void End(DependencyObject owner)
    {
        owner.ClearValue(IsDeferredProperty); owner.ClearValue(OperationProperty); owner.ClearValue(GenerationProperty);
    }
    private static void Changed(DependencyObject owner, DependencyPropertyChangedEventArgs args)
    {
        if (owner is DocumentEditorSurface editor) editor.ResizeStateChanged((bool)args.NewValue);
        else if (owner is DocumentContentSurface content) content.ResizeStateChanged((bool)args.NewValue);
        else if (owner is ThumbnailLane lane) lane.ResizeStateChanged((bool)args.NewValue);
        else if (owner is ThumbnailTilePanel panel) panel.InvalidateMeasure();
    }
    private static readonly DependencyProperty OwnerProperty = DependencyProperty.RegisterAttached(
        "Owner", typeof(WindowGesture), typeof(ImageResizeGesture));
    internal static void Attach(Window window, ILogger logger)
    {
        if (window.GetValue(OwnerProperty) is null) window.SetValue(OwnerProperty, new WindowGesture(window, logger));
    }

    internal static void Track(Thumb thumb, FrameworkElement owner, ILogger logger, string action)
    {
        Guid operation = Guid.Empty;
        long generation = 0;
        Window? window = null;
        bool active = false;
        thumb.DragStarted += (_, _) =>
        {
            active = true; Begin(owner); operation = Operation(owner); generation = Generation(owner); Log("Begin");
        };
        thumb.DragCompleted += (_, args) =>
        {
            // Thumb.CancelDrag может вызвать повторный вход через LostMouseCapture до очистки IsDragging.
            // Принимаем только один завершённый результат этого принадлежащего владельцу жеста.
            if (!active) return;
            active = false;
            try { End(owner); }
            finally { Log(args.Canceled ? "Cancel" : "Commit"); }
        };
        void Cancel()
        {
            if (thumb is CancelablePreviewGridSplitter splitter) splitter.CancelActiveResize();
            else if (thumb.IsDragging) thumb.CancelDrag();
            End(owner);
        }
        owner.Unloaded += (_, _) => { Cancel(); DetachWindow(); };
        // Видимость меняется синхронно при отсоединении поддерева, прежде чем последующий
        // проход Unloaded или компоновки WPF удалит его оформление предварительного просмотра из слоя.
        owner.IsVisibleChanged += (_, args) => { if (args.NewValue is false) Cancel(); };
        // GridSplitter с фокусом сначала получает обычный KeyDown; резервный обработчик владельца при всплытии
        // обрабатывает Escape при фокусе на другом дочернем элементе, не поглощая предварительный ввод.
        owner.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape || !thumb.IsDragging) return;
            Cancel(); args.Handled = true;
        };
        owner.Loaded += (_, _) =>
        {
            DetachWindow(); window = Window.GetWindow(owner);
            if (window is not null) window.Closing += Closing;
        };
        void Closing(object? sender, System.ComponentModel.CancelEventArgs args) => Cancel();
        void DetachWindow()
        {
            if (window is not null) window.Closing -= Closing;
            window = null;
        }
        void Log(string outcome)
        {
            try { logger.LogDebug("Image resize {Outcome}: {OperationId}, generation {Generation}, action {Action}", outcome, operation, generation, action); }
            catch { /* Диагностика не должна удерживать приостановку изменения размеров. */ }
        }
    }

    private sealed class WindowGesture
    {
        private readonly Window window;
        private readonly ILogger logger;
        private HwndSource? source;
        private DispatcherOperation? completion;
        private Size initial;
        private Guid operation;
        private long generation;
        private bool active;
        internal WindowGesture(Window window, ILogger logger)
        {
            this.window = window; this.logger = logger;
            window.SourceInitialized += Initialized; window.Unloaded += Unloaded; window.Closed += Closed;
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero) Initialized(window, EventArgs.Empty);
        }
        private void Initialized(object? sender, EventArgs args)
        {
            if (source is not null) return;
            source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle); source?.AddHook(Message);
        }
        private IntPtr Message(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0231 && !active) // WM_ENTERSIZEMOVE; пока удерживается, отложенная обработка не может выполнить фиксацию.
            {
                completion?.Abort(); completion = null; active = true;
                initial = new(window.ActualWidth, window.ActualHeight);
                Begin(window); operation = Operation(window); generation = Generation(window); Log("Begin");
            }
            else if (message == 0x0232 && active) // WM_EXITSIZEMOVE после отпускания мыши или восстановления собственным Escape.
            {
                completion?.Abort();
                completion = window.Dispatcher.InvokeAsync(() =>
                {
                    completion = null;
                    Finish(Math.Abs(window.ActualWidth - initial.Width) < .01 && Math.Abs(window.ActualHeight - initial.Height) < .01 ? "Unchanged" : "Commit");
                }, DispatcherPriority.Loaded);
            }
            return IntPtr.Zero;
        }
        private void Finish(string outcome)
        {
            if (!active) return;
            active = false; End(window); Log(outcome);
        }
        private void Log(string outcome)
        {
            try { logger.LogDebug("Image resize {Outcome}: {OperationId}, generation {Generation}, action {Action}", outcome, operation, generation, "WindowFrame"); }
            catch { /* Диагностика не должна удерживать приостановку изменения размеров. */ }
        }
        private void Closed(object? sender, EventArgs args)
        {
            CancelPending();
            source?.RemoveHook(Message); source = null;
            window.SourceInitialized -= Initialized; window.Unloaded -= Unloaded; window.Closed -= Closed;
            window.ClearValue(OwnerProperty);
        }
        private void Unloaded(object? sender, RoutedEventArgs args)
            => CancelPending();
        private void CancelPending()
        {
            completion?.Abort(); completion = null; Finish("Cancel");
        }
    }
}
