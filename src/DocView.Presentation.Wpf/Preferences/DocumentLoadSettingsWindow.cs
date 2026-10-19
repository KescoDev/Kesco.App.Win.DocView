using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные компоновка сообщений основного и отдельного окна и черновик загрузки; только явный OK подтверждает собственный снимок.</summary>
internal sealed class DocumentLoadSettingsWindow : Window
{
    internal DocumentLoadSettingsWindow(WorkspaceLayoutPreference value, bool canPersist, Action<DocumentLoadSettingsDraft> confirm)
    {
        var draft = new DocumentLoadSettingsDraft(value);
        LegacyParityVisuals.Dialog(this); Title = "Загрузка документов"; Width = 570; Height = 470; MinWidth = 500; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Load.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new(10) }; Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        Button Action(string caption, string id)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 80, Margin = new(3) });
            AutomationProperties.SetAutomationId(button, "Settings.Load." + id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            footer.Children.Add(button); return button;
        }
        var defaults = Action("По умолчанию", "Defaults"); var apply = Action("OK", "Apply"); apply.IsDefault = true;
        var cancel = Action("Отмена", "Cancel"); cancel.IsCancel = true; cancel.Click += (_, _) => Close();
        var body = new StackPanel(); root.Children.Add(body);
        ComboBox Placement(string id, string caption, params string[] choices)
        {
            var combo = new ComboBox { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(combo, "Settings.Load." + id); AutomationProperties.SetName(combo, caption);
            DesktopLanguagePresentation.Mark(combo, AutomationProperties.NameProperty);
            var label = new Label { Content = caption, Target = combo }; DesktopLanguagePresentation.Mark(label, ContentControl.ContentProperty);
            body.Children.Add(label);
            foreach (string choice in choices)
            { var item = new ComboBoxItem { Content = choice }; DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty); combo.Items.Add(item); }
            body.Children.Add(combo); return combo;
        }
        CheckBox Check(string id, string caption)
        {
            var check = new CheckBox { Content = caption, Margin = new(0, 10, 0, 0) };
            AutomationProperties.SetAutomationId(check, "Settings.Load." + id); DesktopLanguagePresentation.Mark(check, ContentControl.ContentProperty);
            body.Children.Add(check); return check;
        }
        var main = Placement("MainPlacement", "Сообщения в главном окне", "Под каталогом", "Слева от документа", "Под документом");
        var child = Placement("ChildPlacement", "Сообщения в новом окне", "Сообщения скрыты", "Слева от документа", "Под документом");
        var first = Check("MessagesFirst", "Сначала загружать сообщения");
        var web = Check("Web", "Предпочитать электронную форму при выборе документа");
        var notes = Check("Notes", "Показывать панель заметок TIFF");
        var personMessage = Check("PersonMessage", "Персональные сообщения для одного документа");
        var barcode = Check("Barcode", "Принимать штрихкод в главном окне");
        if (!canPersist)
        {
            var warning = DialogCaptions.Static(new TextBlock { Text = "Профиль не удалось прочитать. Изменения действуют до закрытия окна.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) }, TextBlock.TextProperty);
            DesktopLanguagePresentation.Mark(warning, TextBlock.TextProperty); body.Children.Add(warning);
        }
        void ShowDraft()
        {
            main.SelectedIndex = draft.MainPlacement; child.SelectedIndex = draft.ChildPlacement;
            first.IsChecked = draft.MessagesFirst; web.IsChecked = draft.Web; notes.IsChecked = draft.Notes; personMessage.IsChecked = draft.PersonMessage; barcode.IsChecked = draft.CatchBarcode;
        }
        defaults.Click += (_, _) => { draft.Defaults(); ShowDraft(); };
        apply.Click += (_, _) =>
        {
            if (main.SelectedIndex is < 0 or > 2 || child.SelectedIndex is < 0 or > 2) return;
            draft.MainPlacement = main.SelectedIndex; draft.ChildPlacement = child.SelectedIndex;
            draft.MessagesFirst = first.IsChecked == true; draft.Web = web.IsChecked == true; draft.Notes = notes.IsChecked == true; draft.PersonMessage = personMessage.IsChecked == true;
            draft.CatchBarcode = barcode.IsChecked == true;
            confirm(draft); Close();
        };
        ShowDraft(); Loaded += (_, _) => main.Focus(); Closed += (_, _) => Owner?.Activate();
    }
}
