using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Globalization;
using System.Windows.Markup;

internal static partial class Program
{
    private static object SearchSummaryFontFacts(Window window)
    {
        var links = Descendants(window).OfType<Button>()
            .Where(button => AutomationProperties.GetAutomationId(button) == "Found.Summary.0").Take(2).ToArray();
        if (links.Length != 1) return new { Status = "NO_UNIQUE_CODE_SUMMARY_LINK", ActualMatches = links.Length, ReadOnlyGettersOnly = true };
        var link = links[0];
        FrameworkElement? summary = null;
        for (DependencyObject? current = VisualTreeHelper.GetParent(link); current is not null; current = VisualTreeHelper.GetParent(current))
            if (current is FrameworkElement element && element.GetType().FullName == "DocView.Presentation.Wpf.SearchCodeSummaryView") { summary = element; break; }
        if (summary is null) return new { Status = "NO_ACTUAL_CODE_SUMMARY_VIEW", ReadOnlyGettersOnly = true };
        var blocks = Descendants(summary).OfType<TextBlock>().Take(163).ToArray();
        if (blocks.Length > 162) throw new InvalidOperationException("Bounded summary font observation exceeded162 text cells.");
        var before = link.RenderSize; var summaryBefore = summary.RenderSize;
        string beforeState = SearchSummaryActualFontState(link, summary, blocks);
        var facts = new
        {
            Status = "ACTUAL_PUBLIC_SUMMARY_FONT_GETTERS", ReadOnlyGettersOnly = true, NoMeasureArrangeOrLayoutCalls = true,
            NoFontTextOrStateAssignments = true, WindowVisible = window.IsVisible,
            ProbeOwnedFormattedTextOnly = true, NoRealControlMeasureArrangeOrSetters = true,
            ExpectedAuthoredCode = string.Equals(SearchSummaryLinkText(link), "666001", StringComparison.Ordinal),
            SizingObservation = ObserveSearchSummarySizing(window),
            Link = new { ActualType = link.GetType().FullName, Id = AutomationProperties.GetAutomationId(link), Content = SearchSummaryLinkText(link),
                ContentType = link.Content?.GetType().FullName,
                link.FontFamily.Source, link.FontSize, FontStyle = link.FontStyle.ToString(), FontWeight = link.FontWeight.ToString(),
                FontStretch = link.FontStretch.ToString(), Language = link.Language.IetfLanguageTag,
                TextFormattingMode = TextOptions.GetTextFormattingMode(link).ToString(), TextRenderingMode = TextOptions.GetTextRenderingMode(link).ToString(),
                link.ActualWidth, link.ActualHeight, link.DesiredSize, link.RenderSize, link.Padding, link.BorderThickness, link.Margin,
                link.IsVisible, link.IsEnabled, link.IsKeyboardFocused, link.IsMouseOver },
            TextBlocks = blocks.Select(block => new
            {
                ActualType = block.GetType().FullName, block.Text, block.FontFamily.Source, block.FontSize,
                FontStyle = block.FontStyle.ToString(), FontWeight = block.FontWeight.ToString(), FontStretch = block.FontStretch.ToString(),
                Language = block.Language.IetfLanguageTag, FlowDirection = block.FlowDirection.ToString(),
                TextFormattingMode = TextOptions.GetTextFormattingMode(block).ToString(), TextRenderingMode = TextOptions.GetTextRenderingMode(block).ToString(),
                block.MinWidth, block.ActualWidth, block.ActualHeight, block.DesiredSize, block.RenderSize, block.Padding, block.Margin,
                IsMeasureValid = block.IsMeasureValid, IsArrangeValid = block.IsArrangeValid,
                FormattedTextMeasurement = SearchSummaryBlockMeasurement(block),
                Runs = block.Inlines.OfType<Run>().Take(33).Select(run => new
                {
                    run.Text, run.FontFamily.Source, run.FontSize, FontStyle = run.FontStyle.ToString(), FontWeight = run.FontWeight.ToString(),
                    FontStretch = run.FontStretch.ToString(), Language = run.Language.IetfLanguageTag,
                    TextFormattingMode = TextOptions.GetTextFormattingMode(run).ToString(), TextRenderingMode = TextOptions.GetTextRenderingMode(run).ToString(),
                    FormattedTextMeasurement = SearchSummaryRunMeasurement(block, run),
                    RunIsContentNotVisual = true
                }).ToArray()
            }).ToArray(),
            Scope = "Actual public properties plus probe-owned WPF FormattedText measurements; no real-control measure/arrange/font/text/state setters, WinForms oracle or source/binary equivalence claim."
        };
        if (link.RenderSize != before || summary.RenderSize != summaryBefore || SearchSummaryActualFontState(link, summary, blocks) != beforeState)
            throw new InvalidOperationException("Actual summary geometry changed during public font getter observation.");
        return facts;
    }

    private static string SearchSummaryActualFontState(Button link, FrameworkElement summary, TextBlock[] blocks) => System.Text.Json.JsonSerializer.Serialize(new
    {
        Link = new { Content = SearchSummaryLinkText(link), Family = link.FontFamily.Source, link.FontSize, Style = link.FontStyle.ToString(), Weight = link.FontWeight.ToString(), Stretch = link.FontStretch.ToString(),
            link.Padding, link.BorderThickness, link.Margin, link.ActualWidth, link.ActualHeight, link.DesiredSize, link.RenderSize },
        Summary = new { summary.ActualWidth, summary.ActualHeight, summary.DesiredSize, summary.RenderSize },
        Blocks = blocks.Select(block => new { block.Text, Family = block.FontFamily.Source, block.FontSize, Style = block.FontStyle.ToString(), Weight = block.FontWeight.ToString(), Stretch = block.FontStretch.ToString(),
            Language = block.Language.IetfLanguageTag, block.FlowDirection, block.Padding, block.Margin, block.MinWidth, block.ActualWidth, block.ActualHeight, block.DesiredSize, block.RenderSize,
            Formatting = TextOptions.GetTextFormattingMode(block), Rendering = TextOptions.GetTextRenderingMode(block),
            Runs = block.Inlines.OfType<Run>().Select(run => new { run.Text, Family = run.FontFamily.Source, run.FontSize, Style = run.FontStyle.ToString(), Weight = run.FontWeight.ToString(), Stretch = run.FontStretch.ToString(),
                Language = run.Language.IetfLanguageTag, run.FlowDirection }).ToArray() }).ToArray()
    });

    private static string? SearchSummaryLinkText(Button link)
    {
        if (link.Content is string text) return text;
        if (link.Content is not WrapPanel panel || panel.Children.Count > 160 || panel.Children.Cast<UIElement>().Any(child => child is not TextBlock)) return null;
        var parts = panel.Children.Cast<TextBlock>().Select(cell => cell.Text).ToArray();
        if (parts.Any(part => part.Length > 2048) || parts.Sum(part => (long)part.Length) > 8192) return null;
        return string.Concat(parts);
    }

    private sealed record SearchSummaryCell(string Text, string FontFamily, double FontSize, string FontStyle,
        double MinWidth, double ActualWidth, double ActualHeight, double X, double Y, bool MeasureValid, bool ArrangeValid);
    private sealed record SearchSummarySizing(string Status, DateTime ObservedUtc, long WindowHandle, string? LinkText,
        bool ActualLayoutValid, bool WidthReservationsObserved, SearchSummaryCell[] Cells);

    private static SearchSummarySizing ObserveSearchSummarySizing(Window window)
    {
        var links = Descendants(window).OfType<Button>().Where(button => AutomationProperties.GetAutomationId(button) == "Found.Summary.0").Take(2).ToArray();
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle; // Getter only; never EnsureHandle.
        if (links.Length != 1) return new("NO_UNIQUE_ACTUAL_SUMMARY", DateTime.UtcNow, hwnd.ToInt64(), null, false, false, []);
        var link = links[0];
        FrameworkElement? summary = null;
        for (DependencyObject? current = VisualTreeHelper.GetParent(link); current is not null; current = VisualTreeHelper.GetParent(current))
            if (current is FrameworkElement element && element.GetType().FullName == "DocView.Presentation.Wpf.SearchCodeSummaryView") { summary = element; break; }
        if (summary is null) return new("NO_ACTUAL_SUMMARY_VIEW", DateTime.UtcNow, hwnd.ToInt64(), null, false, false, []);
        var blocks = Descendants(summary).OfType<TextBlock>().Take(163).ToArray();
        if (blocks.Length > 162 || blocks.Any(block => block.Text.Length > 2048) || blocks.Sum(block => (long)block.Text.Length) > 8192)
            return new("BOUNDED_SUMMARY_OBSERVATION_EXCEEDED", DateTime.UtcNow, hwnd.ToInt64(), null, false, false, []);
        var cells = blocks.Select(block =>
        {
            var point = block.TranslatePoint(new Point(), window);
            return new SearchSummaryCell(block.Text.Length != 0 ? block.Text : string.Concat(block.Inlines.OfType<Run>().Select(run => run.Text)),
                block.FontFamily.Source, block.FontSize, block.FontStyle.ToString(), block.MinWidth, block.ActualWidth, block.ActualHeight,
                point.X, point.Y, block.IsMeasureValid, block.IsArrangeValid);
        }).ToArray();
        var text = SearchSummaryLinkText(link);
        var valid = window.IsVisible && hwnd != IntPtr.Zero && summary.IsMeasureValid && summary.IsArrangeValid && link.IsMeasureValid && link.IsArrangeValid &&
            text is not null && cells.Length > 0 && cells.All(cell => cell.MeasureValid && cell.ArrangeValid && double.IsFinite(cell.MinWidth) && cell.MinWidth >= 0 &&
                double.IsFinite(cell.ActualWidth) && cell.ActualWidth + .000001 >= cell.MinWidth && double.IsFinite(cell.ActualHeight) && cell.ActualHeight > 0 && double.IsFinite(cell.X) && double.IsFinite(cell.Y));
        var reserved = valid && cells.Where(cell => cell.Text.Length != 0).All(cell => cell.MinWidth > 0);
        return new(!valid ? "ACTUAL_LAYOUT_NOT_VALID" : reserved ? "POSITIVE_CELL_MINWIDTH_RESERVATIONS_OBSERVED" : "NATURAL_LAYOUT_NO_COMPLETE_RESERVATIONS_OBSERVED_REASON_UNAVAILABLE",
            DateTime.UtcNow, hwnd.ToInt64(), text, valid, reserved, cells);
    }

    private static async Task<object> WaitForSearchSummarySizingObservationAsync(Window window)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        string? previous = null; int consecutive = 0, observations = 0;
        SearchSummarySizing? last = null;
        while (elapsed.Elapsed < TimeSpan.FromSeconds(3))
        {
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle).Task
                .WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, 3000 - elapsed.ElapsedMilliseconds)));
            last = ObserveSearchSummarySizing(window); observations++;
            var signature = System.Text.Json.JsonSerializer.Serialize(new { last.WindowHandle, last.LinkText, last.ActualLayoutValid, last.WidthReservationsObserved, last.Cells });
            consecutive = last.ActualLayoutValid && signature == previous ? consecutive + 1 : last.ActualLayoutValid ? 1 : 0;
            previous = signature;
            if (last.ActualLayoutValid && last.LinkText == "666001" && last.WidthReservationsObserved && consecutive >= 3)
                return new { Status = "ACTUAL_RESERVED_CELL_LAYOUT_STABLE_OBSERVED", SizingReadyObserved = true, StableSamples = consecutive, Observations = observations,
                    DeadlineMs = 3000, ElapsedMs = elapsed.ElapsedMilliseconds, Observation = last, NoForcedProductionMeasurement = true, ExpectedWidthsNotHardcoded = true, VisualAcceptance = false };
            if (!window.IsVisible) throw new InvalidOperationException("Search window closed before the bounded sizing observation.");
            await Task.Delay(40);
        }
        // The fallback receipt is a fresh getter observation, not the last sample
        // retained across the final delay. A changed/invalid last layout blocks it.
        last = ObserveSearchSummarySizing(window); observations++;
        var finalSignature = System.Text.Json.JsonSerializer.Serialize(new { last.WindowHandle, last.LinkText, last.ActualLayoutValid, last.WidthReservationsObserved, last.Cells });
        consecutive = last.ActualLayoutValid && finalSignature == previous ? consecutive + 1 : 0;
        if (last is not { ActualLayoutValid: true, LinkText: "666001" } || consecutive < 3)
            throw new InvalidOperationException("Actual summary layout did not provide three fresh stable valid samples within the sizing observation budget.");
        return new { Status = "STABLE_NATURAL_FALLBACK_OBSERVED_NO_SIZING_READY_CLAIM", SizingReadyObserved = false, StableSamples = consecutive, Observations = observations,
            DeadlineMs = 3000, ElapsedMs = elapsed.ElapsedMilliseconds, Observation = last, Reason = "No complete public cell MinWidth reservations observed; pending/error cause is unavailable through public getters",
            NoForcedProductionMeasurement = true, ExpectedWidthsNotHardcoded = true, VisualAcceptance = false };
    }

    private static object SearchSummaryBlockMeasurement(TextBlock block)
    {
        var runs = block.Inlines.OfType<Run>().Take(33).ToArray();
        if (runs.Length > 32 || runs.Length != block.Inlines.Count)
            return new { Status = "UNSUPPORTED_INLINE_SHAPE_NO_MEASUREMENT", NoRealControlMutation = true };
        string text = runs.Length == 0 ? block.Text : string.Concat(runs.Select(run => run.Text));
        return SearchSummaryFormattedText(block, text, block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch,
            block.FontSize, block.Foreground, block.Language, block.FlowDirection, runs);
    }

    private static object SearchSummaryRunMeasurement(TextBlock host, Run run) => SearchSummaryFormattedText(host, run.Text,
        run.FontFamily, run.FontStyle, run.FontWeight, run.FontStretch, run.FontSize, run.Foreground, run.Language, run.FlowDirection, null);

    private static object SearchSummaryFormattedText(TextBlock host, string text, FontFamily family, FontStyle style,
        FontWeight weight, FontStretch stretch, double size, Brush foreground, XmlLanguage language, FlowDirection direction, Run[]? ranges)
    {
        var culture = CultureInfo.GetCultureInfo(language.IetfLanguageTag);
        var mode = TextOptions.GetTextFormattingMode(host);
        double pixelsPerDip = VisualTreeHelper.GetDpi(host).PixelsPerDip;
        var typeface = new Typeface(family, style, weight, stretch);
        var probe = new FormattedText(text, culture, direction, typeface, size, foreground, null, mode, pixelsPerDip)
        { TextAlignment = host.TextAlignment };
        if (ranges is not null)
        {
            int offset = 0;
            foreach (var run in ranges)
            {
                int length = run.Text.Length;
                if (length > 0)
                {
                    // Assign only probe-owned ranges; actual Inline/Run properties remain untouched.
                    probe.SetFontFamily(run.FontFamily, offset, length); probe.SetFontStyle(run.FontStyle, offset, length);
                    probe.SetFontWeight(run.FontWeight, offset, length); probe.SetFontStretch(run.FontStretch, offset, length);
                    probe.SetFontSize(run.FontSize, offset, length); probe.SetCulture(CultureInfo.GetCultureInfo(run.Language.IetfLanguageTag), offset, length);
                }
                offset += length;
            }
        }
        return new
        {
            Status = "PROBE_OWNED_FORMATTED_TEXT_UNBOUNDED", Text = text, FontFamily = family.Source, FontStyle = style.ToString(),
            FontWeight = weight.ToString(), FontStretch = stretch.ToString(), FontSizeDip = size, Culture = culture.Name,
            FlowDirection = direction.ToString(), TextFormattingMode = mode.ToString(), PixelsPerDip = pixelsPerDip,
            AppliedActualRunRanges = ranges is not null, NumberSubstitution = "Null/default diagnostic; no custom substitution copied",
            probe.Width, probe.WidthIncludingTrailingWhitespace, probe.Height, probe.Baseline, probe.Extent,
            probe.OverhangLeading, probe.OverhangTrailing, probe.OverhangAfter,
            HostDesiredSize = host.DesiredSize, HostRenderSize = host.RenderSize, host.ActualWidth, host.ActualHeight, host.MinWidth, host.MinHeight,
            NoRealControlMutation = true, NoDrawingOrLayoutCalls = true
        };
    }
}
