using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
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
    private static FrameworkPropertyMetadata Changed(object? value) => new(value, FrameworkPropertyMetadataOptions.AffectsMeasure,
        (owner, _) => ((SearchCodeSummaryView)owner).Rebuild());

    public SearchCodeSummaryView() { MinHeight = 18; Background = Brushes.Transparent; }
    private void Rebuild()
    {
        Children.Clear(); if (Summary is not { } summary) return;
        TextBlock Plain(string text) => new()
        { Text = text, FontFamily = SummaryFont, FontSize = SummaryFontSize, Foreground = InterfaceBrushes.ControlText, MinHeight = 18, VerticalAlignment = VerticalAlignment.Top };
        Children.Add(Plain((Fixed ? "🔒 " : "") + summary.Prefix));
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
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter)); presenter.SetValue(ContentPresenter.ContentSourceProperty, "Content");
        link.Template = new ControlTemplate(typeof(Button)) { VisualTree = presenter };
        AutomationProperties.SetAutomationId(link, LinkId); AutomationProperties.SetName(link, Caption);
        Children.Add(link); Children.Add(Plain(summary.Suffix));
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
