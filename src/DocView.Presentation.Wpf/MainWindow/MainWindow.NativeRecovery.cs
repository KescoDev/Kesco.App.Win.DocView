using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    /// <summary>Явный поиск диагностического подтверждения без перечисления журнала, текущего выбора и автоматической записи.</summary>
    private async Task OpenNativeExactRecoveryAsync()
    {
        if (!shell.CanExecute("Menu.NativeExactRecovery")) return;
        var prompt = new NativeRecoveryPrompt { Owner = this }; workWindow = prompt; UpdateState();
        try
        {
            if (prompt.ShowDialog() != true || closing) return;
        }
        finally { if (ReferenceEquals(workWindow, prompt)) workWindow = null; if (!closing) UpdateState(); }
        try
        {
            if (prompt.ImageDeletion) await OpenNativeImageDeleteRecoveryAsync(prompt.OperationId);
            else await OpenNativeArchiveMutationRecoveryAsync(prompt.OperationId);
        }
        catch (DocumentSaveOperationException error)
        {
            string caption = error.Issue switch
            {
                DocumentSaveIssue.Denied => "Запись операции недоступна текущему оператору.",
                DocumentSaveIssue.ReconciliationRequired => "Запись операции отсутствует или не может быть восстановлена.",
                DocumentSaveIssue.Conflict => "Запись операции изменилась. Нужна проверка журнала.",
                DocumentSaveIssue.Busy => "Проверка операции уже выполняется.",
                _ => "Не удалось проверить архивную операцию. Повторная запись не выполняется."
            };
            DisplayRecoveryRefusal(caption, prompt.OperationId);
        }
        catch (System.IO.InvalidDataException)
        { DisplayRecoveryRefusal("Запись операции повреждена или недопустима.", prompt.OperationId); }
    }

    private void DisplayRecoveryRefusal(string caption, Guid operation)
    {
        nativeSaveFeedback.Inlines.Clear(); var heading = new System.Windows.Documents.Run();
        DesktopLanguagePresentation.SetStatic(heading, System.Windows.Documents.Run.TextProperty, caption);
        nativeSaveFeedback.Inlines.Add(heading); nativeSaveFeedback.Inlines.Add(new System.Windows.Documents.LineBreak());
        nativeSaveFeedback.Inlines.Add(new System.Windows.Documents.Run(operation.ToString("D"))); nativeSaveFeedback.Visibility = Visibility.Visible;
    }

    private sealed class NativeRecoveryPrompt : Window
    {
        internal Guid OperationId { get; private set; }
        internal bool ImageDeletion { get; private set; }
        internal NativeRecoveryPrompt()
        {
            Title = "Проверить результат архивной операции"; Width = 560; Height = 270;
            DesktopLanguagePresentation.Mark(this, TitleProperty);
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
            AutomationProperties.SetAutomationId(this, "NativeRecovery.Window");
            var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
            var explanation = new TextBlock { Text = "Введите точный идентификатор операции из журнала. Проверка не повторяет удаление или объединение.", TextWrapping = TextWrapping.Wrap };
            DesktopLanguagePresentation.Mark(explanation, TextBlock.TextProperty); root.Children.Add(explanation);
            var kind = new ComboBox { SelectedIndex = 0, Margin = new Thickness(0, 10, 0, 8) };
            foreach (string caption in new[] { "Удаление изображения", "Удаление/объединение документа или электронной формы" })
            {
                var item = new ComboBoxItem { Content = caption };
                DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty); kind.Items.Add(item);
            }
            AutomationProperties.SetAutomationId(kind, "NativeRecovery.Kind"); root.Children.Add(kind);
            var id = new TextBox { MaxLength = 38, MinHeight = 28 };
            AutomationProperties.SetAutomationId(id, "NativeRecovery.OperationId"); root.Children.Add(id);
            var status = new TextBlock { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(status, "NativeRecovery.Status"); root.Children.Add(status);
            var buttons = new WrapPanel(); root.Children.Add(buttons);
            var open = new Button { Content = "Проверить", MinWidth = 100, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            AutomationProperties.SetAutomationId(open, "NativeRecovery.Open"); buttons.Children.Add(open);
            var cancel = new Button { Content = "Отмена", MinWidth = 100, IsCancel = true };
            DesktopLanguagePresentation.Mark(open, ContentControl.ContentProperty);
            DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty);
            AutomationProperties.SetAutomationId(cancel, "NativeRecovery.Cancel"); buttons.Children.Add(cancel);
            cancel.Click += (_, _) => Close();
            open.Click += (_, _) =>
            {
                if (!Guid.TryParse(id.Text.Trim(), out var parsed) || parsed == Guid.Empty)
                { DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, "Нужен непустой GUID операции из журнала."); id.Focus(); return; }
                OperationId = parsed; ImageDeletion = kind.SelectedIndex == 0; DialogResult = true;
            };
            Loaded += (_, _) => id.Focus();
        }
    }
}
