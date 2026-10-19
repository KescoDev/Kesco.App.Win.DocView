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
        // Derived class handlers precede GridSplitter's class handler, which ignores Canceled.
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
        // GridSplitter.OnKeyDown(Escape) invokes the framework's private CancelResize;
        // the protected API avoids private-field reflection and works without moving focus.
        CancelNativeResize();
        if (IsDragging) CancelDrag();
    }
    private void CancelNativeResize()
    {
        // An inactive, already-unloaded control has no input source or resize data.
        // During a held gesture retain its source until cancelled completion finishes.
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
            // Base has already discarded the adorner and resize data.
            CancelDrag(); args.Handled = true;
        }
    }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs args)
    {
        // Framework cancels its resize data on focus loss. Finish Thumb as Cancel too,
        // rather than retaining capture/deferral until a later normal mouse release.
        base.OnLostKeyboardFocus(args);
        if (IsDragging) CancelDrag();
    }
}
