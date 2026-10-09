using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Threading;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Dispatcher-scoped passive caption/culture adapter for windows owned by this application.</summary>
/// <remarks>No global thread culture, user-data translation, navigation or cache invalidation. Only unbound
/// command/menu/label captions and column headers are eligible. Late business caption changes detach the entry.
/// Views retain independent position/selection. Closing unregisters every window; Dispose detaches the scope.</remarks>
internal sealed class DesktopLanguagePresentation : IDisposable
{
    private static readonly ConditionalWeakTable<Dispatcher, DesktopLanguagePresentation> Scopes = new();
    private readonly OperatorLanguageViewModel model;
    private readonly Dispatcher dispatcher;
    private readonly Dictionary<Window, List<Caption>> windows = [];
    private bool disposed;
    static DesktopLanguagePresentation()
    {
        // Stateless class handler: it retains no application/model. A disposed dispatcher's scope is absent.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OwnedWindowLoaded));
    }
    private static void OwnedWindowLoaded(object sender,RoutedEventArgs e)
    {
        if (ReferenceEquals(sender,e.OriginalSource) && sender is Window window && Scopes.TryGetValue(window.Dispatcher,out var scope))
            scope.WindowLoaded(window,e);
    }
    /// <summary>Explicit numeric UI culture for controls constructed before Loaded; no thread/global mutation.</summary>
    internal static System.Globalization.CultureInfo Culture(Dispatcher dispatcher) =>
        Scopes.TryGetValue(dispatcher,out var scope) && OperatorLanguage.IsSupported(scope.model.Current)
            ? OperatorLanguage.Culture(scope.model.Current!) : System.Globalization.CultureInfo.CurrentCulture;
    private sealed record Caption(DependencyObject Target, DependencyProperty Property, string Source)
    {
        internal string Last { get; set; } = Source;
    }
    internal DesktopLanguagePresentation(Dispatcher dispatcher, OperatorLanguageViewModel model)
    {
        this.dispatcher = dispatcher; this.model = model;
        Scopes.Add(dispatcher, this); model.Changed += LanguageChanged;
    }
    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        var window = (Window)sender;
        if (disposed || windows.ContainsKey(window)) return;
        var captions = new List<Caption>(); windows.Add(window,captions); window.Closed += WindowClosed;
        // Titles of document windows may contain user data and are deliberately excluded.
        if (window is MainWindow or OperatorLanguageWindow or DocumentColumnsWindow) Capture(window, Window.TitleProperty, captions);
        Visit(window, captions); Apply(window, captions);
    }
    private static void Capture(DependencyObject target, DependencyProperty property, List<Caption> captions)
    {
        if (BindingOperations.IsDataBound(target, property) || target.GetValue(property) is not string text) return;
        if (UiTextCatalog.Translate(text, "en") != text || UiTextCatalog.Translate(text, "et") != text)
            captions.Add(new(target, property, text));
    }
    private static void Visit(DependencyObject element, List<Caption> captions)
    {
        switch (element)
        {
            case MenuItem menu when menu.ItemsSource is null: Capture(menu, HeaderedItemsControl.HeaderProperty, captions); break;
            case Button button when button.Command is not null || button.IsDefault || button.IsCancel || !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(button)):
                Capture(button, ContentControl.ContentProperty, captions); break;
            case Label label when label.Target is not null: Capture(label, ContentControl.ContentProperty, captions); break;
            case DataGrid grid:
                foreach (var column in grid.Columns) Capture(column, DataGridColumn.HeaderProperty, captions);
                return; // Item containers are document data, never caption resources.
            case ItemsControl items when items.ItemsSource is not null: return;
        }
        if (element is TextBox or ComboBox or CheckBox && !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(element)))
        {
            Capture(element, AutomationProperties.NameProperty, captions);
            if (AutomationProperties.GetLabeledBy(element) is TextBlock label) Capture(label, TextBlock.TextProperty, captions);
        }
        foreach (object child in LogicalTreeHelper.GetChildren(element))
            if (child is DependencyObject dependency) Visit(dependency, captions);
    }
    private void LanguageChanged(object? sender, EventArgs e)
    {
        dispatcher.VerifyAccess();
        foreach (var pair in windows) if (pair.Key.IsLoaded) Apply(pair.Key, pair.Value);
    }
    private void Apply(Window window, List<Caption> captions)
    {
        if (!OperatorLanguage.IsSupported(model.Current)) return;
        window.Language = XmlLanguage.GetLanguage(OperatorLanguage.Culture(model.Current!).IetfLanguageTag);
        foreach (var caption in captions.ToArray())
        {
            if (BindingOperations.IsDataBound(caption.Target, caption.Property) || !Equals(caption.Target.GetValue(caption.Property), caption.Last))
            { captions.Remove(caption); continue; }
            string text = UiTextCatalog.Translate(caption.Source, model.Current);
            bool mirrorName = AutomationProperties.GetName(caption.Target) == caption.Last;
            caption.Target.SetCurrentValue(caption.Property, text);
            // An explicit custom UIA name may intentionally be different. Only mirror the original caption.
            if (mirrorName)
                AutomationProperties.SetName(caption.Target, text);
            caption.Last = text;
        }
    }
    private void WindowClosed(object? sender, EventArgs e)
    {
        var window = (Window)sender!;
        window.Closed -= WindowClosed; windows.Remove(window);
    }
    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; model.Changed -= LanguageChanged; Scopes.Remove(dispatcher);
        foreach (var window in windows.Keys) window.Closed -= WindowClosed;
        windows.Clear();
    }
}
