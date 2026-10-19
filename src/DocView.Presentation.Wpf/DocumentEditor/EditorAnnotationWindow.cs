using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Отделённый диалог стиля маркера, рамки, текста и заметки, общий для редактирования TIFF и PDF.</summary>
/// <remarks>The portable model retains complete original style, revision and bounds. This window owns
/// no native font/image/DB resource and never commits while controls are being edited. Close/Esc cancel;
/// OK returns one captured intent. The surface owns the finite modeless request and later command task.</remarks>
internal sealed class EditorAnnotationWindow : Window
{
    private readonly EditorAnnotationDialogViewModel model;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<Action> refreshers = [];
    private bool updating;
    internal EditorAnnotationIntent? Result { get; private set; }

    internal EditorAnnotationWindow(EditorAnnotationDialogViewModel model)
    {
        if (model.HasText && model.Font is null) throw new InvalidOperationException("Annotation font is unavailable.");
        this.model = model; DataContext = model;
        var numericCulture = DesktopLanguagePresentation.Culture(Dispatcher);
        model.CaptureFormattingCulture(numericCulture);
        LegacyParityVisuals.Dialog(this);
        Title = model.Kind switch { EditingAnnotationKind.Marker => "Маркер", EditingAnnotationKind.Frame => "Рамка", EditingAnnotationKind.Text => "Текст", _ => "Заметка" };
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        Width = model.HasText ? 510 : 380; SizeToContent = SizeToContent.Height; MaxHeight = 720;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Editor.Annotation.Window");
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (model.HasText)
        {
            var text = new TextBox { Height = 140, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = DocumentEditingState.MaximumAnnotationTextCharacters };
            text.SetBinding(TextBox.TextProperty, new Binding(nameof(model.Text)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            AutomationProperties.SetAutomationId(text, "Editor.Annotation.Text"); DialogCaptions.Name(text, "Текст"); panel.Children.Add(text);
            var font = new WrapPanel { Margin = new Thickness(0, 7, 0, 5) }; panel.Children.Add(font);
            var family = new ComboBox { Width = 220, Margin = new Thickness(0, 0, 6, 0), IsEditable = true, MaxDropDownHeight = 250 };
            family.SetBinding(ComboBox.TextProperty, new Binding(nameof(model.FontFamilyInput)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            family.Loaded += (_, _) => { if (family.Template.FindName("PART_EditableTextBox", family) is TextBox input) input.MaxLength = 256; };
            // Типизированный независимый ввод семейства поддерживает любое имя; файлы системных шрифтов не перечисляются в потоке интерфейса.
            family.ItemsSource = new[] { "Arial", "Times New Roman", "Courier New", model.Font!.Family }.Distinct(StringComparer.Ordinal).ToArray();
            AutomationProperties.SetAutomationId(family, "Editor.Annotation.FontFamily"); DialogCaptions.Name(family, "Шрифт"); font.Children.Add(family);
            var size = new ComboBox { Width = 72, IsEditable = true };
            size.ItemsSource = new double[] { 6, 8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 72, 96 }.Select(value => value.ToString(numericCulture)).ToArray();
            size.SetBinding(ComboBox.TextProperty, new Binding(nameof(model.FontPointSizeInput)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            size.Loaded += (_, _) => { if (size.Template.FindName("PART_EditableTextBox", size) is TextBox input) input.MaxLength = 32; };
            AutomationProperties.SetAutomationId(size, "Editor.Annotation.FontSize"); DialogCaptions.Name(size, "Размер шрифта"); font.Children.Add(size);
            FontFlag("Жирный", "Bold", value => value.Weight >= 700, (value, enabled) => value with { Weight = enabled ? 700 : 400 });
            FontFlag("Курсив", "Italic", value => value.Italic, (value, enabled) => value with { Italic = enabled });
            FontFlag("Подчёркнутый", "Underline", value => value.Underline, (value, enabled) => value with { Underline = enabled });
            FontFlag("Зачёркнутый", "Strikeout", value => value.Strikeout, (value, enabled) => value with { Strikeout = enabled });
            ColorChoice("Цвет текста", "TextColor", () => model.TextColor, value => model.TextRgbInput = (value & 0xFFFFFFu).ToString("X6", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (model.HasPrimaryColor)
        {
            ColorChoice(model.Kind == EditingAnnotationKind.Frame ? "Цвет рамки" : "Цвет заливки", "PrimaryColor", () => model.PrimaryColor, value => model.PrimaryRgbInput = (value & 0xFFFFFFu).ToString("X6", System.Globalization.CultureInfo.InvariantCulture));
            var alphaLabel = DialogCaptions.Text("Непрозрачность"); alphaLabel.Margin = new Thickness(0, 6, 0, 0); panel.Children.Add(alphaLabel);
            var alpha = new Slider { Minimum = 0, Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
            AutomationProperties.SetAutomationId(alpha, "Editor.Annotation.Opacity"); DialogCaptions.Associate(alpha, alphaLabel, "Непрозрачность"); panel.Children.Add(alpha);
            alpha.ValueChanged += (_, _) => { if (!updating) model.PrimaryOpacity = (byte)alpha.Value; }; refreshers.Add(() => alpha.Value = model.PrimaryOpacity);
        }
        if (model.HasThickness)
        {
            var widthLabel = DialogCaptions.Text("Толщина рамки (‰ короткой стороны)"); widthLabel.Margin = new Thickness(0, 6, 0, 0); panel.Children.Add(widthLabel);
            var width = new Slider { Minimum = 0, Maximum = 1000, TickFrequency = 1, IsSnapToTickEnabled = true };
            AutomationProperties.SetAutomationId(width, "Editor.Annotation.Thickness"); DialogCaptions.Associate(width, widthLabel, "Толщина рамки (‰ короткой стороны)"); panel.Children.Add(width);
            width.ValueChanged += (_, _) => { if (!updating) model.RelativeThickness = (int)width.Value; }; refreshers.Add(() => width.Value = model.RelativeThickness);
        }
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); panel.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(buttons);
        var ok = LegacyParityVisuals.ActionButton(new Button { Content = "OK", MinWidth = 80, Padding = new Thickness(5), Margin = new Thickness(3), IsDefault = true });
        ok.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanConfirm))); AutomationProperties.SetAutomationId(ok, "Editor.Annotation.OK");
        ok.Click += (_, _) => { if (model.TryAccept(out var intent)) { Result = intent; Close(); } }; buttons.Children.Add(ok);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 80, Padding = new Thickness(5), Margin = new Thickness(3) });
        AutomationProperties.SetAutomationId(cancel, "Editor.Annotation.Cancel"); cancel.Click += (_, _) => Close(); buttons.Children.Add(cancel);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; if (!DialogEscape.ClosePopup(this)) Close(); } };
        model.PropertyChanged += Changed;
        Closed += (_, _) => { model.PropertyChanged -= Changed; if (Result is null) model.Cancel(); model.Dispose(); completion.TrySetResult(); };
        Refresh();

        void FontFlag(string caption, string id, Func<EditingAnnotationFont, bool> read, Func<EditingAnnotationFont, bool, EditingAnnotationFont> write)
        {
            var check = new CheckBox { Content = caption, Margin = new Thickness(0, 2, 0, 2) };
            DesktopLanguagePresentation.Mark(check, ContentControl.ContentProperty);
            AutomationProperties.SetAutomationId(check, "Editor.Annotation." + id); panel.Children.Add(check);
            check.Click += (_, _) => { if (!updating && model.Font is { } value) model.Font = write(value, check.IsChecked == true); };
            refreshers.Add(() => check.IsChecked = model.Font is { } value && read(value));
        }
        void ColorChoice(string caption, string id, Func<uint> read, Action<uint> write)
        {
            var colorLabel = DialogCaptions.Text(caption); colorLabel.Margin = new Thickness(0, 5, 0, 2); panel.Children.Add(colorLabel);
            var combo = new ComboBox { MinWidth = 170, HorizontalAlignment = HorizontalAlignment.Left, SelectedValuePath = "Tag" };
            var colors = new Dictionary<uint, string> { [0xFF000000] = "Чёрный", [0xFFFFFFFF] = "Белый", [0xFFFF0000] = "Красный", [0xFF00FF00] = "Зелёный", [0xFF0000FF] = "Синий", [0xFFFFFF00] = "Жёлтый", [0xFFFF00FF] = "Пурпурный", [0xFF00FFFF] = "Голубой" };
            uint original = read() | 0xFF000000u; colors.TryAdd(original, "Исходный цвет");
            foreach (var pair in colors)
            { var item = new ComboBoxItem { Tag = pair.Key, Content = pair.Value }; DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty); combo.Items.Add(item); }
            AutomationProperties.SetAutomationId(combo, "Editor.Annotation." + id); DialogCaptions.Associate(combo, colorLabel, caption); panel.Children.Add(combo);
            combo.SelectionChanged += (_, _) => { if (!updating && combo.SelectedValue is uint value) write(value); };
            refreshers.Add(() => combo.SelectedValue = read() | 0xFF000000u);
            var rgb = new TextBox { Width = 90, MaxLength = 6, Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "RGB: 6 шестнадцатеричных цифр" };
            rgb.SetBinding(TextBox.TextProperty, new Binding(id == "TextColor" ? nameof(model.TextRgbInput) : nameof(model.PrimaryRgbInput)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            AutomationProperties.SetAutomationId(rgb, "Editor.Annotation." + id + ".RGB"); DialogCaptions.Name(rgb, "RGB: 6 шестнадцатеричных цифр"); panel.Children.Add(rgb);
        }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Refresh();
    private void Refresh() { updating = true; try { foreach (var refresh in refreshers) refresh(); } finally { updating = false; } }
    /// <summary>Показывает однократно; родитель владеет отменой и сроком и ожидает фактическое Closed до отправки.</summary>
    internal Task PickAsync() { Show(); return completion.Task; }
}
