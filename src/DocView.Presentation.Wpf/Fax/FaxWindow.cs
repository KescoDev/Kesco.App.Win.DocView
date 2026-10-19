using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивные список входящих и исходящих факсов и панель зафиксированных свойств; поиск позднего файла явный.</summary>
public sealed class FaxWindow : OwnedFeatureWindow
{
    /// <summary>Создаёт представление папки; кнопки изменений фиксируют выбранную строку до асинхронной работы.</summary>
    public FaxWindow(FaxViewModel model, Func<ValueTask>? release = null, IExternalListProfileStore? profiles = null)
        : this(model, release, new ExternalListProfileBinding(profiles, model.Request.Direction == FaxDirection.Incoming ? LegacyWorkspaceContext.FaxIn : LegacyWorkspaceContext.FaxOut)) { }
    private FaxWindow(FaxViewModel model, Func<ValueTask>? release, ExternalListProfileBinding profile) : base(model,
        model.Request.Direction == FaxDirection.Incoming ? "Входящие факсы" : "Исходящие факсы", "B18.Faxes",
        async () => { await profile.DisposeAsync(); if (release is not null) await release(); })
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
        var recipient = FeatureUi.Button("Получатель факса…", "B18.Recipient.Choose", model.ChooseRecipientAsync);
        details.Children.Add(recipient);
        var edit = FeatureUi.Button("Изменить описание", "B18.Edit", () => model.MutateAsync(FaxMutationKind.Description));
        var spam = FeatureUi.Button("Спам / не спам", "B18.Spam", () => model.MutateAsync(FaxMutationKind.Spam, model.Selected?.Spam != true));
        var read = FeatureUi.Button("Прочитано", "B18.Read", () => model.SetReadSelectionAsync(true));
        var unread = FeatureUi.Button("Не прочитано", "B18.Unread", () => model.SetReadSelectionAsync(false));
        details.Children.Add(edit); details.Children.Add(spam); details.Children.Add(read); details.Children.Add(unread);
        var properties = new ItemsControl();
        System.Windows.Automation.AutomationProperties.SetAutomationId(properties, "B18.Properties");
        var propertyTemplate = new DataTemplate(typeof(FaxPropertyDisplay));
        var propertyRow = new FrameworkElementFactory(typeof(StackPanel));
        propertyRow.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
        var propertyLabel = new FrameworkElementFactory(typeof(TextBlock)); propertyLabel.SetBinding(TextBlock.TextProperty, new Binding(nameof(FaxPropertyDisplay.Label)));
        propertyLabel.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold); propertyRow.AppendChild(propertyLabel);
        var propertyValue = new FrameworkElementFactory(typeof(TextBlock)); propertyValue.SetBinding(TextBlock.TextProperty, new Binding(nameof(FaxPropertyDisplay.Value)));
        propertyValue.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap); propertyRow.AppendChild(propertyValue);
        propertyTemplate.VisualTree = propertyRow; properties.ItemTemplate = propertyTemplate; details.Children.Add(properties);
        var preview = new Image { Height = 180, Margin = new Thickness(8), Stretch = System.Windows.Media.Stretch.Uniform };
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "B18.PreviewImage"); details.Children.Add(preview);
        var detailsScroll = FeatureVisuals.Settings(details);
        DockPanel.SetDock(detailsScroll, Dock.Right); layout.Children.Add(detailsScroll);
        var list = FeatureUi.Grid("B18.Rows", ("Дата", nameof(FaxSummary.TransferEnded)), ("Отправитель", nameof(FaxSummary.Sender)),
            ("Получатель", nameof(FaxSummary.Recipient)), ("Описание", nameof(FaxSummary.Description)), ("Статус", nameof(FaxSummary.Status)), ("Сохранён", nameof(FaxSummary.Saved)));
        list.SelectionMode = DataGridSelectionMode.Extended;
        list.Columns[0] = new DataGridTextColumn { Header = "Дата", Binding = new Binding(nameof(FaxSummary.TransferEnded)) { Converter = new DisplayConverter() } };
        list.Columns[4] = new DataGridTextColumn { Header = "Статус", Binding = new Binding { Converter = new DisplayConverter() } };
        list.Columns[5] = new DataGridTextColumn { Header = "Сохранён", Binding = new Binding(nameof(FaxSummary.Saved)) { Converter = new DisplayConverter() } };
        list.SelectionChanged += (_, _) => model.SelectMany(list.SelectedItems.Cast<FaxSummary>().ToArray());
        FeatureVisuals.Headers(list);
        layout.Children.Add(list); Content = layout;
        FaxPage? shown = null;
        DocView.Imaging.Contracts.PageFrame? shownFrame = null;
        void Update()
        {
            list.IsEnabled = details.IsEnabled = !model.IsBusy;
            edit.IsEnabled = spam.IsEnabled = model.CanMutateSelected;
            read.IsEnabled = unread.IsEnabled = model.CanSetReadSelection;
            save.IsEnabled = model.CanSaveSelected; compose.IsEnabled = model.CanComposeSelected;
            properties.ItemsSource = model.Properties;
            number.IsReadOnly = model.DirectoryRecipient is not null;
            number.IsEnabled = send.IsEnabled = model.CanSubmitSend; recipient.IsEnabled = model.CanChooseRecipient; reconcile.IsEnabled = model.CanReconcileSend;
            if (!ReferenceEquals(shownFrame, model.Preview)) { shownFrame = model.Preview; preview.Source = shownFrame is null ? null : FeaturePreviewImage.Create(shownFrame); }
            if (!ReferenceEquals(shown, model.Page))
            {
                shown = model.Page;
                // Refresh очищает выделение модели представления, даже если новая порция содержит равные по значению неизменяемые строки.
                list.UnselectAll(); list.ItemsSource = shown?.Items;
            }
        }
        model.PropertyChanged += (_, _) => Update(); Update();
        Loaded += async (_, _) =>
        {
            await profile.InitializeAsync(list, [nameof(FaxSummary.TransferEnded), nameof(FaxSummary.Sender), nameof(FaxSummary.Recipient),
                nameof(FaxSummary.Description), nameof(FaxSummary.Status), nameof(FaxSummary.Saved)]);
            await model.RefreshAsync();
        };
    }
    private sealed class DisplayConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value switch
        {
            DateTimeOffset date => FaxPropertyDisplay.Date(date), bool flag => FaxPropertyDisplay.Boolean(flag),
            FaxSummary row => FaxPropertyDisplay.Status(row), _ => ""
        };
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
    }
}
