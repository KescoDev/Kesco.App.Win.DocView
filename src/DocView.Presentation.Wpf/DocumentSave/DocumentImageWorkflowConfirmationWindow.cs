using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

/// <summary>Явные исходные «Да/Нет» для зафиксированного изображения; «Нет», крестик и Escape не одобряют удаление и замену.</summary>
/// <remarks>The save/deletion interaction owns its finite modeless lifetime. This prompt grants neither
/// current provider authority nor draft discard; affected-owner disposition is a separate observed action.</remarks>
internal sealed class DocumentImageWorkflowConfirmationWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Accepted { get; private set; }
    internal DocumentImageWorkflowConfirmationWindow(DocumentMergeFacts facts, int imageId, bool deletion)
    {
        facts.Validate(); if (!facts.Images.Any(image => image.ImageId == imageId)) throw new ArgumentException("Image is outside captured document.");
        LegacyParityVisuals.Dialog(this);
        Title = deletion ? "Удаление изображения" : "Сохранение изменений изображения";
        Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Image.Confirmation.Window");
        var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
        root.Children.Add(new TextBlock
        {
            Text = $"Документ {facts.Properties.DocumentId}, изображение {imageId}.\n" +
            (deletion ? "Удалить изображение из документа? Архивный файл сохранится." :
                "Сохранить изменённое изображение вместо текущего? Черновик не очищается автоматически."),
            TextWrapping = TextWrapping.Wrap
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; root.Children.Add(actions);
        var accept = LegacyParityVisuals.ActionButton(new Button { Content = "Да", MinWidth = 85, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4) });
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Нет", IsDefault = true, MinWidth = 85, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4) });
        AutomationProperties.SetAutomationId(accept, "Save.Image.Confirmation.Accept"); AutomationProperties.SetAutomationId(cancel, "Save.Image.Confirmation.Cancel");
        accept.Click += (_, _) => { Accepted = true; Close(); }; cancel.Click += (_, _) => Close();
        actions.Children.Add(accept); actions.Children.Add(cancel);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
    }
    internal Task ReviewAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { Dispatcher.VerifyAccess(); if (!closed.Task.IsCompleted) Close(); await closed.Task; }
}
