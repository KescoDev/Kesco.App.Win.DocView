using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное немодальное одобрение одной неизменной свежей проверки завершения; закрытие не означает одобрение.</summary>
/// <remarks>Created only by the completion interaction. It borrows the review, owns its HWND and returns
/// after actual Closed. Safe group captions/IDs omit private requisites, revisions and paths.</remarks>
internal sealed class DocumentSaveCompletionConfirmationWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Accepted { get; private set; }

    internal DocumentSaveCompletionConfirmationWindow(DocumentSaveCompletionReview review)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Завершение сохранения";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 520; Height = 420; MinWidth = 440; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Completion.Window");
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", IsDefault = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8) });
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "Завершить", MinWidth = 100, Margin = new Thickness(4), Padding = new Thickness(8) });
        AutomationProperties.SetAutomationId(cancel, "Save.Completion.Cancel"); AutomationProperties.SetAutomationId(accept, "Save.Completion.Accept");
        cancel.Click += (_, _) => Close(); accept.Click += (_, _) => { Accepted = true; Close(); };
        buttons.Children.Add(cancel); buttons.Children.Add(accept);
        var body = new StackPanel(); DockPanel.SetDock(body, Dock.Top); root.Children.Add(body);
        body.Children.Add(new TextBlock { Text = $"{DocumentSaveCompletionViewModel.ModeCaption(review.Mode)}\nДокумент: {review.Content.Identities.DocumentId}; изображение: {review.Content.Identities.ImageId}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        body.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Будут выполнены только оставшиеся действия:", Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty));
        var groups = new ListBox { ItemsSource = DocumentSaveCompletionViewModel.GroupCaptions(review.Missing, 0), Height = 70 };
        VirtualizingPanel.SetIsVirtualizing(groups, true); VirtualizingPanel.SetVirtualizationMode(groups, VirtualizationMode.Recycling);
        AutomationProperties.SetAutomationId(groups, "Save.Completion.Groups"); body.Children.Add(groups);
        if (!review.RequiredConfirmations.IsEmpty)
        {
            var warning = DialogCaptions.Static(new TextBlock { Text = "Страна лиц отличается от страны документа. Продолжить с этим предупреждением?", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }, TextBlock.TextProperty);
            DockPanel.SetDock(warning, Dock.Bottom); root.Children.Add(warning);
        }
        var details = new ListBox { ItemsSource = DocumentSaveCompletionViewModel.CompletionDetails(review), Margin = new Thickness(0, 8, 0, 8) };
        VirtualizingPanel.SetIsVirtualizing(details, true); VirtualizingPanel.SetVirtualizationMode(details, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(details, true); AutomationProperties.SetAutomationId(details, "Save.Completion.Details"); root.Children.Add(details);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
    }

    /// <summary>Показывает однократно и ожидает фактического закрытия собственного HWND.</summary>
    internal Task ReviewAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { Dispatcher.VerifyAccess(); if (!closed.Task.IsCompleted) Close(); await closed.Task; }
}
