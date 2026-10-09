using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive incoming/outgoing fax list and captured properties panel; late file lookup is explicit.</summary>
public sealed class FaxWindow : OwnedFeatureWindow
{
    /// <summary>Creates one folder view; mutation buttons capture its selected row before asynchronous work.</summary>
    public FaxWindow(FaxViewModel model, Func<ValueTask>? release = null) : base(model,
        model.Request.Direction == FaxDirection.Incoming ? "Входящие факсы" : "Исходящие факсы", "B18.Faxes", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new DockPanel { Margin = new Thickness(8) }; var commands = new WrapPanel();
        commands.Children.Add(FeatureUi.Button("Обновить", "B18.Refresh", model.RefreshAsync));
        commands.Children.Add(FeatureUi.Button("Только несохранённые", "B18.Unsaved", () => { model.Request = model.Request with { UnsavedOnly = !model.Request.UnsavedOnly, Offset = 0 }; return model.RefreshAsync(); }));
        commands.Children.Add(FeatureUi.Button("Далее", "B18.Next", () => { if (model.Page?.HasMore == true) model.Request = model.Request with { Offset = model.Request.Offset + 100 }; return model.RefreshAsync(); }));
        commands.Children.Add(FeatureUi.Button("Файл / просмотр", "B18.Locate", model.LocateAsync));
        var save = FeatureUi.Button("Сохранить в архив", "B18.Save", model.SaveAsync); save.IsEnabled = model.CanSave; commands.Children.Add(save);
        var compose = FeatureUi.Button("Переслать по почте", "B18.Mail", model.ComposeMailAsync); compose.IsEnabled = model.CanComposeMail; commands.Children.Add(compose);
        var send = FeatureUi.Button("Отправить факс", "B18.Send", model.SendAsync); send.IsEnabled = model.CanSend; commands.Children.Add(send);
        var reconcile = FeatureUi.Button("Проверить отправку", "B18.Reconcile", model.ReconcileSendAsync); commands.Children.Add(reconcile);
        commands.Children.Add(FeatureUi.Button("Закрыть", "B18.Close", () => { Close(); return Task.CompletedTask; }));
        DockPanel.SetDock(commands, Dock.Top); layout.Children.Add(commands);
        var status = FeatureUi.Status("B18.Status"); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var details = new StackPanel { Width = 310 };
        details.Children.Add(FeatureVisuals.AccessibleRow("Описание:", FeatureUi.Input(nameof(model.Description), "B18.Description")));
        var number = FeatureUi.Input(nameof(model.FaxNumber), "B18.Number");
        details.Children.Add(FeatureVisuals.AccessibleRow("Номер факса:", number));
        var edit = FeatureUi.Button("Изменить описание", "B18.Edit", () => model.MutateAsync(FaxMutationKind.Description));
        var spam = FeatureUi.Button("Спам / не спам", "B18.Spam", () => model.MutateAsync(FaxMutationKind.Spam, model.Selected?.Spam != true));
        var read = FeatureUi.Button("Прочитано", "B18.Read", () => model.MutateAsync(FaxMutationKind.Read, true));
        details.Children.Add(edit); details.Children.Add(spam); details.Children.Add(read);
        var preview = new Image { Height = 180, Margin = new Thickness(8), Stretch = System.Windows.Media.Stretch.Uniform };
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "B18.PreviewImage"); details.Children.Add(preview);
        var detailsScroll = FeatureVisuals.Settings(details);
        DockPanel.SetDock(detailsScroll, Dock.Right); layout.Children.Add(detailsScroll);
        var list = FeatureUi.Grid("B18.Rows", ("Дата", nameof(FaxSummary.TransferEnded)), ("Отправитель", nameof(FaxSummary.Sender)),
            ("Получатель", nameof(FaxSummary.Recipient)), ("Описание", nameof(FaxSummary.Description)), ("Статус", nameof(FaxSummary.Status)), ("Сохранён", nameof(FaxSummary.Saved)));
        list.SelectionChanged += (_, _) => model.Select(list.SelectedItem as FaxSummary);
        FeatureVisuals.Headers(list);
        layout.Children.Add(list); Content = layout;
        FaxPage? shown = null;
        DocView.Imaging.Contracts.PageFrame? shownFrame = null;
        void Update()
        {
            list.IsEnabled = details.IsEnabled = !model.IsBusy;
            edit.IsEnabled = spam.IsEnabled = read.IsEnabled = model.Selected?.Direction == FaxDirection.Incoming && model.Selected.Rights.EditIncoming;
            number.IsEnabled = send.IsEnabled = model.CanSubmitSend; reconcile.IsEnabled = model.CanReconcileSend;
            if (!ReferenceEquals(shownFrame, model.Preview)) { shownFrame = model.Preview; preview.Source = shownFrame is null ? null : FeaturePreviewImage.Create(shownFrame); }
            if (!ReferenceEquals(shown, model.Page))
            {
                shown = model.Page;
                // Refresh clears the VM selection even when the new page contains value-equal immutable rows.
                list.UnselectAll(); list.ItemsSource = shown?.Items;
            }
        }
        model.PropertyChanged += (_, _) => Update(); Update();
        Loaded += async (_, _) => await model.RefreshAsync();
    }
}
