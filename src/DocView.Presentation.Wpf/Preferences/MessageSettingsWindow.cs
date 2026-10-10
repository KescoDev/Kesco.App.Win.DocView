using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Detached global message settings; only connected consumers can be edited.</summary>
/// <remarks>Cancel/X/defaults never write. A failed save requires reread; no automatic retry or SQL in the view.</remarks>
internal sealed class MessageSettingsWindow : Window
{
    private readonly MessageSettingsViewModel model;
    private readonly CultureInfo draftCulture;
    private readonly TextBox delay;
    private readonly CheckBox next;
    private readonly CheckBox deleteConfirm;
    private readonly CheckBox notify;
    private readonly CheckBox messageOnEndSign;
    private readonly bool signatureConsumerConnected;
    private bool signaturePreferenceTouched;
    private readonly ComboBox readOnEnd;
    private readonly TextBlock status;
    private readonly Button ok, cancel, defaults;
    private Task? saving;
    internal MessageSettingsWindow(MessageSettingsViewModel model, bool signatureConsumerConnected = false)
    {
        this.model = model; this.signatureConsumerConnected = signatureConsumerConnected; draftCulture = DesktopLanguagePresentation.Culture(Dispatcher);
        LegacyParityVisuals.Dialog(this);
        Title = "Сообщения и подтверждения"; Width = 560; Height = signatureConsumerConnected ? 505 : 465; MinWidth = 470; MinHeight = signatureConsumerConnected ? 470 : 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.Messages.Window");
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        var root = new DockPanel { Margin = new(10) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        Button Action(string text, string id)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = text, MinWidth = 80, Margin = new(3) });
            AutomationProperties.SetAutomationId(button, id); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
            footer.Children.Add(button); return button;
        }
        defaults = Action("По умолчанию", "Settings.Messages.Defaults");
        ok = Action("OK", "Settings.Messages.Apply"); ok.IsDefault = true;
        cancel = Action("Отмена", "Settings.Messages.Cancel"); cancel.IsCancel = true;
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 6) };
        AutomationProperties.SetAutomationId(status, "Settings.Messages.Status");
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var body = new StackPanel(); root.Children.Add(body); Content = root;
        delay = new TextBox { Text = (model.Current?.ReadTimeout ?? 5000).ToString(draftCulture), MaxLength = 12, MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(delay, "Settings.Messages.ReadTimeout");
        AutomationProperties.SetName(delay, "Задержка автопрочтения, мс (0 — отключено)");
        DesktopLanguagePresentation.Mark(delay, AutomationProperties.NameProperty);
        var label = DialogCaptions.Static(new Label { Content = "Задержка автопрочтения, мс (0 — отключено)", Target = delay }, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(label, ContentControl.ContentProperty); body.Children.Add(label); body.Children.Add(delay);
        next = DialogCaptions.Static(new CheckBox { Content = "Перейти к следующему документу после отправки сообщения", IsChecked = model.Current?.GotoNext, Margin = new(0, 8, 0, 8) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(next, "Settings.Messages.GotoNext");
        DesktopLanguagePresentation.Mark(next, ContentControl.ContentProperty); body.Children.Add(next);
        notify = DialogCaptions.Static(new CheckBox { Content = "Показывать уведомления о новых сообщениях", IsChecked = model.Current?.NotifyMessage ?? true, Margin = new Thickness(0, 8, 0, 8) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(notify, "Settings.Messages.Notify"); DesktopLanguagePresentation.Mark(notify, ContentControl.ContentProperty); body.Children.Add(notify);
        deleteConfirm = DialogCaptions.Static(new CheckBox { Content = "Подтверждать завершение работы", IsChecked = model.Current?.DeleteConfirm ?? true, Margin = new(0, 8, 0, 8) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(deleteConfirm, "Settings.Messages.DeleteConfirm"); DesktopLanguagePresentation.Mark(deleteConfirm, ContentControl.ContentProperty); body.Children.Add(deleteConfirm);
        messageOnEndSign = DialogCaptions.Static(new CheckBox { Content = "Открывать сообщение после завершающей подписи", IsChecked = model.Current?.MessageOnEndSign ?? true, Margin = new(0, 8, 0, 8) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(messageOnEndSign, "Settings.Messages.MessageOnEndSign");
        DesktopLanguagePresentation.Mark(messageOnEndSign, ContentControl.ContentProperty);
        if (signatureConsumerConnected) body.Children.Add(messageOnEndSign);
        messageOnEndSign.Checked += (_, _) => { if (!updatingSignaturePreference) signaturePreferenceTouched = true; };
        messageOnEndSign.Unchecked += (_, _) => { if (!updatingSignaturePreference) signaturePreferenceTouched = true; };
        readOnEnd = new ComboBox { SelectedIndex = model.Current?.ReadOnEndWork ?? 2 };
        AutomationProperties.SetAutomationId(readOnEnd, "Settings.Messages.ReadOnEndWork"); AutomationProperties.SetName(readOnEnd, "Прочитать сообщения при завершении работы"); DesktopLanguagePresentation.Mark(readOnEnd, AutomationProperties.NameProperty);
        foreach (string caption in new[] { "Всегда", "Никогда", "Спрашивать" })
        { var item = new ComboBoxItem { Content = caption }; DesktopLanguagePresentation.Mark(item, ContentControl.ContentProperty); readOnEnd.Items.Add(item); }
        readOnEnd.SelectedIndex = model.Current?.ReadOnEndWork ?? 2; body.Children.Add(readOnEnd);
        defaults.Click += (_, _) =>
        {
            delay.Text = "5000"; next.IsChecked = deleteConfirm.IsChecked = notify.IsChecked = true;
            if (signatureConsumerConnected) { signaturePreferenceTouched = true; messageOnEndSign.IsChecked = true; }
            readOnEnd.SelectedIndex = 2; Update();
        };
        cancel.Click += (_, _) => Close();
        ok.Click += async (_, _) => { saving = SaveAsync(); await saving; };
        delay.TextChanged += (_, _) => Update(); next.Checked += (_, _) => Update(); next.Unchecked += (_, _) => Update();
        readOnEnd.SelectionChanged += (_, _) => Update();
        model.PropertyChanged += Changed;
        Loaded += (_, _) => { Update(); delay.Focus(); delay.SelectAll(); };
        Closing += (_, e) => { if (saving is { IsCompleted: false }) e.Cancel = true; };
        Closed += (_, _) => { model.PropertyChanged -= Changed; Owner?.Activate(); };
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private bool ValidDelay(out int value) => int.TryParse(delay.Text, NumberStyles.Integer, draftCulture, out value);
    private bool updatingSignaturePreference;
    private void Update()
    {
        bool ready = !model.IsBusy && !model.RequiresReload && model.Current is not null;
        if (ready && signatureConsumerConnected && !signaturePreferenceTouched)
        {
            updatingSignaturePreference = true;
            try { messageOnEndSign.IsChecked = model.Current!.MessageOnEndSign; }
            finally { updatingSignaturePreference = false; }
        }
        delay.IsEnabled = next.IsEnabled = deleteConfirm.IsEnabled = notify.IsEnabled = readOnEnd.IsEnabled = defaults.IsEnabled = ready; cancel.IsEnabled = !model.IsBusy;
        messageOnEndSign.IsEnabled = ready && signatureConsumerConnected;
        ok.IsEnabled = ready && ValidDelay(out _) && next.IsChecked is not null && readOnEnd.SelectedIndex is >= 0 and <= 2;
        string text = model.Issue switch
        {
            "Preferences.ReadFailed" or "Preferences.MappingUnavailable" => "Настройки оператора недоступны. Закройте и откройте окно для повторного чтения.",
            "Preferences.SaveOutcomeUnconfirmed" => "Сохранение не подтверждено. Закройте и откройте окно для повторного чтения.",
            _ => ValidDelay(out _) ? "" : "Введите целое число миллисекунд."
        };
        DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, text);
    }
    private async Task SaveAsync()
    {
        if (model.Current is not { } current || !ValidDelay(out int milliseconds) || next.IsChecked is not bool goNext || readOnEnd.SelectedIndex is < 0 or > 2) return;
        if (await model.SaveAsync(current with
        {
            ReadTimeout = milliseconds,
            GotoNext = goNext,
            NotifyMessage = notify.IsChecked == true,
            DeleteConfirm = deleteConfirm.IsChecked == true,
            ReadOnEndWork = (byte)readOnEnd.SelectedIndex,
            MessageOnEndSign = signatureConsumerConnected && signaturePreferenceTouched ? messageOnEndSign.IsChecked == true : current.MessageOnEndSign
        }))
        { saving = null; Close(); }
    }
    internal async Task CloseOwnedAsync() { if (saving is not null) await saving; Close(); }
}
