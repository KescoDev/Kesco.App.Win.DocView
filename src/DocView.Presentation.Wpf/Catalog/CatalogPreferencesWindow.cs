using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Редактируемый прежний диалог настроек; даты документа и архива остаются раздельными.</summary>
internal enum CatalogPreferencesPage { Grouping, DocumentDate }

/// <summary>Отделённый редактор группировки и дат по исходной компоновке, открываемый прежним меню вида MainWindow.</summary>
/// <remarks>Mirrors SettingsGroupOrderDialog's two selectors and sublevel checkbox, or SettingsDateFiltersDialog's
/// radio layout. Returns an immutable draft only on OK; the owner executes and observes the settings write.
/// Modeless completion avoids modal synchronization. Closing/Escape never writes or replaces a missing value.</remarks>
internal sealed class CatalogPreferencesWindow : Window
{
    private readonly TaskCompletionSource<CatalogPreferences?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CatalogPreferences? result;
    internal CatalogPreferencesWindow(CatalogPreferences original, CatalogPreferencesPage page)
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Catalog.Preferences.Window");
        bool grouping = page == CatalogPreferencesPage.Grouping;
        Title = grouping ? "Порядок группировки" : "Фильтр документов";
        DesktopLanguagePresentation.Mark(this, Window.TitleProperty);
        LegacyParityVisuals.Dialog(this); SizeToContent = SizeToContent.WidthAndHeight;
        var canvas = new Canvas { Width = grouping ? 234 : 314, Height = grouping ? 175 : 187 }; Content = canvas;
        void At(FrameworkElement control, double x, double y, double width, double height, string id)
        { control.Width = width; control.Height = height; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); canvas.Children.Add(control); }
        var ok = new Button { Content = "OK", IsDefault = true }; var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty);
        At(ok, grouping ? 64 : 143, grouping ? 142 : 153, 75, 23, "Catalog.Preferences.Apply");
        At(cancel, grouping ? 149 : 228, grouping ? 142 : 153, 75, 23, "Catalog.Preferences.Cancel"); cancel.Click += (_, _) => Close();
        Func<CatalogPreferences> draft;
        if (grouping)
        {
            At(DialogCaptions.Static(new TextBlock { Text = "Первый уровень:" }, TextBlock.TextProperty), 8, 16, 120, 16, "Catalog.Grouping.FirstLabel");
            var first = DialogCaptions.StaticChoices(new ComboBox { ItemsSource = new[] { "Лицо", "Тип документа" } }); At(first, 8, 32, 216, 21, "Catalog.Grouping.First");
            DialogCaptions.Name(first, "Первый уровень группировки");
            At(DialogCaptions.Static(new TextBlock { Text = "Второй уровень:" }, TextBlock.TextProperty), 8, 64, 120, 16, "Catalog.Grouping.SecondLabel");
            var second = DialogCaptions.StaticChoices(new ComboBox()); At(second, 8, 80, 216, 21, "Catalog.Grouping.Second");
            DialogCaptions.Name(second, "Второй уровень группировки");
            var sublevels = DialogCaptions.Static(new CheckBox { Content = "Включать документы с подуровней", IsChecked = original.IncludeSublevels }, ContentControl.ContentProperty);
            At(sublevels, 8, 112, 216, 20, "Catalog.Grouping.Sublevels");
            first.SelectionChanged += (_, _) => { second.ItemsSource = new[] { "[Отсутствует]", first.SelectedIndex == 0 ? "Тип документа" : "Лицо" }; second.SelectedIndex = 0; };
            first.SelectedIndex = original.Order.StartsWith('L') ? 0 : original.Order.StartsWith('T') ? 1 : -1;
            if (first.SelectedIndex >= 0) second.SelectedIndex = original.Order.Length == 2 ? 1 : 0;
            draft = () => new(original.CurrentOrganizationId,
                first.SelectedIndex < 0 ? CatalogGrouping.None : first.SelectedIndex == 0 ? (second.SelectedIndex == 1 ? CatalogGrouping.PersonType : CatalogGrouping.Person)
                    : (second.SelectedIndex == 1 ? CatalogGrouping.TypePerson : CatalogGrouping.Type),
                sublevels.IsChecked == true, original.DocumentDateFilter, original.ArchiveDateFilter);
        }
        else
        {
            var box = DialogCaptions.Static(new GroupBox { Header = "Дата документа" }, System.Windows.Controls.HeaderedContentControl.HeaderProperty); At(box, 6, 12, 296, 128, "Catalog.Date.Group");
            var choices = new Canvas(); box.Content = choices;
            System.Windows.Input.KeyboardNavigation.SetDirectionalNavigation(choices, System.Windows.Input.KeyboardNavigationMode.Cycle);
            var radios = new Dictionary<int, RadioButton>();
            (int Code, string Text, double X, double Y)[] positions = [(0,"Все документы",96,8),(5,"Текущий год",8,32),(6,"С прошлого года",152,32),
                (1,"Текущий квартал",8,56),(2,"С прошлого квартала",152,56),(3,"Текущий месяц",8,80),(4,"С прошлого месяца",152,80)];
            foreach (var entry in positions)
            {
                var radio = new RadioButton { Content = entry.Text, GroupName = "DocumentDate", IsChecked = entry.Code == original.DocumentDateFilter };
                DesktopLanguagePresentation.Mark(radio, RadioButton.ContentProperty);
                Canvas.SetLeft(radio, entry.X); Canvas.SetTop(radio, entry.Y); AutomationProperties.SetAutomationId(radio, $"Catalog.Date.{entry.Code}"); choices.Children.Add(radio); radios.Add(entry.Code, radio);
            }
            draft = () => new(original.CurrentOrganizationId, original.Grouping, original.IncludeSublevels, radios.Single(x => x.Value.IsChecked == true).Key, original.ArchiveDateFilter);
        }
        ok.Click += (_, _) => { result = draft(); Close(); }; Closed += (_, _) => completion.TrySetResult(result);
    }
    /// <summary>Показывает собственный редактор и завершается после фактического закрытия; вызывающая сторона ожидает и явно применяет возвращённый черновик.</summary>
    internal Task<CatalogPreferences?> EditAsync() { Show(); return completion.Task; }
}
