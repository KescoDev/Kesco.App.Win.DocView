using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственный исходный выбор SavePart: строка диапазона, строка нескольких страниц и OK/Cancel без изменения редактора.</summary>
/// <remarks>The stand desktop owns the modeless lifetime and finite interaction deadline. Numbers
/// resolve to the model's captured stable IDs. Escape/title close return no selection; no save runs here.</remarks>
internal sealed class DocumentSavePageSelectionWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal DocumentSaveSelection? Selection { get; private set; }

    internal DocumentSavePageSelectionWindow(DocumentSavePageSelectionViewModel model, EditingOutputFormat format)
    {
        DataContext = model; Title = "Сохранение части документа"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         LegacyParityVisuals.Dialog(this);
        Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Part.Window");
        var root = new StackPanel { Margin = new Thickness(12) }; Content = root;
        var range = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 8) };
        var numeric = DialogCaptions.Static(new RadioButton { Content = "Диапазон страниц:", GroupName = "Pages", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }, ContentControl.ContentProperty);
        var multiple = DialogCaptions.Static(new RadioButton { Content = "Произвольные страницы:", GroupName = "Pages", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(numeric, "Save.Part.Range"); AutomationProperties.SetAutomationId(multiple, "Save.Part.Multiple");
        var first = Entry(model.From, "From", 60); var last = Entry(model.To, "To", 60);
        range.Children.Add(numeric); range.Children.Add(DialogCaptions.Static(new TextBlock { Text = "с", VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty)); range.Children.Add(first);
        range.Children.Add(DialogCaptions.Static(new TextBlock { Text = "по", VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty)); range.Children.Add(last); root.Children.Add(range);
        var free = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) }; free.Children.Add(multiple);
        var text = Entry(model.MultipleText, "Pages", 235); free.Children.Add(text); root.Children.Add(free);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); AutomationProperties.SetAutomationId(status, "Save.Part.Status"); root.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "OK", IsDefault = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        accept.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanAccept))); AutomationProperties.SetAutomationId(accept, "Save.Part.Accept");
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        AutomationProperties.SetAutomationId(cancel, "Save.Part.Cancel");
        accept.Click += (_, _) => { if (model.CanAccept) { Selection = model.Capture(format); Close(); } };
        cancel.Click += (_, _) => Close(); actions.Children.Add(accept); actions.Children.Add(cancel); root.Children.Add(actions);
        numeric.Checked += (_, _) => { model.ChooseMultipleMode(false); first.IsEnabled = last.IsEnabled = true; text.IsEnabled = false; };
        multiple.Checked += (_, _) => { model.ChooseMultipleMode(true); first.IsEnabled = last.IsEnabled = false; text.IsEnabled = true; };
        first.TextChanged += (_, _) => model.SetRange(first.Text, last.Text); last.TextChanged += (_, _) => model.SetRange(first.Text, last.Text);
        text.TextChanged += (_, _) => model.SetMultipleText(text.Text);
        numeric.IsChecked = !model.MultipleMode; multiple.IsChecked = model.MultipleMode;
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
        static TextBox Entry(string value, string id, double width)
        {
            var result = new TextBox { Text = value, Width = width, MaxLength = DocumentSavePageSelectionViewModel.MaximumMultipleTextCharacters, Margin = new Thickness(6, 0, 6, 0) };
            AutomationProperties.SetAutomationId(result, "Save.Part." + id);
            DialogCaptions.Name(result, id switch { "From" => "Первая страница", "To" => "Последняя страница", _ => "Произвольные страницы:" });
            return result;
        }
    }
    /// <summary>Показывает выбор и завершается только после фактического Closed.</summary>
    internal Task ChooseAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { Dispatcher.VerifyAccess(); if (!closed.Task.IsCompleted) Close(); await closed.Task; }
}
