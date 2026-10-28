using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source toolbar composition: editable page/scale combos and the compact page-range field.</summary>
internal sealed partial class DocumentEditorSurface
{
    private bool refreshPageRanges = true;

    /// <summary>Places the legacy editable page selector between the arrows; navigation stays in the borrowed Core command.</summary>
    private void AddPageChoice(Panel parent, ComboBox? existing = null, TextBlock? existingTotal = null)
    {
        var number = existing ?? new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 52, Margin = new Thickness(2), MaxDropDownHeight = 250 };
        number.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        VirtualizingPanel.SetIsVirtualizing(number, true); ScrollViewer.SetCanContentScroll(number, true);
        AutomationProperties.SetAutomationId(number, "Editor.PageNumber");
        number.SetBinding(ComboBox.TextProperty, new Binding(nameof(editor.PageNumber)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        number.PreviewKeyDown += async (_, args) =>
        { if (args.Key == Key.Enter) { args.Handled = true; number.IsDropDownOpen = false; await editor.GoToPageCommand.ExecuteAsync(); } };
        number.SelectionChanged += async (_, _) =>
        { if (!updating && !closing && number.SelectedItem is int ordinal) { editor.PageNumber = ordinal.ToString(CultureInfo.InvariantCulture); await editor.GoToPageCommand.ExecuteAsync(); } };
        if (outputCopy && existing is not null) SizeOutputPageNumber(number);
        int count = -1;
        refreshers.Add(() =>
        {
            if (count != editor.IncludedPageCount) { count = editor.IncludedPageCount; number.ItemsSource = new PreviewPageNumbers(count); }
            if (!number.IsKeyboardFocusWithin) number.SelectedItem = editor.CurrentPageNumber;
            number.IsEnabled = editor.GoToPageCommand.CanExecute(null);
        });
        if (existing is null) parent.Children.Add(number);
        var total = existingTotal ?? new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) };
        total.SetBinding(TextBlock.TextProperty, new Binding(nameof(editor.IncludedPageCount)) { Source = editor, StringFormat = "/ {0}" });
        if (existingTotal is null) parent.Children.Add(total);
    }

    /// <summary>Matches the source's empty-20/populated-text-plus-chrome contract using the actual WPF template.</summary>
    private void SizeOutputPageNumber(ComboBox number)
    {
        void UpdateWidth(object? sender = null, EventArgs? args = null)
        {
            if (closing || !number.IsLoaded) return;
            var measured = OutputPageNumberWidth.Measure(number, editor.IncludedPageCount);
            if (Math.Abs(number.Width - measured.RequiredWidth) > .01) number.Width = measured.RequiredWidth;
        }
        number.Loaded += (_, _) => { number.LayoutUpdated += UpdateWidth; UpdateWidth(); };
        number.Unloaded += (_, _) => number.LayoutUpdated -= UpdateWidth;
        refreshers.Add(() => UpdateWidth());
    }

    /// <summary>Combines fit modes and explicit percentages in the source toolbar's single scale selector.</summary>
    private void AddScaleChoice(Panel parent, ComboBox? existing = null)
    {
        var scale = existing ?? new ComboBox { IsEditable = true, IsTextSearchEnabled = false, Width = 135, Margin = new Thickness(2) };
        AutomationProperties.SetAutomationId(scale, "Editor.ZoomMode");
        var modes = new Dictionary<EditorDisplayMode, string>
        {
            [EditorDisplayMode.FitWidth] = "По ширине",
            [EditorDisplayMode.FitHeight] = "По высоте",
            [EditorDisplayMode.FitPage] = "Вся страница",
            [EditorDisplayMode.PhysicalSize] = "Физический размер"
        };
        foreach (var pair in modes) scale.Items.Add(new ComboBoxItem { Content = pair.Value, Tag = pair.Key });
        foreach (double value in new[] { .1, .25, .33, .5, .75, 1, 2, 5 })
            scale.Items.Add(new ComboBoxItem { Content = (value * 100).ToString("0.#", DesktopLanguagePresentation.Culture(Dispatcher)) + "%", Tag = value });
        scale.SelectionChanged += async (_, _) =>
        {
            if (updating || closing || scale.SelectedItem is not ComboBoxItem item) return;
            if (item.Tag is EditorDisplayMode mode) await editor.DisplayModeCommand.ExecuteAsync(mode);
            else if (item.Tag is double factor) await editor.DisplayScaleCommand.ExecuteAsync(factor);
        };
        scale.PreviewKeyDown += async (_, args) =>
        {
            if (args.Key != Key.Enter) return;
            args.Handled = true; scale.IsDropDownOpen = false;
            string input = scale.Text.Trim().TrimEnd('%');
            if (double.TryParse(input, NumberStyles.Float, DesktopLanguagePresentation.Culture(Dispatcher), out double percent) && editor.DisplayScaleCommand.CanExecute(percent / 100))
            { error = ""; await editor.DisplayScaleCommand.ExecuteAsync(percent / 100); }
            else { error = "Введите допустимый масштаб в процентах."; Refresh(); }
        };
        refreshers.Add(() =>
        {
            foreach (ComboBoxItem item in scale.Items)
                item.IsEnabled = item.Tag is EditorDisplayMode mode ? editor.DisplayModeCommand.CanExecute(mode) : editor.DisplayScaleCommand.CanExecute(item.Tag);
            if (!scale.IsKeyboardFocusWithin)
                scale.Text = modes.TryGetValue(editor.DisplayMode, out string? name) ? name : (editor.DisplayScale * 100).ToString("0.#", DesktopLanguagePresentation.Culture(Dispatcher)) + "%";
            scale.IsEnabled = !editor.IsClosed && editor.IncludedPageCount > 0;
        });
        if (existing is null) parent.Children.Add(scale);
    }

    /// <summary>Creates the compact range field/menu; Core parses ordinals without decoding offscreen pages or changing history.</summary>
    private void AddPageRanges(Panel parent)
    {
        var ranges = new TextBox
        {
            Width = 80,
            MaxLength = 65536,
            Margin = new Thickness(4, 2, 1, 2),
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Введите номера или диапазоны страниц через запятую. Например: 1,3,5-12."
        };
        AutomationProperties.SetAutomationId(ranges, "Editor.PageRanges"); parent.Children.Add(ranges);
        bool edited = false;
        ranges.TextChanged += (_, _) => { if (!updating) edited = true; };
        void Apply()
        { if (!edited || updating || closing) return; edited = false; editor.TrySelectPageRanges(ranges.Text); }
        ranges.PreviewKeyDown += (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; Apply(); page.Focus(); } };
        ranges.LostKeyboardFocus += (_, _) => Apply();
        var button = new Button { Content = CommandIcons.Content("Editor.PageRanges.Menu", "Выделение страниц", true), Width = 22, Height = 26, Margin = new Thickness(0, 0, 4, 0) };
        AutomationProperties.SetAutomationId(button, "Editor.PageRanges.Menu"); AutomationProperties.SetName(button, "Выделение страниц"); parent.Children.Add(button);
        var menu = new ContextMenu(); button.ContextMenu = menu;
        foreach (var (caption, id, action) in new (string, string, Action)[]
        {
            ("Выделить все", "All", () => editor.SelectIncludedPages()),
            ("Снять выделение", "None", () => editor.TrySelectPageRanges("")),
            ("Обратить выделение", "Invert", () => editor.SelectIncludedPages(true))
        })
        {
            var item = new MenuItem { Header = caption, Command = Local(_ => { action(); return Task.CompletedTask; }, () => editor.GoToPageCommand.CanExecute(null)) };
            AutomationProperties.SetAutomationId(item, "Editor.PageRanges." + id); menu.Items.Add(item);
        }
        button.Click += (_, _) => { Apply(); menu.PlacementTarget = button; menu.IsOpen = true; };
        refreshers.Add(() =>
        {
            if (refreshPageRanges && !ranges.IsKeyboardFocusWithin) { refreshPageRanges = false; ranges.Text = editor.GetSelectedPageRanges(); }
            ranges.IsEnabled = button.IsEnabled = editor.GoToPageCommand.CanExecute(null);
        });
    }
}
