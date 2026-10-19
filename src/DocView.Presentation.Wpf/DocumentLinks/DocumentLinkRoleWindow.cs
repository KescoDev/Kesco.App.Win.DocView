using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный LinkTypeDialog: два замороженных названия документов с выбором основания и результата между ними.</summary>
internal sealed class DocumentLinkRoleWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<CatalogLinkDirection?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CatalogLinkDirection? selected;
    internal DocumentLinkRoleWindow(DocumentPropertySnapshot root, DocumentPropertySnapshot target)
    {
        Title = "Роли документов в связи";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 500; MinWidth = 480; SizeToContent = SizeToContent.Height; MinHeight = 220; MaxHeight = 550;
        LegacyParityVisuals.Dialog(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "Links.Role.Window");
        var panel = new StackPanel { Margin = new Thickness(12) }; Content = panel;
        panel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Выберите правильный вариант:", Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty));
        panel.Children.Add(Card(root));
        var roles = new Grid { Margin = new Thickness(0, 8, 0, 8) }; panel.Children.Add(roles);
        roles.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        roles.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        void Role(string caption, string id, CatalogLinkDirection direction)
        {
            var button = new Button
            {
                Content = caption,
                Height = 28,
                Margin = new Thickness(4),
                Padding = new Thickness(9, 0, 9, 0),
                IsEnabled = root.DocumentId != target.DocumentId && DocumentLinkRules.CanChooseDirection(root, target, direction),
                ToolTip = "Основание не может быть датировано позже вытекающего документа."
            };
            // Исходная компоновка: «вытекает из» слева, «основание для» справа; порядок дочерних элементов и обхода Tab сохраняется.
            Grid.SetColumn(button, direction == CatalogLinkDirection.Bases ? 0 : 1);
            AutomationProperties.SetAutomationId(button, id); button.Click += (_, _) => { selected = direction; Close(); }; roles.Children.Add(button);
        }
        Role("является основанием для", "Links.Role.Results", CatalogLinkDirection.Results); Role("вытекает из", "Links.Role.Bases", CatalogLinkDirection.Bases);
        panel.Children.Add(Card(target)); var cancel = DialogCaptions.Static(new Button { Content = "Отмена", Width = 90, Height = 26, IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(cancel, "Links.Role.Cancel"); cancel.Click += (_, _) => Close(); panel.Children.Add(cancel);
        Closed += (_, _) => completion.TrySetResult(selected);
    }
    private static TextBox Card(DocumentPropertySnapshot snapshot) => DialogCaptions.Named(new TextBox
    { Text = $"{snapshot.DocumentId}: {snapshot.Values.Name} {snapshot.Values.Number} {snapshot.Values.Date:dd.MM.yyyy}\n{snapshot.Values.Description}", IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Документ:");
    /// <summary>Завершается только после фактического закрытия; закрытие без выбора возвращает null.</summary>
    internal Task<CatalogLinkDirection?> PickAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
