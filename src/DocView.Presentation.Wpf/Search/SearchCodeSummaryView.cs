using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source Verdana code summary: plain labels around a real editable value button.</summary>
/// <remarks>Button DataContext remains the owning summary row, preserving the existing option/session click route.</remarks>
internal sealed class SearchCodeSummaryView : WrapPanel
{
    internal static readonly DependencyProperty SummaryProperty = DependencyProperty.Register(nameof(Summary), typeof(SearchDocumentCodeSummary), typeof(SearchCodeSummaryView), Changed(null));
    internal static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(nameof(Caption), typeof(string), typeof(SearchCodeSummaryView), Changed(""));
    internal static readonly DependencyProperty LinkIdProperty = DependencyProperty.Register(nameof(LinkId), typeof(string), typeof(SearchCodeSummaryView), Changed(""));
    internal static readonly DependencyProperty EditableProperty = DependencyProperty.Register(nameof(Editable), typeof(bool), typeof(SearchCodeSummaryView), Changed(false));
    internal static readonly DependencyProperty FixedProperty = DependencyProperty.Register(nameof(Fixed), typeof(bool), typeof(SearchCodeSummaryView), Changed(false));
    public SearchDocumentCodeSummary? Summary { get => (SearchDocumentCodeSummary?)GetValue(SummaryProperty); set => SetValue(SummaryProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public string LinkId { get => (string)GetValue(LinkIdProperty); set => SetValue(LinkIdProperty, value); }
    public bool Editable { get => (bool)GetValue(EditableProperty); set => SetValue(EditableProperty, value); }
    public bool Fixed { get => (bool)GetValue(FixedProperty); set => SetValue(FixedProperty, value); }
    private static readonly FontFamily SummaryFont = new("Verdana");
    private const double SummaryFontSize = 8d * 96 / 72;
    private readonly List<TextBlock> measuredCells = new();
    private long measurementGeneration;
    private bool measurementQueued, measurementRunning, measurementNeeded;
    private static FrameworkPropertyMetadata Changed(object? value) => new(value, FrameworkPropertyMetadataOptions.AffectsMeasure,
        (owner, _) => ((SearchCodeSummaryView)owner).Rebuild());

    public SearchCodeSummaryView()
    {
        MinHeight = 18; Background = Brushes.Transparent;
        Loaded += (_, _) => QueueMeasurement();
        Unloaded += (_, _) => { measurementGeneration++; ResetMeasurements(); };
    }
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        measurementGeneration++; ResetMeasurements(); QueueMeasurement();
    }
    private void Rebuild()
    {
        measurementGeneration++; measuredCells.Clear();
        Children.Clear(); if (Summary is not { } summary) return;
        TextBlock Plain(string text) => new()
        { Text = text, FontFamily = SummaryFont, FontSize = SummaryFontSize, Foreground = InterfaceBrushes.ControlText, MinHeight = 18, VerticalAlignment = VerticalAlignment.Top };
        var legacy = ExperimentalVisualTheme.Current == DocView.Infrastructure.InterfaceVariant.Legacy;
        var prefix = Plain((Fixed ? "🔒 " : "") + summary.Prefix);
        Children.Add(prefix);
        var runs = new FrameworkElementFactory(typeof(SearchCodeSummaryRuns));
        runs.SetValue(SearchCodeSummaryRuns.PartsProperty, summary.LinkParts);
        var link = new Button
        {
            Content = summary.LinkText, ContentTemplate = new DataTemplate { VisualTree = runs },
            FontFamily = SummaryFont, FontSize = SummaryFontSize, Foreground = InterfaceBrushes.Blue,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            MinHeight = 18, IsEnabled = Editable, HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        if (legacy)
        {
            // Keep one real Button and its existing outer wrap boundary. Only its
            // text cells wrap between source label fragments; this does not model
            // legacy flow across the prefix, link and suffix as one flat panel.
            var fragments = new WrapPanel { Focusable = false };
            measuredCells.Add(prefix);
            foreach (var part in summary.LinkParts)
            {
                var cell = Plain(part.Text);
                cell.Foreground = InterfaceBrushes.Blue;
                cell.FontStyle = part.Italic ? FontStyles.Italic : FontStyles.Normal;
                fragments.Children.Add(cell); measuredCells.Add(cell);
            }
            link.ContentTemplate = null; link.Content = fragments;
        }
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        link.Template = new ControlTemplate(typeof(Button)) { VisualTree = presenter };
        AutomationProperties.SetAutomationId(link, LinkId); AutomationProperties.SetName(link, Caption);
        var suffix = Plain(summary.Suffix);
        Children.Add(link); Children.Add(suffix);
        if (legacy) { measuredCells.Add(suffix); QueueMeasurement(); }
    }

    private void ResetMeasurements()
    {
        foreach (var cell in measuredCells) cell.MinWidth = 0;
    }
    private void QueueMeasurement()
    {
        measurementNeeded = true;
        if (!IsLoaded || measuredCells.Count == 0 || measurementQueued || measurementRunning || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        measurementQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            measurementQueued = false;
            if (IsLoaded && measuredCells.Count != 0) _ = RefreshMeasurementsAsync();
        }));
    }
    private async Task RefreshMeasurementsAsync()
    {
        measurementRunning = true; measurementNeeded = false;
        var generation = measurementGeneration;
        try
        {
            if (PresentationSource.FromVisual(this) is not HwndSource { IsDisposed: false } source || source.Handle == IntPtr.Zero) return;
            var hwnd = source.Handle;
            var dpi = VisualTreeHelper.GetDpi(this);
            if (measuredCells.Count > LegacySearchSummaryMeasurement.MaximumFragments) return;
            var cells = measuredCells.ToArray();
            var inputs = cells.Select(cell => new LegacySearchSummaryMeasurement.Fragment(cell.Text, cell.FontStyle == FontStyles.Italic)).ToArray();
            var widths = await LegacySearchSummaryMeasurement.MeasureAsync(hwnd, Environment.ProcessId, dpi.DpiScaleX, dpi.DpiScaleY, inputs);
            if (widths is null || !IsLoaded || generation != measurementGeneration || source.IsDisposed ||
                PresentationSource.FromVisual(this) != source || source.Handle != hwnd || !VisualTreeHelper.GetDpi(this).Equals(dpi) ||
                !LegacySearchSummaryMeasurement.IsCurrentTarget(hwnd, Environment.ProcessId, dpi.DpiScaleX, dpi.DpiScaleY)) return;
            // A minimum reserves the source label cell without clipping a wider
            // WPF glyph run. Failure leaves ordinary readable WPF natural sizes.
            for (var i = 0; i < cells.Length; i++) cells[i].MinWidth = widths[i];
        }
        catch (Exception error)
        {
            System.Diagnostics.Trace.TraceWarning("Search summary measurement unavailable: {0}", error.GetType().Name);
            if (generation == measurementGeneration) ResetMeasurements();
        }
        finally
        {
            measurementRunning = false;
            if (measurementNeeded) QueueMeasurement();
        }
    }
}

/// <summary>Renders source italic numeric fragments and regular conjunctions within one editable link.</summary>
internal sealed class SearchCodeSummaryRuns : TextBlock
{
    internal static readonly DependencyProperty PartsProperty = DependencyProperty.Register(nameof(Parts), typeof(IReadOnlyList<SearchDocumentCodeSummaryPart>), typeof(SearchCodeSummaryRuns),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (owner, _) => ((SearchCodeSummaryRuns)owner).Rebuild()));
    public IReadOnlyList<SearchDocumentCodeSummaryPart>? Parts { get => (IReadOnlyList<SearchDocumentCodeSummaryPart>?)GetValue(PartsProperty); set => SetValue(PartsProperty, value); }
    public SearchCodeSummaryRuns() { TextWrapping = TextWrapping.Wrap; }
    private void Rebuild()
    {
        Inlines.Clear(); if (Parts is null) return;
        foreach (var part in Parts) Inlines.Add(new Run(part.Text) { FontStyle = part.Italic ? FontStyles.Italic : FontStyles.Normal });
    }
}
