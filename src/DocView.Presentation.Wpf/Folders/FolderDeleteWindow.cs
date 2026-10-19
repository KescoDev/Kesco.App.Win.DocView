using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивное немодальное подтверждение удаления поддерева с прежними «Да/Нет/Отмена» и «Нет» по умолчанию.</summary>
/// <remarks>FolderViewModel owns the target and operation. This view renders state and awaits commands; close cancels/drains the write.</remarks>
internal sealed class FolderDeleteWindow : Window
{
    private readonly FolderDeleteViewModel controller;
    private readonly Button confirm;
    private readonly TextBlock status;
    private bool closing, allowClose;

    internal FolderDeleteWindow(FolderDeleteViewModel controller)
    {
        this.controller = controller;
        Title = "Удалить папку";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 530; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "FolderDelete.Window");
        var layout = new StackPanel { Margin = new Thickness(16) };
        var message = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text =
            $"Вы действительно хотите удалить папку «{controller.Name}» со всеми подпапками?\n\nПри этом будет завершена работа со всеми документами в этих папках. Документы и файлы архива сохранятся."
        };
        DialogCaptions.Format(message, "Вы действительно хотите удалить папку «{0}» со всеми подпапками?\n\nПри этом будет завершена работа со всеми документами в этих папках. Документы и файлы архива сохранятся.", controller.Name);
        AutomationProperties.SetAutomationId(message, "FolderDelete.Message"); layout.Children.Add(CompletedDialogVisuals.Prompt(message));
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = InterfaceBrushes.DarkRed, Margin = new Thickness(0, 12, 0, 12) };
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "FolderDelete.Status"); layout.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Button Button(string caption, string id)
        {
            var button = new Button { Content = caption, Width = 75, Height = 23, Margin = new Thickness(5, 0, 0, 0) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty);
            AutomationProperties.SetAutomationId(button, id); buttons.Children.Add(button); return button;
        }
        confirm = Button("Да", "FolderDelete.Confirm");
        confirm.Click += async (_, _) => { await controller.ConfirmAsync(); if (!closing && controller.IsComplete) Close(); };
        var decline = Button("Нет", "FolderDelete.Decline"); decline.IsDefault = true; decline.Click += (_, _) => Close();
        var cancel = Button("Отмена", "FolderDelete.Cancel"); cancel.IsCancel = true; cancel.Click += (_, _) => Close();
        layout.Children.Add(buttons); Content = layout;
        controller.PropertyChanged += Changed; Loaded += (_, _) => decline.Focus();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        confirm.IsEnabled = !closing && !controller.IsBusy && !controller.RequiresRefresh && !controller.IsComplete;
        status.Text = controller.IsBusy ? "Удаление…" : controller.Error;
    }
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
