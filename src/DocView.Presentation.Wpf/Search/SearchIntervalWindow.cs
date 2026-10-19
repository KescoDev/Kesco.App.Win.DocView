using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный диалог интервала: варианты сравнения слева, значения справа, необязательные флажки Today и унаследованная нижняя область.</summary>
/// <remarks>Uses NumericIntervalSearchForm 330×207 and DateIntervalSearchForm 330×256 resource client sizes.
/// WPF DatePicker replaces the legacy date control while Core owns draft/radio/Today semantics. This View owns
/// no I/O, timers or search task. OK returns a detached patch; Cancel/owner close returns null. Its caller must
/// apply the captured editor session through FoundSearchViewModel, rejecting stale original XML.</remarks>
internal sealed class SearchIntervalWindow : Window, IOwnedLookupWindow
{
    private readonly SearchIntervalEditorState draft;
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Action> updateFields = [];
    private readonly List<Action> captureFields = [];
    private readonly TextBlock error;
    private IReadOnlyDictionary<string, string>? result;

    internal SearchIntervalWindow(SearchEditorOption option, DateTime today)
    {
        draft = new(option, today);
        Title = SearchSourceCatalog.Find(option.Name)!.Caption;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        AutomationProperties.SetAutomationId(this, "Found.Interval.Window");
        int height = draft.IsDate ? 256 : 207;
        var root = new Grid { Width = 330, Height = height, Background = InterfaceBrushes.Control }; Content = root;
        // Фиксированные исходные клиентские координаты существуют только в этом View; черновик владеет каждым значением и выбором режима.
        var body = new Canvas { Height = height - 40, VerticalAlignment = VerticalAlignment.Top }; root.Children.Add(body);
        int[] y = draft.IsDate ? [16, 61, 105, 146] : [16, 48, 80, 110];
        var modes = new[] { SearchIntervalMode.Equal, SearchIntervalMode.AtMost, SearchIntervalMode.AtLeast, SearchIntervalMode.Range };
        string[] captions = ["совпадает", "меньше или равно", "больше или равно", "в интервале"];
        for (int i = 0; i < modes.Length; i++)
        {
            var mode = modes[i];
            var radio = new RadioButton { Content = captions[i], GroupName = "Interval", IsChecked = draft.Mode == mode };
            DesktopLanguagePresentation.Mark(radio, RadioButton.ContentProperty);
            Put(body, radio, 8, y[i], 152, 24, "Found.Interval.Mode." + mode);
            radio.Checked += (_, _) => { draft.Mode = mode; UpdateFields(); };
        }
        Value(draft.Equal, value => draft.Equal = value, SearchIntervalMode.Equal, 184, y[0], () => draft.EqualToday);
        Value(draft.AtMost, value => draft.AtMost = value, SearchIntervalMode.AtMost, 184, y[1], () => draft.AtMostToday);
        Value(draft.AtLeast, value => draft.AtLeast = value, SearchIntervalMode.AtLeast, 184, y[2], () => draft.AtLeastToday);
        Value(draft.Minimum, value => draft.Minimum = value, SearchIntervalMode.Range, 184, y[3], () => false, "Minimum");
        Value(draft.Maximum, value => draft.Maximum = value, SearchIntervalMode.Range, 184, y[3] + (draft.IsDate ? 24 : 26), () => false, "Maximum");
        Put(body, DialogCaptions.Static(new TextBlock { Text = "От:" }, TextBlock.TextProperty), 151, y[3] + 2, 33, 20, "Found.Interval.FromLabel");
        Put(body, DialogCaptions.Static(new TextBlock { Text = "До:" }, TextBlock.TextProperty), 160, y[3] + (draft.IsDate ? 24 : 29), 24, 20, "Found.Interval.ToLabel");
        if (draft.IsDate)
        {
            Today(SearchIntervalMode.Equal, 38, draft.EqualToday, value => draft.EqualToday = value);
            Today(SearchIntervalMode.AtMost, 87, draft.AtMostToday, value => draft.AtMostToday = value);
            Today(SearchIntervalMode.AtLeast, 126, draft.AtLeastToday, value => draft.AtLeastToday = value);
            if (draft.AllowsMissing)
            {
                var absent = DialogCaptions.Static(new RadioButton { Content = "не указана", GroupName = "Interval", IsChecked = draft.Mode == SearchIntervalMode.Missing }, ContentControl.ContentProperty);
                Put(body, absent, 8, 193, 120, 17, "Found.Interval.Mode.Missing");
                absent.Checked += (_, _) => { draft.Mode = SearchIntervalMode.Missing; UpdateFields(); };
            }
        }
        var footer = new Grid { Height = 40, VerticalAlignment = VerticalAlignment.Bottom }; root.Children.Add(footer);
        error = new TextBlock { Foreground = InterfaceBrushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 168, 0), FontSize = 10 };
        CompletedDialogVisuals.BoundedText(error, 40); AutomationProperties.SetAutomationId(error, "Found.Interval.Error"); footer.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Width = 168 };
        footer.Children.Add(actions);
        var ok = new Button { Content = "OK", IsDefault = true, Width = 75, Height = 23, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true, Width = 75, Height = 23, Margin = new Thickness(5, 0, 0, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(ok, "Found.Interval.OK"); AutomationProperties.SetAutomationId(cancel, "Found.Interval.Cancel");
        actions.Children.Add(ok); actions.Children.Add(cancel);
        ok.Click += (_, _) =>
        {
            try { foreach (var capture in captureFields) capture(); result = draft.Attributes(); Close(); }
            catch (ArgumentException problem) { error.Text = problem.Message; }
        };
        cancel.Click += (_, _) => Close(); Closed += (_, _) => completion.TrySetResult(result); UpdateFields();

        void Value(string initial, Action<string> set, SearchIntervalMode mode, int x, int top, Func<bool> symbolic, string? suffix = null)
        {
            Control input;
            if (draft.IsDate)
            {
                var date = new DatePicker { Language = XmlLanguage.GetLanguage("ru-RU"), SelectedDateFormat = DatePickerFormat.Short };
                date.DateValidationError += (_, args) => args.ThrowException = false;
                if (DateTime.TryParseExact(initial, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) date.SelectedDate = parsed;
                else date.Text = initial;
                input = date;
                captureFields.Add(() => { if (draft.Mode == mode && !symbolic()) set(date.Text); });
            }
            else
            {
                var text = new TextBox { Text = initial, MaxLength = 128 }; input = text;
                captureFields.Add(() => { if (draft.Mode == mode) set(text.Text); });
            }
            Put(body, input, x, top, 136, draft.IsDate ? 23 : 20, "Found.Interval.Value." + (suffix ?? mode.ToString()));
            AutomationProperties.SetName(input, (draft.IsDate ? "Дата: " : "Значение: ") + (suffix switch
            {
                "Minimum" => "от",
                "Maximum" => "до",
                _ => mode switch
                {
                    SearchIntervalMode.Equal => "совпадает",
                    SearchIntervalMode.AtMost => "меньше или равно",
                    SearchIntervalMode.AtLeast => "больше или равно",
                    _ => "в интервале"
                }
            }));
            updateFields.Add(() => input.IsEnabled = draft.Mode == mode && !symbolic());
        }
        void Today(SearchIntervalMode mode, int top, bool initial, Action<bool> set)
        {
            var checkbox = DialogCaptions.Static(new CheckBox { Content = "Сегодня", IsChecked = initial }, ContentControl.ContentProperty);
            Put(body, checkbox, 184, top, 100, 17, "Found.Interval.Today." + mode);
            checkbox.Checked += (_, _) => { set(true); UpdateFields(); };
            checkbox.Unchecked += (_, _) => { set(false); UpdateFields(); };
            updateFields.Add(() => checkbox.IsEnabled = draft.Mode == mode);
        }
    }
    private static void Put(Canvas canvas, FrameworkElement control, int left, int top, int width, int height, string id)
    { control.Width = width; control.Height = height; Canvas.SetLeft(control, left); Canvas.SetTop(control, top); AutomationProperties.SetAutomationId(control, id); canvas.Children.Add(control); }
    private void UpdateFields() { foreach (var update in updateFields) update(); }
    /// <summary>Показывает собственный отделённый редактор и завершается только при фактическом закрытии.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
