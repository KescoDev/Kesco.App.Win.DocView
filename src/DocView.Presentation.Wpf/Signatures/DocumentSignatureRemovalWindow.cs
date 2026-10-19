using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Явное подтверждение удаления чужой и финансовой подписи с предупреждением о необратимом удалении транзакций.</summary>
internal sealed class DocumentSignatureRemovalWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<DocumentSignatureRemovalChoice> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DocumentSignatureRemovalChoice result = new(false, false);
    internal DocumentSignatureRemovalWindow(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row)
    {
        LegacyParityVisuals.Dialog(this);
        Title = "Снятие подписи";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 490; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Signatures.Remove.Window"); bool financial = row.Kind == DocumentSignatureKind.Final && snapshot.Scope.ImageId is null && snapshot.ConfirmationTransactionCount > 0;
        var panel = new StackPanel { Margin = new Thickness(14) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = financial ? $"Удалить подтверждаемые финансовые операции ({snapshot.ConfirmationTransactionCount}), затем снять завершающую подпись? Если снятие подписи не завершится, финансовые операции останутся удалёнными. Их удаление нельзя отменить через историю." : "Подтвердите снятие подписи другого сотрудника.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(actions);
        var yes = DialogCaptions.Static(new Button { Content = "Снять подпись", Width = 120, Height = 27 }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(yes, "Signatures.Remove.Accept"); actions.Children.Add(yes); yes.Click += (_, _) => { result = new(true, financial); Close(); };
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", Width = 90, Height = 27, Margin = new Thickness(5, 0, 0, 0), IsCancel = true, IsDefault = true }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(cancel, "Signatures.Remove.Cancel"); actions.Children.Add(cancel); cancel.Click += (_, _) => Close();
        Closed += (_, _) => completion.TrySetResult(result);
    }
    internal Task<DocumentSignatureRemovalChoice> AskAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
