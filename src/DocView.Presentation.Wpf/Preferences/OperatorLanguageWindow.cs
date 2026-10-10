using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Detached language choice; native persistence belongs to the injected presentation owner.</summary>
/// <remarks>Owner awaits CloseOwnedAsync before disposing the shared model. Cancel/X never saves;
/// confirmed changes update owned captions without rebuilding document pages or thumbnails.</remarks>
internal sealed class OperatorLanguageWindow : Window
{
    private readonly OperatorLanguageViewModel model;
    private readonly ComboBox choice;
    private readonly TextBlock status;
    private readonly Button ok, cancel;
    private Task? saving;
    internal OperatorLanguageWindow(OperatorLanguageViewModel model)
    {
        this.model = model;
        LegacyParityVisuals.Dialog(this);
        Title = "Язык интерфейса"; Width = 390; Height = 200; MinWidth = 330; MinHeight = 190;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Language.Window");
        var root = new DockPanel { Margin = new(10) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        ok = new() { Content = "OK", IsDefault = true, MinWidth = 75, Margin = new(3) };
        cancel = new() { Content = "Отмена", IsCancel = true, MinWidth = 75, Margin = new(3) };
        LegacyParityVisuals.ActionButton(ok); LegacyParityVisuals.ActionButton(cancel);
        AutomationProperties.SetAutomationId(ok, "Settings.Language.Apply");
        AutomationProperties.SetAutomationId(cancel, "Settings.Language.Cancel");
        footer.Children.Add(ok); footer.Children.Add(cancel);
        status = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 5, 0, 5) };
        AutomationProperties.SetAutomationId(status, "Settings.Language.Status");
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var body = new StackPanel();
        choice = new() { ItemsSource = model.Options, DisplayMemberPath = "Caption", SelectedValuePath = "Code", SelectedValue = model.Current };
        AutomationProperties.SetAutomationId(choice, "Settings.Language.Choice");
        AutomationProperties.SetName(choice, "Язык интерфейса");
        var label = DialogCaptions.Static(new Label { Content = "Язык интерфейса", Target = choice, Padding = new(0, 0, 0, 5) }, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        DesktopLanguagePresentation.Mark(ok, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(label, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(choice, AutomationProperties.NameProperty);
        body.Children.Add(label); body.Children.Add(choice); root.Children.Add(body); Content = root;
        cancel.Click += (_, _) => Close();
        ok.Click += async (_, _) => { saving = SaveAsync(); await saving; };
        model.PropertyChanged += Changed;
        choice.SelectionChanged += (_, _) => Update();
        Loaded += (_, _) => { Update(); choice.Focus(); };
        Closing += (_, e) => { if (saving is { IsCompleted: false }) e.Cancel = true; };
        Closed += (_, _) => { model.PropertyChanged -= Changed; Owner?.Activate(); };
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        choice.IsEnabled = cancel.IsEnabled = !model.IsBusy;
        ok.IsEnabled = !model.IsBusy && !model.RequiresReload && choice.SelectedValue is string;
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, model.Issue switch
        {
            "Language.MappingUnavailable" => "Язык сотрудника недоступен. Проверьте привязку Windows-пользователя.",
            "Language.SaveOutcomeUnconfirmed" => "Сохранение не подтверждено. Закройте и откройте настройки для повторного чтения.",
            "Language.ReadFailed" => "Не удалось прочитать настройки языка.",
            _ => ""
        });
    }
    private async Task SaveAsync()
    {
        if (choice.SelectedValue is string code && await model.SaveAsync(code)) CloseAfterSave();
    }
    private void CloseAfterSave() { saving = null; Close(); }
    /// <summary>Observes the explicit write before owner shutdown; never abandons a dispatched operation.</summary>
    internal async Task CloseOwnedAsync() { IsEnabled = false; if (saving is not null) await saving; saving = null; Close(); }
}
