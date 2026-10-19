using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное асинхронное исходное предупреждение свойств; возвращает явный выбор для одной зафиксированной проверки.</summary>
/// <remarks>Closing or cancelling means Cancel. Number prompts offer edit/no-number, never a hidden continue-save.
/// The View formats the named issue only; Application owns validity, approvals and the actual conditional write.</remarks>
internal sealed class DocumentPropertyDecisionWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<DocumentPropertyChoice> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DocumentPropertyChoice choice = DocumentPropertyChoice.Cancel;
    internal DocumentPropertyDecisionWindow(DocumentPropertyIssue issue)
    {
        Title = "Реквизиты документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 430; SizeToContent = SizeToContent.Height;
        LegacyParityVisuals.Dialog(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "Properties.Confirm.Window");
        var panel = new StackPanel { Margin = new Thickness(14) }; Content = panel;
        panel.Children.Add(DialogCaptions.Static(new TextBlock { Text = Prompt(issue), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) }, TextBlock.TextProperty));
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(buttons);
        void Action(string caption, string id, DocumentPropertyChoice result, bool cancel = false)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, MinWidth = 85, Height = 27, Margin = new Thickness(4, 0, 0, 0), IsCancel = cancel, IsDefault = cancel });
            AutomationProperties.SetAutomationId(button, id); buttons.Children.Add(button); button.Click += (_, _) => { choice = result; Close(); };
        }
        if (issue is DocumentPropertyIssue.MissingNumber or DocumentPropertyIssue.NumberWithoutDigits)
        { Action("Исправить", "Properties.Confirm.Edit", DocumentPropertyChoice.Edit); Action("Без номера", "Properties.Confirm.NoNumber", DocumentPropertyChoice.NoNumber); }
        else Action("Подтверждаю", "Properties.Confirm.Accept", DocumentPropertyChoice.Accept);
        Action("Отмена", "Properties.Confirm.Cancel", DocumentPropertyChoice.Cancel, true);
        Closed += (_, _) => completion.TrySetResult(choice);
    }
    private static string Prompt(DocumentPropertyIssue issue) => issue switch
    {
        DocumentPropertyIssue.MissingCustomName => "Название документа не заполнено. Сохранить без собственного названия?",
        DocumentPropertyIssue.FutureDate => "Дата документа находится в будущем. Подтвердите указанную дату.",
        DocumentPropertyIssue.MissingNumber => "Номер документа не заполнен. Исправьте номер или явно выберите «Без номера».",
        DocumentPropertyIssue.NumberWithoutDigits => "В номере документа нет цифр. Исправьте номер или явно выберите «Без номера».",
        DocumentPropertyIssue.SinglePerson => "В документе указано только одно лицо. Подтвердите состав лиц.",
        DocumentPropertyIssue.CountryMismatch => "Страна указанных лиц не соответствует обычному применению этого типа документа. Подтвердите выбор.",
        _ => throw new ArgumentOutOfRangeException(nameof(issue))
    };
    /// <summary>Завершается только после фактического закрытия собственного предупреждения.</summary>
    internal Task<DocumentPropertyChoice> AskAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
