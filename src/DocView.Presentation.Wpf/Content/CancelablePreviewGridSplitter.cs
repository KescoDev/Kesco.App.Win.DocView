using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DocView.Presentation.Wpf;

/// <summary>Отменяет данные изменения размера WPF до применения смещений просмотра при завершении Thumb.</summary>
internal sealed class CancelablePreviewGridSplitter : GridSplitter
{
    private PresentationSource? dragSource;
    static CancelablePreviewGridSplitter()
    {
        // Обработчики производного класса предшествуют обработчику GridSplitter, игнорирующему Canceled.
        EventManager.RegisterClassHandler(typeof(CancelablePreviewGridSplitter), DragStartedEvent,
            new DragStartedEventHandler((sender, _) =>
                ((CancelablePreviewGridSplitter)sender).dragSource = PresentationSource.FromVisual((Visual)sender)));
        EventManager.RegisterClassHandler(typeof(CancelablePreviewGridSplitter), DragCompletedEvent,
            new DragCompletedEventHandler((sender, args) =>
            {
                var splitter = (CancelablePreviewGridSplitter)sender;
                if (args.Canceled) splitter.CancelNativeResize();
                splitter.dragSource = null;
            }), handledEventsToo: true);
    }
    internal void CancelActiveResize()
    {
        // GridSplitter.OnKeyDown(Escape) вызывает закрытый CancelResize среды;
        // защищённый API обходит отражение закрытых полей и работает без перемещения фокуса.
        CancelNativeResize();
        if (IsDragging) CancelDrag();
    }
    private void CancelNativeResize()
    {
        // У неактивного уже выгруженного элемента нет источника ввода и данных изменения размера.
        // Во время удерживаемого жеста сохраняем его источник до завершения отмены.
        var source = PresentationSource.FromVisual(this) ?? dragSource;
        if (source is null) return;
        base.OnKeyDown(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Escape)
            { RoutedEvent = Keyboard.KeyDownEvent });
    }
    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (args.Key == Key.Escape && IsDragging)
        {
            // Базовый класс уже отбросил оформление и данные изменения размера.
            CancelDrag(); args.Handled = true;
        }
    }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs args)
    {
        // Среда отменяет данные изменения размера при потере фокуса. Завершаем Thumb также отменой,
        // не удерживая захват и отсрочку до последующего обычного отпускания мыши.
        base.OnLostKeyboardFocus(args);
        if (IsDragging) CancelDrag();
    }
}
