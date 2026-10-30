using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using System.Globalization;

namespace DocView.Presentation.Wpf;

/// <summary>Retains the Search condition column initialized from its first loaded client width.</summary>
/// <remarks>The source ListView assigns its sole column during Load and retains that width after
/// resizing. WPF owns the real scrollbars, item virtualization, checkbox input and accessibility.</remarks>
internal static class LegacySearchConditionsColumn
{
    // Actual source Fixed3D ListView: two logical units on each horizontal edge.
    // This is frame geometry, not a fixed column width or extra caption padding.
    private const double SourceHorizontalEdges = 2 + 2;
    private static readonly DependencyProperty ColumnWidthProperty = DependencyProperty.RegisterAttached(
        "ColumnWidth", typeof(double), typeof(LegacySearchConditionsColumn), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure));
    private static readonly DependencyProperty InitializerProperty = DependencyProperty.RegisterAttached(
        "Initializer", typeof(Initializer), typeof(LegacySearchConditionsColumn), new PropertyMetadata(null));
    private static readonly IValueConverter WidthCap = new ColumnWidthCap();

    internal static void Attach(ListBox list)
    {
        LegacySearchHorizontalScrollbarChrome.Attach(list);
        if (list.GetValue(InitializerProperty) is Initializer || !double.IsNaN((double)list.GetValue(ColumnWidthProperty))) return;
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        Binding WidthBinding(bool maximum = false)
        {
            var binding = new Binding
            {
                Path = new PropertyPath("(0)", ColumnWidthProperty),
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListBox), 1), Mode = BindingMode.OneWay
            };
            if (maximum) binding.Converter = WidthCap;
            return binding;
        }
        var panel = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
        // Cap the panel at the source column in a wide viewport. An explicit
        // panel Width would inflate its narrow IScrollInfo viewport and hide
        // genuine overflow; fixed child rows provide the retained extent instead.
        panel.SetBinding(FrameworkElement.MaxWidthProperty, WidthBinding(maximum: true));
        panel.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        list.ItemsPanel = new ItemsPanelTemplate(panel);
        var rows = new Style(typeof(ListBoxItem), list.ItemContainerStyle);
        rows.Setters.Add(new Setter(FrameworkElement.WidthProperty, WidthBinding()));
        rows.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left));
        list.ItemContainerStyle = rows;
        // Keep the existing CanContentScroll, recycling and vertical pixel-scroll
        // settings. Fixed row widths give the real panel a horizontal extent even
        // when every caption is shorter than the retained source column.
        var initializer = new Initializer(list);
        list.SetValue(InitializerProperty, initializer);
        initializer.Start();
    }

    private sealed class ColumnWidthCap : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is double width && double.IsFinite(width) && width > 0 ? width : double.PositiveInfinity;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private sealed class Initializer(ListBox list)
    {
        private DispatcherOperation? pending;
        private bool captured;

        internal void Start()
        {
            list.Loaded += Loaded;
            list.Unloaded += Unloaded;
            if (list.IsLoaded) Loaded(list, new RoutedEventArgs());
        }
        private void Loaded(object sender, RoutedEventArgs args)
        {
            list.SizeChanged -= SizeChanged;
            list.SizeChanged += SizeChanged;
            Queue();
        }
        private void Unloaded(object sender, RoutedEventArgs args)
        {
            list.SizeChanged -= SizeChanged;
            pending?.Abort(); pending = null;
            // These two listeners belong only to this same ListBox, so an early
            // unload can retry on reload without any global/static event root.
        }
        private void SizeChanged(object sender, SizeChangedEventArgs args) => Queue();
        private void Queue()
        {
            if (captured || !list.IsLoaded || pending is not null || list.Dispatcher.HasShutdownStarted || list.Dispatcher.HasShutdownFinished) return;
            pending = list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Capture));
        }
        private void Capture()
        {
            pending = null;
            if (captured || !list.IsLoaded || !double.IsFinite(list.ActualWidth) || list.ActualWidth <= SourceHorizontalEdges ||
                !double.IsFinite(list.ActualHeight) || list.ActualHeight <= 0) return;
            double width = list.ActualWidth - SourceHorizontalEdges;
            captured = true;
            list.Loaded -= Loaded; list.Unloaded -= Unloaded; list.SizeChanged -= SizeChanged;
            list.ClearValue(InitializerProperty);
            // Retain this DIP value once. A later resize or DPI transition must
            // not rewrite the original logical source column or create feedback.
            list.SetValue(ColumnWidthProperty, width);
        }
    }
}
