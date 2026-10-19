using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Один отделённый черновик отображения связей; только явный Apply подтверждает его через заимствованного локального владельца.</summary>
internal sealed class DocumentLinkSettingsWindow : Window
{
    private readonly DocumentLinkSettingsDraft draft;
    private readonly TextBox threshold;
    private readonly ComboBox sort, mode;
    private readonly TextBlock status;
    private readonly Button apply;
    private readonly bool canPersist;
    private bool updating;
    internal DocumentLinkSettingsWindow(DocumentLinkDisplayPreference value, bool canPersist, Action<DocumentLinkDisplayPreference> confirm)
    {
        this.canPersist = canPersist;
        draft = new(value, DesktopLanguagePresentation.Culture(Dispatcher));
        LegacyParityVisuals.Dialog(this); Title = "Отображение связей"; Width = 540; Height = 345;
        MinWidth = 460; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Links.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new(10) }; Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        Button Action(string caption, string id)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 80, Margin = new(3) });
            AutomationProperties.SetAutomationId(button, id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            footer.Children.Add(button); return button;
        }
        var defaults = Action("По умолчанию", "Settings.Links.Defaults");
        apply = Action("OK", "Settings.Links.Apply"); apply.IsDefault = true;
        var cancel = Action("Отмена", "Settings.Links.Cancel"); cancel.IsCancel = true; cancel.Click += (_, _) => Close();
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 6) };
        AutomationProperties.SetAutomationId(status, "Settings.Links.Status"); DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var body = new StackPanel(); root.Children.Add(body);
        void Label(string caption, Control target)
        {
            var label = new Label { Content = caption, Target = target }; body.Children.Add(label);
            DesktopLanguagePresentation.Mark(label, ContentControl.ContentProperty);
            AutomationProperties.SetName(target, caption); DesktopLanguagePresentation.Mark(target, AutomationProperties.NameProperty);
        }
        ComboBox Choices(string id, params string[] captions)
        {
            var combo = new ComboBox { MinWidth = 250, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(combo, id);
            foreach (string caption in captions)
            {
                var item = new ComboBoxItem { Content = caption }; DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty);
                combo.Items.Add(item);
            }
            return combo;
        }
        sort = Choices("Settings.Links.Sort", "По порядку связи", "По дате (по возрастанию)", "По дате (по убыванию)");
        Label("Порядок документов:", sort); body.Children.Add(sort);
        threshold = new TextBox { MinWidth = 110, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 12 };
        AutomationProperties.SetAutomationId(threshold, "Settings.Links.Threshold");
        Label("Группировать по типам при количестве:", threshold); body.Children.Add(threshold);
        mode = Choices("Settings.Links.Mode", "Сначала связанные с эл. формой", "По алфавиту"); mode.IsEnabled = false;
        Label("Порядок типов:", mode); body.Children.Add(mode);
        sort.SelectionChanged += (_, _) => { if (!updating) draft.Sort = sort.SelectedIndex; };
        threshold.TextChanged += (_, _) => { if (!updating) draft.Threshold = threshold.Text; };
        defaults.Click += (_, _) => draft.Defaults();
        apply.Click += (_, _) => { if (draft.TryBuild(out var confirmed)) { confirm(confirmed!); Close(); } };
        draft.PropertyChanged += Changed;
        Loaded += (_, _) => { Update(); threshold.Focus(); threshold.SelectAll(); };
        Closed += (_, _) => { draft.PropertyChanged -= Changed; Owner?.Activate(); };
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        updating = true;
        try { sort.SelectedIndex = draft.Sort; mode.SelectedIndex = draft.Mode; if (threshold.Text != draft.Threshold) threshold.Text = draft.Threshold; }
        finally { updating = false; }
        bool valid = draft.TryBuild(out _); apply.IsEnabled = valid;
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, !valid ? "Введите неотрицательное целое количество документов."
            : !canPersist ? "Профиль не удалось прочитать. Изменения действуют до закрытия окна." : "");
    }
}
