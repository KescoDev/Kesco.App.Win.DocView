using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.CompilerServices;

namespace DocView.Presentation.Wpf;

/// <summary>Однократно возвращает закрывающийся поиск действующему владельцу, если пользователь не ввёл новые данные во время завершения.</summary>
internal sealed class OwnedSearchActivation(Window child)
{
    private static readonly ConditionalWeakTable<Window, OwnedSearchActivation> owners = new();
    private static bool installed;
    internal static void Install()
    {
        if (installed) return; installed = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, args) =>
        {
            if (sender is not Window window || window is SourceSearchWindow || !ReferenceEquals(args.OriginalSource, window) || window.Owner is null) return;
            _ = owners.GetValue(window, child =>
            {
                var activation = new OwnedSearchActivation(child);
                child.Closing += (_, _) => activation.Capture();
                child.Closed += (_, _) => activation.ReturnAfterClosed();
                return activation;
            });
        }));
    }
    private Window? owner;
    private IInputElement? focus;
    private uint inputTick;
    private bool captured, foregroundWasOwned, ownerClosing;

    internal void Capture()
    {
        if (captured) return; captured = true; owner = child.Owner;
        if (owner is null) return;
        focus = FocusManager.GetFocusedElement(owner);
        inputTick = LastInput(); foregroundWasOwned = OwnsForeground(child, GetForegroundWindow());
        owner.Closing += OwnerClosing;
        // Отменённое закрытие не передаёт время жизни. Повторно включаем после решения всех обработчиков Closing.
        _ = child.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (!child.IsLoaded || !child.IsVisible) return;
            if (owner is not null) owner.Closing -= OwnerClosing;
            captured = false; owner = null;
        });
    }

    internal void ReturnAfterClosed()
    {
        if (owner is null) return;
        var returningOwner = owner;
        if (returningOwner.Dispatcher.HasShutdownStarted) { returningOwner.Closing -= OwnerClosing; return; }
        // Сначала даём ожидающему процессу снять занятость. Одно действие
        // очереди, без повторов, таймера и Topmost/AttachThreadInput/SendKeys.
        _ = returningOwner.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            returningOwner.Closing -= OwnerClosing;
            if (!foregroundWasOwned || inputTick == uint.MaxValue || ownerClosing || !returningOwner.IsVisible || !returningOwner.IsLoaded ||
                returningOwner.Dispatcher.HasShutdownStarted || returningOwner.WindowState == WindowState.Minimized) return;
            if (!returningOwner.IsEnabled)
            {
                // Асинхронный обработчик Closed ещё может владеть занятостью владельца.
                // Одно уведомление, связанное со временем жизни, заменяет повторы активации и таймеры.
                returningOwner.IsEnabledChanged += Enabled;
                returningOwner.Closed += Finished;
                returningOwner.Closing += OwnerClosing;
                return;
            }
            Restore();
        });
        void Finished(object? sender, EventArgs args)
        { returningOwner.IsEnabledChanged -= Enabled; returningOwner.Closed -= Finished; returningOwner.Closing -= OwnerClosing; }
        void Enabled(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (args.NewValue is not true) return;
            Finished(null, EventArgs.Empty);
            _ = returningOwner.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Restore);
        }
        void Restore()
        {
            if (ownerClosing || LastInput() != inputTick || !returningOwner.IsVisible || !returningOwner.IsLoaded || !returningOwner.IsEnabled ||
                returningOwner.Dispatcher.HasShutdownStarted || returningOwner.WindowState == WindowState.Minimized) return;
            if (!returningOwner.Activate()) return;
            if (focus is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } element &&
                ReferenceEquals(Window.GetWindow(element), returningOwner)) Keyboard.Focus(element);
        }
    }

    private void OwnerClosing(object? sender, CancelEventArgs args)
    {
        ownerClosing = true;
        _ = child.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => ownerClosing = !args.Cancel);
    }
    private static bool OwnsForeground(Window view, IntPtr foreground) =>
        foreground != IntPtr.Zero && (new WindowInteropHelper(view).Handle == foreground ||
            view.OwnedWindows.Cast<Window>().Any(x => OwnsForeground(x, foreground)));
    private static uint LastInput()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? info.Tick : uint.MaxValue;
    }
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { internal uint Size; internal uint Tick; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
