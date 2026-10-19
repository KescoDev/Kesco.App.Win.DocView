using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный запрос сохранения, отбрасывания и отмены при навигации, закрытии представления и приложения.</summary>
/// <remarks>Owns only local choice and the actual Closed signal. Save follows the host's capability;
/// until B13 it is disabled. Esc, window close and cancellation preserve Cancel. The caller observes
/// and closes this modeless window under the host's finite deadline; no draft or file is modified here.</remarks>
internal sealed class EditingDraftWindow : Window
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal EditingDraftChoice Choice { get; private set; } = EditingDraftChoice.Cancel;

    internal EditingDraftWindow(EditingDraftReview review)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Изменения изображения"; Width = 440; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Editor.Draft.Window");
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        var panel = new StackPanel { Margin = new Thickness(14) }; Content = panel;
        var prompt = DialogCaptions.Text(review.Reason == EditingLeaveReason.ApplicationShutdown
                ? "В редакторе остались несохранённые изменения. Разрешите их перед завершением DocView."
                : "В изображении есть несохранённые изменения. Сохранить изменения перед закрытием редактора?");
        prompt.Margin = new Thickness(0, 0, 0, 12); panel.Children.Add(prompt);
        if (!review.CanSave)
        { var unavailable = DialogCaptions.Text("Сохранение в архив пока недоступно. Подготовка файла не сохраняет изменения в архиве."); unavailable.Margin = new Thickness(0, 0, 0, 12); panel.Children.Add(unavailable); }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(buttons);
        Add("Сохранить", "Save", EditingDraftChoice.Save, review.CanSave);
        Add("Не сохранять", "Discard", EditingDraftChoice.Discard, true);
        Add("Отмена", "Cancel", EditingDraftChoice.Cancel, true);
        Closed += (_, _) => completion.TrySetResult();
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };

        void Add(string caption, string id, EditingDraftChoice choice, bool enabled)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 90, Margin = new Thickness(3, 0, 0, 0), Padding = new Thickness(7, 4, 7, 4), IsEnabled = enabled, IsDefault = choice == EditingDraftChoice.Cancel });
            AutomationProperties.SetAutomationId(button, "Editor.Draft." + id);
            button.Click += (_, _) => { Choice = choice; Close(); }; buttons.Children.Add(button);
        }
    }

    /// <summary>Показывает однократно и завершается только после фактического закрытия; срок и отмена принадлежат вызывающей стороне.</summary>
    internal Task ReviewAsync() { Show(); return completion.Task; }
}
