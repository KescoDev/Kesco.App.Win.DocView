using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Отложенные программные поля критериев; проверка, исходный XML и постоянные правила принадлежат переносимому контроллеру.</summary>
internal sealed partial class FoundSearchWindow
{
    private ListBox? criterionRows;
    private ComboBox? criterionType;
    private StackPanel? criterionFields;
    private TextBlock? criterionStatus;
    private Button? applyCriterion, removeCriterion;
    private SearchEditorDocument? renderedDocument;
    private SearchEditorOption? editingOption;
    private bool selectingCriterion;
    private readonly Dictionary<string, Func<string>> fieldReaders = [];
    /// <summary>Создаёт только ограниченный список параметров и выбор типа; поля выбранного элемента создаются по запросу.</summary>
    private void EnsureCriteriaEditor()
    {
        if (criterionRows is not null) return;
        var panel = new Grid { Margin = new Thickness(4), Height = 270 };
        panel.ColumnDefinitions.Add(new() { Width = new GridLength(2, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star) });
        var listSection = new DockPanel { Margin = new Thickness(0, 0, 8, 0) }; panel.Children.Add(listSection);
        var actions = new WrapPanel(); DockPanel.SetDock(actions, Dock.Bottom); listSection.Children.Add(actions);
        actions.Children.Add(Button("Новое условие", "NewCriterion", () =>
        {
            selectingCriterion = true; criterionRows!.SelectedItem = null; selectingCriterion = false; editingOption = null;
            criterionType!.SelectedItem ??= SearchCriterionCatalog.All[0]; BuildCriterionFields(); return Task.CompletedTask;
        }));
        removeCriterion = Button("Удалить условие", "RemoveCriterion", () => editingOption is { } option
            ? controller.RemoveCriterionAsync(option.Index) : Task.CompletedTask); actions.Children.Add(removeCriterion);
        actions.Children.Add(Button("Очистить", "ClearCriteria", controller.ClearCriteriaAsync));
        actions.Children.Add(Button("Загрузить условия", "LoadCriteria", () => controller.LoadCriteriaAsync(draftXml)));
        criterionRows = new ListBox { DisplayMemberPath = nameof(CriterionRow.Caption) };
        ScrollViewer.SetCanContentScroll(criterionRows, true); VirtualizingPanel.SetIsVirtualizing(criterionRows, true);
        VirtualizingPanel.SetVirtualizationMode(criterionRows, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(criterionRows, new VirtualizationCacheLength(0));
        AutomationProperties.SetAutomationId(criterionRows, "Found.CriteriaRows"); listSection.Children.Add(criterionRows);
        var rowStyle = new Style(typeof(ListBoxItem));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding("Option.Index") { StringFormat = "Found.Criterion.{0}" }));
        criterionRows.ItemContainerStyle = rowStyle;
        var detail = new DockPanel(); Grid.SetColumn(detail, 1); panel.Children.Add(detail);
        criterionType = new ComboBox { ItemsSource = SearchCriterionCatalog.All, DisplayMemberPath = nameof(SearchCriterionDescriptor.DisplayCaption), MaxDropDownHeight = 350 };
        AutomationProperties.SetAutomationId(criterionType, "Found.CriterionType"); DockPanel.SetDock(criterionType, Dock.Top); detail.Children.Add(criterionType);
        var typeStyle = new Style(typeof(ComboBoxItem));
        typeStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(SearchCriterionDescriptor.Name)) { StringFormat = "Found.CriterionType.{0}" }));
        criterionType.ItemContainerStyle = typeStyle;
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); detail.Children.Add(footer);
        applyCriterion = Button("Применить условие", "ApplyCriterion", async () =>
        {
            if (criterionType.SelectedItem is not SearchCriterionDescriptor descriptor) return;
            var attributes = fieldReaders.ToDictionary(x => x.Key, x => x.Value());
            await controller.ApplyCriterionAsync(editingOption?.Index, descriptor.Name, attributes);
        }); footer.Children.Add(applyCriterion);
        criterionStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetAutomationId(criterionStatus, "Found.CriteriaStatus"); footer.Children.Add(criterionStatus);
        criterionFields = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        detail.Children.Add(new ScrollViewer { Content = criterionFields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        criterionRows.SelectionChanged += (_, _) =>
        {
            if (selectingCriterion) return;
            editingOption = (criterionRows.SelectedItem as CriterionRow)?.Option;
            selectingCriterion = true;
            criterionType.SelectedItem = editingOption is null ? null : SearchCriterionCatalog.Find(editingOption.Name);
            selectingCriterion = false; BuildCriterionFields();
        };
        criterionType.SelectionChanged += (_, _) =>
        {
            if (selectingCriterion) return;
            selectingCriterion = true; criterionRows.SelectedItem = null; selectingCriterion = false;
            editingOption = null; BuildCriterionFields();
        };
        criteriaTab.Content = panel; UpdateCriteriaState();
    }
    /// <summary>Создаёт выбранные поля, сохраняя неизвестные прежние значения выбора и признаков до явного изменения пользователем.</summary>
    private void BuildCriterionFields()
    {
        criterionFields!.Children.Clear(); fieldReaders.Clear();
        if (criterionType!.SelectedItem is not SearchCriterionDescriptor descriptor)
        {
            criterionFields.Children.Add(new TextBlock { Text = editingOption is null ? "Выберите тип нового условия." : "Условие неизвестно редактору. Оно сохранено; удалить его можно явно.", TextWrapping = TextWrapping.Wrap });
            UpdateCriteriaState(); return;
        }
        foreach (var field in descriptor.Fields)
        {
            string value = editingOption is null ? field.CurrentOperator ? controller.EditorOperatorId?.ToString(CultureInfo.InvariantCulture) ?? "" : field.Default
                : editingOption.Attributes.GetValueOrDefault(field.Attribute) ?? field.LegacyDefault ?? field.Default;
            string id = "Found.CriterionField." + field.Attribute;
            if (field.Flag)
            {
                bool originallyChecked = value.Length != 0;
                var check = new CheckBox { Content = field.Caption, IsChecked = originallyChecked, Margin = new Thickness(0, 3, 0, 3) };
                AutomationProperties.SetAutomationId(check, id); criterionFields.Children.Add(check);
                fieldReaders[field.Attribute] = () => check.IsChecked == true ? originallyChecked ? value : "true" : "";
            }
            else
            {
                criterionFields.Children.Add(new TextBlock { Text = field.Caption, TextWrapping = TextWrapping.Wrap });
                if (field.Choices is { } choices)
                {
                    var actualChoices = choices.ToList();
                    if (actualChoices.All(x => x.Value != value)) actualChoices.Add(new(value, "Сохранённое значение: " + value[..Math.Min(80, value.Length)]));
                    var combo = new ComboBox { ItemsSource = actualChoices, DisplayMemberPath = nameof(SearchEditorChoice.Caption), SelectedItem = actualChoices.First(x => x.Value == value), Margin = new Thickness(0, 2, 0, 6) };
                    AutomationProperties.SetAutomationId(combo, id); criterionFields.Children.Add(combo);
                    fieldReaders[field.Attribute] = () => (combo.SelectedItem as SearchEditorChoice)?.Value ?? value;
                }
                else
                {
                    var text = new TextBox { Text = value, MaxLength = 110000, Margin = new Thickness(0, 2, 0, 6) };
                    AutomationProperties.SetAutomationId(text, id); criterionFields.Children.Add(text);
                    fieldReaders[field.Attribute] = () => text.Text;
                    if (lookupFactory is not null && SearchLookupCatalog.Find(descriptor.Name, field.Attribute) is { } lookup)
                    {
                        var pick = Button("Выбрать из справочника…", "Pick." + field.Attribute, async () =>
                        {
                            // Форма выбора меняет отдельный черновик; отмена сохраняет исходное поле и критерий нетронутыми.
                            var chosen = await LookupWindow.PickAsync(this, lookupFactory(lookup.Kind, text.Text, lookup.Format, lookup.Multiple));
                            if (!closing && chosen is not null) text.Text = chosen;
                        });
                        criterionFields.Children.Add(pick);
                    }
                }
            }
        }
        criterionFields.IsEnabled = editingOption?.Fixed != true; UpdateCriteriaState();
    }
    /// <summary>Однократно выдаёт новый неизменный список параметров; уведомления статуса и занятости не перестраивают скрытые поля и не стирают выбор.</summary>
    private void UpdateCriteriaState()
    {
        if (criterionRows is null) return;
        if (!ReferenceEquals(renderedDocument, controller.CriteriaDocument))
        {
            renderedDocument = controller.CriteriaDocument;
            selectingCriterion = true;
            criterionRows.ItemsSource = renderedDocument?.Options.Select(x => new CriterionRow(x,
                (x.Fixed ? "🔒 " : "") + (SearchCriterionCatalog.Find(x.Name)?.DisplayCaption ?? x.Name))).ToArray();
            criterionType!.SelectedItem = null;
            fieldReaders.Clear(); criterionFields!.Children.Clear();
            criterionFields.Children.Add(new TextBlock { Text = "Выберите условие из списка или тип нового условия.", TextWrapping = TextWrapping.Wrap });
            selectingCriterion = false; editingOption = null;
            if (renderedDocument is not null) SetDraftXml(renderedDocument.Xml);
        }
        criterionStatus!.Text = controller.CriteriaStatus;
        criterionRows.IsEnabled = criterionType!.IsEnabled = !controller.IsBusy;
        criterionFields!.IsEnabled = !controller.IsBusy && editingOption?.Fixed != true;
        applyCriterion!.IsEnabled = !controller.IsBusy && renderedDocument is not null && editingOption?.Fixed != true && criterionType.SelectedItem is SearchCriterionDescriptor;
        removeCriterion!.IsEnabled = !controller.IsBusy && editingOption is { Fixed: false };
    }
    /// <summary>Название параметра контроллера только для отображения; значения XML не попадают в рабочий журнал.</summary>
    private sealed record CriterionRow(SearchEditorOption Option, string Caption);
}
