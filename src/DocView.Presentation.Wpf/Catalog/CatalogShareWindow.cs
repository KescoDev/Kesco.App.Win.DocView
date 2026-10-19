using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное подтверждение зафиксированной выдачи доступа к папке каталога, соответствующее прежнему запросу CatalogNode.</summary>
/// <remarks>Modeless lifetime; the controller invalidates confirmation on navigation/edit. One explicit write is awaited,
/// closing during it cancels/drains through the main owner rather than retrying an uncertain grant.</remarks>
internal sealed class CatalogShareWindow : Window
{
    private readonly CatalogViewModel controller;
    private readonly Button apply, cancel;
    private readonly TextBlock status;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool writing, closing;
    internal CatalogShareWindow(CatalogViewModel controller, string folder, int recipient)
    {
        this.controller = controller; Title = "Передача архивной папки"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 430; Height = 200; ResizeMode = ResizeMode.NoResize;
        LegacyParityVisuals.Dialog(this);
        SizeToContent = SizeToContent.Height; MinHeight = 150; MaxHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "Catalog.Share.Window");
        var panel = new DockPanel { Margin = new Thickness(12) }; Content = panel;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        apply = DialogCaptions.Static(new Button { Content = "Да", IsDefault = true, MinWidth = 75, Height = 23, Margin = new Thickness(4) }, ContentControl.ContentProperty); cancel = DialogCaptions.Static(new Button { Content = "Нет", IsCancel = true, MinWidth = 75, Height = 23, Margin = new Thickness(4) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(apply, "Catalog.Share.Confirm"); AutomationProperties.SetAutomationId(cancel, "Catalog.Share.Cancel"); buttons.Children.Add(apply); buttons.Children.Add(cancel);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"Предоставить сотруднику {recipient} доступ к текущим документам папки «{folder}»?\nЗащищённые документы исключаются." }; panel.Children.Add(CompletedDialogVisuals.Prompt(status));
        DialogCaptions.Format(status, "Предоставить сотруднику {0} доступ к текущим документам папки «{1}»?\nЗащищённые документы исключаются.", recipient, folder);
        cancel.Click += (_, _) => { controller.CancelShare(); Close(); };
        apply.Click += async (_, _) =>
        { if (writing || !controller.CanConfirmShare) return; writing = true; Update(); try { await controller.ConfirmShareAsync(); status.Text = controller.Status; } finally { writing = false; Close(); } };
        controller.PropertyChanged += Changed; Closed += (_, _) => { controller.CancelShare(); controller.PropertyChanged -= Changed; completion.TrySetResult(); }; Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update() { apply.IsEnabled = !writing && controller.CanConfirmShare; cancel.IsEnabled = !writing; }
    /// <summary>Завершается только после фактического закрытия и наблюдаемого результата принятого изменения.</summary>
    internal Task CompleteAsync() { Show(); return completion.Task; }
    /// <summary>Закрытие основного окна ожидает закрытия диалога после получения наблюдаемого результата принятой записи.</summary>
    internal async Task CloseOwnedAsync() { Close(); await completion.Task; }
    /// <summary>Закрытие не оставляет принятое изменение бесхозным; контроллер сообщает итоговую квитанцию либо неопределённость.</summary>
    protected override void OnClosing(CancelEventArgs args)
    { base.OnClosing(args); if (writing) { args.Cancel = true; if (!closing) { closing = true; controller.Cancel(); } } }
}
