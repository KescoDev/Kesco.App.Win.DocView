using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Прежние флажки применения для зафиксированного набора страниц и конфигурации вывода.</summary>
/// <remarks>Owns the detached mask model and actual closure signal; OK returns a captured intent without
/// executing it. The surface observes this modeless child under a finite deadline and owns command dispatch.</remarks>
internal sealed class EditorOutputOptionsWindow : Window
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal EditorOutputOptionsIntent? Result { get; private set; }
    internal EditorOutputOptionsWindow(EditorOutputOptionsDialogViewModel model)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Применить параметры";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 360; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; DataContext = model;
        AutomationProperties.SetAutomationId(this, "Editor.Apply.Window");
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = panel;
        Add("Цвет страницы", nameof(model.Color)); Add("Сохранение заметок", nameof(model.Annotations));
        Add("Сохранение штампов", nameof(model.Stamps)); Add("Формат документа", nameof(model.Format));
        if (model.CanChooseAllPages) Add("Ко всем страницам", nameof(model.ApplyToAll));
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); panel.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(buttons);
        var ok = LegacyParityVisuals.ActionButton(new Button { Content = "OK", MinWidth = 80, IsDefault = true, Margin = new Thickness(3), Padding = new Thickness(5) });
        ok.SetBinding(IsEnabledProperty, new Binding(nameof(model.CanConfirm))); AutomationProperties.SetAutomationId(ok, "Editor.Apply.OK");
        ok.Click += (_, _) => { if (model.TryAccept(out var intent)) { Result = intent; Close(); } }; buttons.Children.Add(ok);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", MinWidth = 80, Margin = new Thickness(3), Padding = new Thickness(5) });
        AutomationProperties.SetAutomationId(cancel, "Editor.Apply.Cancel"); cancel.Click += (_, _) => Close(); buttons.Children.Add(cancel);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => { model.Dispose(); completion.TrySetResult(); };
        void Add(string caption, string property)
        {
            var check = new CheckBox { Content = caption, Margin = new Thickness(0, 3, 0, 3) };
            DesktopLanguagePresentation.Mark(check, ContentControl.ContentProperty);
            check.SetBinding(CheckBox.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay });
            AutomationProperties.SetAutomationId(check, "Editor.Apply." + property); panel.Children.Add(check);
        }
    }
    /// <summary>Завершается после фактического закрытия, включая истечение срока и отмену через родительский адаптер.</summary>
    internal Task PickAsync() { Show(); return completion.Task; }
}
