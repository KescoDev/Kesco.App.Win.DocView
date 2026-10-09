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

/// <summary>Dispatcher-scoped culture and explicitly opted-in static captions of owned windows.</summary>
/// <remarks>Document titles, SQL captions, bound values and unmarked controls stay untouched even
/// when their text equals a resource. No navigation, cache invalidation or global culture mutation.</remarks>
internal sealed class DesktopLanguagePresentation : IDisposable
{
    private static readonly ConditionalWeakTable<Dispatcher, DesktopLanguagePresentation> Scopes = new();
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, Caption>> Captions = new();
    private readonly OperatorLanguageViewModel model;
    private readonly Dispatcher dispatcher;
    private readonly HashSet<Window> windows = [];
    private bool disposed;
    private sealed record Caption(string Source) { internal string Last { get; set; } = Source; }
    static DesktopLanguagePresentation() => EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
        new RoutedEventHandler(OwnedWindowLoaded));
    private static void OwnedWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, e.OriginalSource) && sender is Window window && Scopes.TryGetValue(window.Dispatcher, out var scope))
            scope.WindowLoaded(window);
    }
    /// <summary>Marks a source-known UI literal; never call with SQL, user input or document metadata.</summary>
    internal static void Mark(DependencyObject target, DependencyProperty property)
    {
        if (!BindingOperations.IsDataBound(target, property) && target.GetValue(property) is string text)
            Captions.GetOrCreateValue(target)[property] = new(text);
    }
    /// <summary>Updates a reviewed static status caption, retaining its canonical resource for live switches.</summary>
    internal static void SetStatic(DependencyObject target, DependencyProperty property, string source)
    {
        var caption = new Caption(source);
        Captions.GetOrCreateValue(target)[property] = caption;
        caption.Last = Scopes.TryGetValue(target.Dispatcher, out var scope) ? UiTextCatalog.Translate(source, scope.model.UiLanguage) : source;
        target.SetCurrentValue(property, caption.Last);
    }
    /// <summary>Explicit numeric UI culture for controls constructed before Loaded; no global mutation.</summary>
    internal static System.Globalization.CultureInfo Culture(Dispatcher dispatcher) =>
        Scopes.TryGetValue(dispatcher, out var scope)
            ? OperatorLanguage.Culture(scope.model.UiLanguage) : System.Globalization.CultureInfo.CurrentCulture;
    internal DesktopLanguagePresentation(Dispatcher dispatcher, OperatorLanguageViewModel model)
    {
        this.dispatcher = dispatcher; this.model = model;
        Scopes.Add(dispatcher, this); model.Changed += LanguageChanged;
    }
    private void WindowLoaded(Window window)
    {
        if (disposed || !windows.Add(window)) return;
        window.Closed += WindowClosed;
        if (window is DocumentWindow document && window.Owner is MainWindow owner)
        { document.AttachPreferences(owner.LocalDisplayPreferences); document.AttachThumbnailPreferences(owner.LocalDisplayPreferences); }
        if (window is MainWindow)
        {
            ((MainWindow)window).AttachMessagePreferences(model.MessageSettings);
            ((MainWindow)window).AttachColumnCaptionPreferences();
            ((MainWindow)window).AttachThumbnailPreferences();
            ((MainWindow)window).AttachLinkPreferences();
            if (window.Title is "Архив документов" or "Архив документов — тестовые данные") Mark(window, Window.TitleProperty);
            AdmitKnownMainMenus(window);
        }
        Apply(window);
    }
    private static void AdmitKnownMainMenus(DependencyObject target)
    {
        if (target is MenuItem item && item.Header is string literal &&
            KnownMainMenuCaptions.Values.TryGetValue(AutomationProperties.GetAutomationId(item), out string? expected) && literal == expected)
            Mark(item, HeaderedItemsControl.HeaderProperty);
        if (target is DataGrid || target is ItemsControl { ItemsSource: not null }) return;
        foreach (object child in LogicalTreeHelper.GetChildren(target))
            if (child is DependencyObject dependency) AdmitKnownMainMenus(dependency);
    }
    private void ApplyMarked(DependencyObject target)
    {
        if (Captions.TryGetValue(target, out var entries))
            foreach (var pair in entries.ToArray())
            {
                var caption = pair.Value;
                if (BindingOperations.IsDataBound(target, pair.Key) || !Equals(target.GetValue(pair.Key), caption.Last))
                { entries.Remove(pair.Key); continue; }
                string text = UiTextCatalog.Translate(caption.Source, model.UiLanguage);
                bool mirrorName = pair.Key != AutomationProperties.NameProperty && AutomationProperties.GetName(target) == caption.Last;
                target.SetCurrentValue(pair.Key, text);
                if (mirrorName) AutomationProperties.SetName(target, text);
                caption.Last = text;
            }
        if (target is DataGrid grid) { foreach (var column in grid.Columns) ApplyMarked(column); return; }
        if (target is ItemsControl { ItemsSource: not null }) return;
        foreach (object child in LogicalTreeHelper.GetChildren(target))
            if (child is DependencyObject dependency) ApplyMarked(dependency);
    }
    private void LanguageChanged(object? sender, EventArgs e)
    {
        dispatcher.VerifyAccess();
        foreach (var window in windows.ToArray()) if (window.IsLoaded) Apply(window);
    }
    private void Apply(Window window)
    {
        if (window is MainWindow main) main.ApplyColumnCaptionPreferences(model.UiLanguage);
        if (window is DocumentColumnsWindow columns) columns.ApplyUiLanguage(model.UiLanguage);
        window.Language = XmlLanguage.GetLanguage(OperatorLanguage.Culture(model.UiLanguage).IetfLanguageTag);
        ApplyMarked(window);
    }
    private void WindowClosed(object? sender, EventArgs e)
    {
        var window = (Window)sender!; window.Closed -= WindowClosed; windows.Remove(window);
        if (window is MainWindow main) main.DetachColumnCaptionPreferences();
        if (window is MainWindow root) root.DetachThumbnailPreferences();
        if (window is MainWindow linkOwner) linkOwner.DetachLinkPreferences();
        if (window is DocumentWindow document) document.DetachThumbnailPreferences();
    }
    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; model.Changed -= LanguageChanged; Scopes.Remove(dispatcher);
        foreach (var window in windows)
        {
            window.Closed -= WindowClosed;
            if (window is MainWindow main) { main.DetachColumnCaptionPreferences(); main.DetachThumbnailPreferences(); main.DetachLinkPreferences(); }
            if (window is DocumentWindow document) document.DetachThumbnailPreferences();
        }
        windows.Clear();
    }
}
