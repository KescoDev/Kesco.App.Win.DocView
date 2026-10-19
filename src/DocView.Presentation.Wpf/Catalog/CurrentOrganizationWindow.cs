using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный выбор архива: один раскрывающийся список, OK и Cancel из контекстного меню архивного корня.</summary>
/// <remarks>Legacy PropertesCurrentPersonDialog uses a 178×72 client area. This View retains that composition,
/// loads only one bounded directory page, and exposes page continuations inside the popup. No first-row
/// default selection. Owns/drains its detached lookup controller before actual close; owner writes only after OK.</remarks>
internal sealed class CurrentOrganizationWindow : Window
{
    private sealed record Choice(int Id, string Caption, LookupEntry? Entry);
    private readonly LookupViewModel controller;
    private readonly ComboBox organizations;
    private readonly Button apply;
    private readonly TaskCompletionSource<int?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int? result;
    private bool changing, closing, allowClose;
    internal CurrentOrganizationWindow(LookupViewModel controller)
    {
        this.controller = controller; Title = "Выбор архива"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontSize = 11;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "Catalog.Organization.Window"); var canvas = new Canvas { Width = 178, Height = 72 }; Content = canvas;
        organizations = new ComboBox { Width = 160, Height = 21, MaxDropDownHeight = 200, DisplayMemberPath = nameof(Choice.Caption) };
        DialogCaptions.Name(organizations, "Архив");
        // Автоматизация интерфейса должна объявлять видимое имя архива, а не внутреннее представление записи Choice.
        var choiceStyle = new Style(typeof(ComboBoxItem)); choiceStyle.Setters.Add(new Setter(MaxWidthProperty, 320d));
        choiceStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(Choice.Caption))));
        choiceStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(Choice.Id)) { StringFormat = "Catalog.Organization.Item.{0}" }));
        CompletedDialogVisuals.FullCaption(choiceStyle, nameof(Choice.Caption)); organizations.ItemContainerStyle = choiceStyle;
        Canvas.SetLeft(organizations, 8); Canvas.SetTop(organizations, 8); AutomationProperties.SetAutomationId(organizations, "Catalog.Organization.Choices"); canvas.Children.Add(organizations);
        VirtualizingPanel.SetIsVirtualizing(organizations, true); VirtualizingPanel.SetVirtualizationMode(organizations, VirtualizationMode.Recycling);
        apply = new Button { Content = "OK", Width = 56, Height = 23, IsDefault = true }; Canvas.SetLeft(apply, 46); Canvas.SetTop(apply, 37); AutomationProperties.SetAutomationId(apply, "Catalog.Organization.Apply"); canvas.Children.Add(apply);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", Width = 56, Height = 23, IsCancel = true }, ContentControl.ContentProperty); Canvas.SetLeft(cancel, 112); Canvas.SetTop(cancel, 37); AutomationProperties.SetAutomationId(cancel, "Catalog.Organization.Cancel"); canvas.Children.Add(cancel);
        cancel.Click += (_, _) => Close(); apply.Click += (_, _) => { if (controller.Selected.SingleOrDefault()?.Id is { } id) { result = id; Close(); } };
        organizations.SelectionChanged += async (_, _) =>
        {
            if (changing || closing || controller.IsBusy || organizations.SelectedItem is not Choice choice) return;
            if (choice.Entry is { } entry) controller.Add(entry); else if (choice.Id < 0) await controller.PageAsync(choice.Id == -1 ? -1 : 1);
        };
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.SearchAsync(""); Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        changing = true;
        try
        {
            var choices = controller.Items.Select(x => new Choice(x.Id, x.Caption, x)).ToList();
            if (controller.Offset > 0) choices.Insert(0, new(-1, "◀ Предыдущие организации", null));
            if (controller.HasMore) choices.Add(new(-2, "Следующие организации ▶", null));
            var selected = controller.Selected.SingleOrDefault();
            if (selected?.Id is { } id && !choices.Any(x => x.Id == id)) choices.Insert(0, new(id, selected.Caption, null));
            organizations.ItemsSource = choices; organizations.SelectedItem = selected?.Id is { } selectedId ? choices.FirstOrDefault(x => x.Id == selectedId) : null;
            organizations.IsEnabled = !closing && !controller.IsBusy; organizations.ToolTip = controller.Status;
            apply.IsEnabled = !closing && !controller.IsBusy && controller.Selected.SingleOrDefault()?.Id is >= 0;
        }
        finally { changing = false; }
    }
    /// <summary>Показывает собственный выбор; завершение следует после окончания контроллера и фактического события Closed.</summary>
    internal Task<int?> PickAsync() { Closed += (_, _) => completion.TrySetResult(result); Show(); return completion.Task; }
    /// <summary>Вызывается главным владельцем; ожидает отмену и завершение поиска и фактическое событие Closed.</summary>
    internal async Task CloseOwnedAsync() { Close(); await completion.Task; }
    /// <summary>Отмена и завершение исключают бесхозные задачи поиска и не записывают настройки при отказе от диалога.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
