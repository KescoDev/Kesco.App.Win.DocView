using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный диалог кнопок подписанта: исполнитель, исполнитель с удалением из работы, кнопки замещения и флажок сообщения.</summary>
/// <remarks>Owns portable choice state; preference I/O and intent validation stay in its ViewModel. Cancel/close
/// drains the active choice before completing. No signature/database write is performed by this window.</remarks>
internal sealed class SignatureEmployeeChoiceWindow : Window, IOwnedLookupWindow
{
    private readonly SignatureEmployeeChoiceViewModel viewModel;
    private readonly TaskCompletionSource<DocumentSignatureIntent?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing, allowClose;
    internal SignatureEmployeeChoiceWindow(SignatureEmployeeChoiceViewModel viewModel)
    {
        LegacyParityVisuals.Dialog(this);
        this.viewModel = viewModel; DataContext = viewModel; Title = "Подпись документа"; Width = 400; MaxHeight = 650; SizeToContent = SizeToContent.Height;
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; AutomationProperties.SetAutomationId(this, "Signatures.Choose.Window");
        var panel = new StackPanel { Margin = new Thickness(10) }; Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (viewModel.Kind != DocumentSignatureKind.Primary)
        {
            var label = new TextBlock { Text = viewModel.Kind == DocumentSignatureKind.Final ? "Подтвердите завершение работы с электронной формой." : "Подтвердите аннулирование изображения.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            DesktopLanguagePresentation.Mark(label, TextBlock.TextProperty); panel.Children.Add(label);
        }
        void Button(string caption, int employeeId, bool remove)
        {
            var button = new Button { Content = caption, MinHeight = 29, Margin = new Thickness(0, 0, 0, 5), Command = viewModel.ChooseCommand, CommandParameter = new SignatureEmployeeChoice(employeeId, remove) };
            button.ContentTemplate = LegacyParityVisuals.WrappedCaption();
            if (employeeId == viewModel.Snapshot.Properties.ActorId) DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            else
            {
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
                var prefix = new System.Windows.Documents.Run("Подписать за "); DesktopLanguagePresentation.Mark(prefix, System.Windows.Documents.Run.TextProperty);
                text.Inlines.Add(prefix); text.Inlines.Add(new System.Windows.Documents.Run(viewModel.Snapshot.Employees.Single(employee => employee.Id == employeeId).Caption));
                button.ContentTemplate = null; button.Content = text;
            }
            AutomationProperties.SetAutomationId(button, $"Signatures.Choose.{employeeId}.{(remove ? "Remove" : "Sign")}"); panel.Children.Add(button);
        }
        int actor = viewModel.Snapshot.Properties.ActorId; Button("Подписать", actor, false); Button("Подписать и убрать из работы", actor, true);
        foreach (var employee in viewModel.Snapshot.Employees.Where(x => x.Id != actor).OrderBy(x => x.Caption)) Button("Подписать за " + employee.Caption, employee.Id, false);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", MinHeight = 29, IsCancel = true, IsDefault = true }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(cancel, "Signatures.Choose.Cancel"); cancel.Click += (_, _) => Close(); panel.Children.Add(cancel);
        DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty);
        var message = DialogCaptions.Static(new CheckBox { Content = "Послать сообщение о подписи", Margin = new Thickness(0, 9, 0, 0) }, ContentControl.ContentProperty); message.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(viewModel.SendMessage)) { Mode = BindingMode.TwoWay }); AutomationProperties.SetAutomationId(message, "Signatures.Choose.Message"); panel.Children.Add(message);
        DesktopLanguagePresentation.Mark(message, ContentControl.ContentProperty);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) }; panel.Children.Add(status);
        viewModel.PropertyChanged += (_, _) => DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, viewModel.Status);
        Loaded += (_, _) => cancel.Focus();
        viewModel.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(viewModel.Result);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (!closing && viewModel.Result is not null) Close(); }
    /// <summary>Завершается выбранным неизменным намерением только после фактического закрытия и окончания собственной задачи настроек.</summary>
    internal Task<DocumentSignatureIntent?> PickAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await viewModel.DisposeAsync(); } finally { viewModel.PropertyChanged -= Changed; await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
}
