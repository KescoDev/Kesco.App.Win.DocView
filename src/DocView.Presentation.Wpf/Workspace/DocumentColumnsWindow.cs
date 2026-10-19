using System.Windows;
using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Замена исходного SettingsColumnsDialog: отделённый редактор видимости, ширины и порядка с применением, отменой и сбросом.</summary>
/// <remarks>Main owns this modeless child. No storage, SQL or business logic in its visual tree; acceptance is
/// validated by the portable controller and awaited by Main. Closing/cancel performs no writes.</remarks>
internal sealed class DocumentColumnsWindow : Window
{
    private readonly DocumentColumnsViewModel model;
    internal void ApplyUiLanguage(string code) => model.SetLanguage(code);
    private bool saving;
    private Task? acceptance;
    /// <summary>Создаёт постоянные ограниченные строки настроек; обработчик владеет сохранением профиля и необязательным обновлением списка.</summary>
    internal DocumentColumnsWindow(DocumentColumnsViewModel model, Func<DocumentListProfile, Task> accepted)
    {
        this.model = model;
        var draftCulture = DesktopLanguagePresentation.Culture(Dispatcher);
        LegacyParityVisuals.Dialog(this);
        Title = "Настройка колонок"; Width = 510; Height = 390; MinWidth = 430; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Columns.Window");
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new Thickness(8) }; var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var error = new TextBlock { Foreground = InterfaceBrushes.DarkRed, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(error, "Columns.Error"); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        DockPanel.SetDock(error, Dock.Bottom); root.Children.Add(error);
        var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Single, ItemsSource = model.Columns };
        AutomationProperties.SetAutomationId(grid, "Columns.List");
        grid.Columns.Add(DialogCaptions.Static(new DataGridCheckBoxColumn { Header = "Показать", Binding = new Binding(nameof(DocumentColumnDraft.Visible)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 75 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Колонка", Binding = new Binding(nameof(DocumentColumnDraft.Caption)), IsReadOnly = true, Width = new(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Ширина", Binding = new Binding(nameof(DocumentColumnDraft.Width)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, ConverterCulture = draftCulture }, Width = 90 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        var rows = new Style(typeof(DataGridRow)); rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentColumnDraft.Field)) { StringFormat = "Columns.Row.{0}" })); grid.RowStyle = rows;
        foreach (var column in grid.Columns) DesktopLanguagePresentation.Mark(column, DataGridColumn.HeaderProperty);
        void Button(string text, string id, Action action)
        {
            var button = new Button { Content = text, IsCancel = id == "Columns.Cancel", Margin = new(3), Padding = new(8, 3, 8, 3) };
            AutomationProperties.SetAutomationId(button, id);
            var caption = text switch { "↑" => "Переместить столбец вверх", "↓" => "Переместить столбец вниз", _ => text };
            AutomationProperties.SetName(button, caption);
            if (id is "Columns.Up" or "Columns.Down") CommandIcons.Toolbar(button, id, caption);
            else DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            DesktopLanguagePresentation.Mark(button, AutomationProperties.NameProperty);
            button.Click += (_, _) => action(); footer.Children.Add(button);
        }
        Button("↑", "Columns.Up", () => { if (grid.SelectedItem is DocumentColumnDraft row) model.Move(row, -1); });
        Button("↓", "Columns.Down", () => { if (grid.SelectedItem is DocumentColumnDraft row) model.Move(row, 1); });
        Button("По умолчанию", "Columns.Reset", model.Reset);
        var apply = new Button { Content = "OK", IsDefault = true, Margin = new(3), Padding = new(12, 3, 12, 3) }; AutomationProperties.SetAutomationId(apply, "Columns.Apply"); footer.Children.Add(apply);
        apply.Click += async (_, _) =>
        {
            if (saving) return;
            if (!grid.CommitEdit(DataGridEditingUnit.Cell, true) || !grid.CommitEdit(DataGridEditingUnit.Row, true))
            { DesktopLanguagePresentation.SetStatic(error, TextBlock.TextProperty,"Исправьте значения ширины."); return; }
            if (System.Windows.Controls.Validation.GetHasError(grid)) { DesktopLanguagePresentation.SetStatic(error, TextBlock.TextProperty,"Исправьте значения ширины."); return; }
            DocumentListProfile profile;
            try { profile = model.Accept(); } catch (Exception failure) when (failure is InvalidDataException or ArgumentException) { DesktopLanguagePresentation.SetStatic(error, TextBlock.TextProperty,"Оставьте хотя бы одну колонку; ширина должна быть от 35 до 2000."); return; }
            saving = true; IsEnabled = false;
            try { acceptance = accepted(profile); await acceptance; saving = false; Close(); }
            catch { DesktopLanguagePresentation.SetStatic(error, TextBlock.TextProperty,"Не удалось применить настройки."); }
            finally { saving = false; IsEnabled = true; }
        };
        Button("Отмена", "Columns.Cancel", Close); root.Children.Add(grid); Content = root;
        Loaded += (_, _) =>
        {
            if (Owner is MainWindow { LocalProfileWritesEnabled: false })
            {
                var notice = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 5) };
                AutomationProperties.SetAutomationId(notice, "Columns.PersistenceNotice");
                DesktopLanguagePresentation.SetStatic(notice, TextBlock.TextProperty, "Профиль не удалось прочитать. Изменения действуют до закрытия окна.");
                DockPanel.SetDock(notice, Dock.Top); root.Children.Insert(0, notice);
            }
        };
        Closed += (_, _) => Owner?.Activate();
        Closing += (_, e) => { if (saving) e.Cancel = true; };
    }
    /// <summary>Завершение владельца наблюдает обработчик профиля до закрытия собственного окна.</summary>
    internal async Task CloseOwnedAsync() { IsEnabled = false; if (acceptance is not null) await acceptance; saving = false; Close(); }
}
