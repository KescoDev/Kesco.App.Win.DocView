using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Явное свежее одобрение замены только стенда; отдельная проверка исходного редактора следует до отправки.</summary>
internal sealed class DocumentSaveRemainderConfirmationWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Accepted { get; private set; }
    internal DocumentSaveRemainderConfirmationWindow(DocumentSaveRemainderReplacementReview review)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Сохранение остатка";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 490; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Remainder.Confirmation.Window");
        var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
        root.Children.Add(new TextBlock { Text = $"Заменить исходное изображение остатком из {review.Remainder.Artifact.Pages} страниц?\nДокумент: {review.Request.Intent.DocumentId}; изображение: {review.Request.Intent.ImageId}", TextWrapping = TextWrapping.Wrap });
        if (review.ChangedRequisites) root.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Реквизиты исходного документа изменились. Будет использовано его текущее состояние.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }, TextBlock.TextProperty));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; root.Children.Add(actions);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", IsDefault = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "Сохранить", MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        AutomationProperties.SetAutomationId(cancel, "Save.Remainder.Confirmation.Cancel"); AutomationProperties.SetAutomationId(accept, "Save.Remainder.Confirmation.Accept");
        cancel.Click += (_, _) => Close(); accept.Click += (_, _) => { Accepted = true; Close(); }; actions.Children.Add(cancel); actions.Children.Add(accept);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
    }
    internal Task ReviewAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { Dispatcher.VerifyAccess(); if (!closed.Task.IsCompleted) Close(); await closed.Task; }
}
