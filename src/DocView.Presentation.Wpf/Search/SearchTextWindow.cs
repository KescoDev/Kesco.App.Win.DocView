using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные TextSearchForm/Text0SearchForm с буквальным состоянием черновика вне представления.</summary>
/// <remarks>Client sizes/placements come from their resources: 250×119 text plus radios, or 306×183 free text
/// plus explanatory labels. The inherited footer stays 40 pixels high. WPF events only edit the detached state;
/// caller applies its returned patch through the original XML session. Cancel/owner closure returns null.</remarks>
internal sealed class SearchTextWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    internal SearchTextWindow(SearchEditorOption option)
    {
        var draft = new SearchTextEditorState(option);
        int width = draft.IsFreeText ? 306 : 250, height = draft.IsFreeText ? 183 : 119;
        Title = SearchSourceCatalog.Find(option.Name)!.Caption; SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Text.Window");
        var panel = new Canvas { Width = width, Height = height, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int w, int h, string id)
        { control.Width = w; control.Height = h; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        var input = new TextBox { Text = draft.Value, MaxLength = 110000 };
        Put(input, draft.IsFreeText ? 16 : 8, draft.IsFreeText ? 64 : 16, draft.IsFreeText ? 264 : 224, 20, "Found.Text.Value");
        AutomationProperties.SetName(input, draft.IsFreeText ? "Строка поиска документа" : Title);
        if (draft.IsFreeText)
        {
            Put(DialogCaptions.Static(new TextBlock { Text = "Поиск документа по типу, номеру и дате. Слова с буквами описывают тип, цифры — часть номера. Даты: дд.ММ.гггг или гггг-ММ-дд.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty),
                8, 8, 288, 56, "Found.Text.Help");
            Put(DialogCaptions.Static(new TextBlock { Text = "Например, договор № 5534/2 от 22.02.2026 можно искать строкой: дог 553 22.02.2026", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty),
                8, 96, 296, 40, "Found.Text.Example");
        }
        else
        {
            var prefix = DialogCaptions.Static(new RadioButton { Content = "начинается с", GroupName = "Position", IsChecked = draft.Position == DocumentTextPosition.Prefix }, ContentControl.ContentProperty);
            var contains = DialogCaptions.Static(new RadioButton { Content = "содержит", GroupName = "Position", IsChecked = draft.Position == DocumentTextPosition.Contains }, ContentControl.ContentProperty);
            Put(prefix, 24, 48, 100, 24, "Found.Text.Prefix"); Put(contains, 128, 48, 100, 24, "Found.Text.Contains");
            prefix.Checked += (_, _) => draft.Position = DocumentTextPosition.Prefix;
            contains.Checked += (_, _) => draft.Position = DocumentTextPosition.Contains;
        }
        var error = new TextBlock { Foreground = InterfaceBrushes.Firebrick, FontSize = 9, TextWrapping = TextWrapping.Wrap };
        Put(error, 4, height - 38, width - 172, 36, "Found.Text.Error");
        var ok = new Button { Content = "OK", IsDefault = true }; Put(ok, width - 160, height - 32, 75, 23, "Found.Text.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, width - 80, height - 32, 75, 23, "Found.Text.Cancel");
        ok.Click += (_, _) =>
        {
            try { draft.Value = input.Text; result = draft.Attributes(); Close(); }
            catch (ArgumentException problem) { error.Text = problem.Message; error.ToolTip = problem.Message; }
        };
        cancel.Click += (_, _) => Close(); Closed += (_, _) => completion.TrySetResult(result);
        Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
    }
    /// <summary>Возвращается только после фактического закрытия; родительский сеанс редактора остаётся у вызывающей стороны.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
