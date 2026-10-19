using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственный выбор контакта только для чтения; подтверждение возвращает зафиксированные данные после завершения всех чтений.</summary>
public sealed class FaxRecipientWindow : Window
{
    private readonly FaxRecipientViewModel model;
    private readonly TaskCompletionSource<FaxRecipientSelection?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing, allowClose, accepted;
    /// <summary>Создаёт выбор без активации внешнего редактора контактов и отправителя.</summary>
    public FaxRecipientWindow(FaxRecipientViewModel model, string? language = null)
    {
        this.model = model; DataContext = model; Title = Text("Получатель факса");
        Width = 800; Height = 520; MinWidth = 580; MinHeight = 360; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "B18.Recipient.Window");
        var layout = new DockPanel { Margin = new Thickness(8) };
        var input = FeatureUi.Input(nameof(model.Prefix), "B18.Recipient.Prefix");
        AutomationProperties.SetName(input, Text("Поиск"));
        input.KeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await model.SearchAsync(); } };
        var top = new DockPanel(); var search = FeatureUi.Button(Text("Поиск"), "B18.Recipient.Search", () => model.SearchAsync());
        DockPanel.SetDock(search, Dock.Right); top.Children.Add(search); top.Children.Add(input); DockPanel.SetDock(top, Dock.Top); layout.Children.Add(top);
        var status = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(status, "B18.Recipient.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var buttons = new WrapPanel();
        var previous = FeatureUi.Button(Text("Назад"), "B18.Recipient.Previous", () => model.PageAsync(-1));
        var next = FeatureUi.Button(Text("Далее"), "B18.Recipient.Next", () => model.PageAsync(1));
        var confirm = FeatureUi.Button(Text("Подтвердить номер"), "B18.Recipient.Confirm", ConfirmAsync); confirm.IsDefault = true;
        var cancel = FeatureUi.Button(Text("Отмена"), "B18.Recipient.Cancel", () => { Close(); return Task.CompletedTask; }); cancel.IsCancel = true;
        buttons.Children.Add(previous); buttons.Children.Add(next); buttons.Children.Add(confirm); buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom); layout.Children.Add(buttons);
        var rows = FeatureUi.Grid("B18.Recipient.Rows", (Text("Лицо"), nameof(FaxRecipient.Name)),
            (Text("Номер факса"), nameof(FaxRecipient.Number)), (Text("Примечание"), nameof(FaxRecipient.Description)));
        rows.SelectionChanged += (_, _) => model.Select(rows.SelectedItem as FaxRecipient);
        layout.Children.Add(rows); Content = layout;
        FaxRecipientPage? shown = null;
        model.PropertyChanged += Update;
        Closed += (_, _) => { model.PropertyChanged -= Update; completion.TrySetResult(accepted ? model.Result : null); };
        Loaded += (_, _) => input.Focus();
        void Update(object? sender, PropertyChangedEventArgs e)
        {
            status.Text = model.Status; input.IsEnabled = search.IsEnabled = !model.IsConfirming;
            rows.IsEnabled = !model.IsBusy && !model.IsConfirming; confirm.IsEnabled = model.CanConfirm;
            previous.IsEnabled = !model.IsBusy && !model.IsConfirming;
            next.IsEnabled = !model.IsBusy && !model.IsConfirming && model.Page?.HasMore == true;
            if (shown != model.Page) { shown = model.Page; rows.ItemsSource = shown?.Items; }
        }
        Update(null, new(null));
        string Text(string caption) => FaxRecipientText.Get(caption, language);
    }
    /// <summary>Завершается только после фактического закрытия окна и окончания чтений.</summary>
    public Task<FaxRecipientSelection?> Completion => completion.Task;
    private async Task ConfirmAsync()
    { await model.ConfirmAsync(); if (model.Result is not null && !closing) { accepted = true; Close(); } }
    /// <summary>Закрытие и Escape отменяют выбор и завершают обе операции поставщика.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        try { await model.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
        catch { closing = false; IsEnabled = true; }
    }
    /// <summary>Зафиксированная фабрика собственного выбора для дополнительного обработчика выбора FaxFeatureFactory.</summary>
    public static async Task<FaxRecipientSelection?> ChooseAsync(Window parent, FaxRecipientService service,
        int actorId, CancellationToken token, string? language = null)
    {
        token.ThrowIfCancellationRequested();
        var window = new FaxRecipientWindow(new(service, actorId, language), language) { Owner = parent };
        using var registration = token.Register(() => window.Dispatcher.BeginInvoke(new Action(window.Close)));
        window.Show();
        return await window.Completion;
    }
}
