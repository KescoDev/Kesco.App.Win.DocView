using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Явное подтверждение замены всех совпадающих печатных форм без одновременного согласия отбросить черновик.</summary>
internal sealed class DocumentRenditionConfirmationWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Accepted { get; private set; }
    internal DocumentRenditionConfirmationWindow(DocumentMergeFacts target, bool makeMain, IReadOnlyList<DocumentImageMetadata> removed)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Замена печатной формы";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 490; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Rendition.Confirmation.Window");
        var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
        root.Children.Add(new TextBlock
        {
            Text = $"Документ: {target.Properties.DocumentId}; печатная форма: {removed[0].PrintedFormId}.\n" +
            $"Заменить все прежние изображения ({removed.Count}): {string.Join(", ", removed.Select(image => image.ImageId))}?\n" +
            (makeMain ? "Новое изображение станет основным." : "Основное изображение будет определено по прежним правилам."),
            TextWrapping = TextWrapping.Wrap
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; root.Children.Add(actions);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", IsDefault = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "Заменить", MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(8, 4, 8, 4) });
        AutomationProperties.SetAutomationId(cancel, "Save.Rendition.Confirmation.Cancel"); AutomationProperties.SetAutomationId(accept, "Save.Rendition.Confirmation.Accept");
        cancel.Click += (_, _) => Close(); accept.Click += (_, _) => { Accepted = true; Close(); }; actions.Children.Add(cancel); actions.Children.Add(accept);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } }; Closed += (_, _) => closed.TrySetResult();
    }
    internal Task ReviewAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { Dispatcher.VerifyAccess(); if (!closed.Task.IsCompleted) Close(); await closed.Task; }
}
