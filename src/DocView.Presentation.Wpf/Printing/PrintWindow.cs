using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивные прежние настройки печати рядом с отложенным просмотром, с явными состояниями отправки и неизвестности и действием Reprint.</summary>
public sealed class PrintWindow : OwnedFeatureWindow
{
    /// <summary>Создаёт представление печати; реальные список принтеров и настройки предоставляет адаптер-владелец, а не ввод-вывод интерфейса.</summary>
    public PrintWindow(PrintViewModel model, Func<ValueTask>? release = null) : base(model, "Печать документа", "B16.Print", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new Grid { Margin = new Thickness(8) }; var settings = new StackPanel { Width = 340 };
        layout.ColumnDefinitions.Add(new() { Width = new GridLength(360) });
        layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        settings.Children.Add(FeatureVisuals.AccessibleRow("Принтер:", FeatureUi.Input(nameof(model.Printer), "B16.Printer")));
        var printerChoices = new ComboBox { Margin = new Thickness(8), MinWidth = 160 };
        System.Windows.Automation.AutomationProperties.SetAutomationId(printerChoices, "B16.PrinterChoices");
        DialogCaptions.Name(printerChoices, "Доступные принтеры");
        printerChoices.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.PrinterChoices)));
        printerChoices.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            new Binding(nameof(model.Printer)) { Mode = BindingMode.TwoWay });
        settings.Children.Add(printerChoices);
        var listPrinters = FeatureVisuals.Button("Обновить принтеры", "B16.ListPrinters", model.LoadPrintersAsync);
        settings.Children.Add(listPrinters);
        settings.Children.Add(FeatureVisuals.AccessibleRow("Копии:", FeatureUi.Input(nameof(model.Copies), "B16.Copies")));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Масштаб:", FeatureVisuals.PrintChoice(FeatureUi.Choice<PrintScale>(nameof(model.Scale), "B16.Scale"))));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Ориентация:", FeatureVisuals.PrintChoice(FeatureUi.Choice<PrintOrientation>(nameof(model.Orientation), "B16.Orientation"))));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Слева, мм:", FeatureUi.Input(nameof(model.LeftMargin), "B16.LeftMargin")));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Сверху, мм:", FeatureUi.Input(nameof(model.TopMargin), "B16.TopMargin")));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Справа, мм:", FeatureUi.Input(nameof(model.RightMargin), "B16.RightMargin")));
        settings.Children.Add(FeatureVisuals.AccessibleRow("Снизу, мм:", FeatureUi.Input(nameof(model.BottomMargin), "B16.BottomMargin")));
        var annotations = DialogCaptions.Static(new CheckBox { Content = "Печатать аннотации", Margin = new Thickness(8) }, ContentControl.ContentProperty);
        annotations.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(model.ShowAnnotations)) { Mode = BindingMode.TwoWay }); settings.Children.Add(annotations);
        settings.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Порядок страниц, фрагмент и группы: из выбранного документа", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) }, TextBlock.TextProperty));
        layout.Children.Add(FeatureVisuals.Settings(settings));
        var commands = new WrapPanel();
        var page = model.Draft.Selection.Items.Where(x => x.IsSelected).SelectMany(x => x.Editing?.Pages ?? []).FirstOrDefault(x => x.IsIncluded);
        commands.Children.Add(FeatureVisuals.Button("Предпросмотр", "B16.Preview", () => page is null ? Task.CompletedTask : model.PreviewAsync(page.Id)));
        var submit = FeatureVisuals.Button("Печать", "B16.Submit", model.SubmitAsync); commands.Children.Add(submit);
        var reconcile = FeatureVisuals.Button("Проверить исход", "B16.Reconcile", model.ReconcileAsync); commands.Children.Add(reconcile);
        var reprint = FeatureVisuals.Button("Повторная печать", "B16.Reprint", () => { model.BeginReprint(); return Task.CompletedTask; }); commands.Children.Add(reprint);
        var cancelJob = FeatureVisuals.Button("Отменить задание", "B16.CancelJob", model.CancelJobAsync); commands.Children.Add(cancelJob);
        var cleanup = FeatureVisuals.Button("Освободить ресурсы", "B16.Cleanup", model.RetryCleanupAsync); commands.Children.Add(cleanup);
        var returnButton = FeatureVisuals.Button("Возврат в документ", "B16.Return", model.ReturnAsync); returnButton.IsEnabled = model.CanReturn; commands.Children.Add(returnButton);
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "B16.Close", () => { Close(); return Task.CompletedTask; }));
        Grid.SetRow(commands, 2); Grid.SetColumnSpan(commands, 2); layout.Children.Add(commands);
        var status = FeatureUi.Status("B16.Status"); Grid.SetRow(status, 1); Grid.SetColumnSpan(status, 2); layout.Children.Add(status);
        var preview = new Image { Margin = new Thickness(12), Stretch = System.Windows.Media.Stretch.Uniform };
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "B16.PreviewImage");
        Grid.SetColumn(preview, 1); layout.Children.Add(preview); Content = layout;
        DocView.Imaging.Contracts.PageFrame? shown = null;
        void Update()
        {
            settings.IsEnabled = submit.IsEnabled = model.CanSubmit; reconcile.IsEnabled = model.CanReconcile; reprint.IsEnabled = model.CanReprint;
            cleanup.IsEnabled = !model.IsBusy && model.Receipt?.Issue == DeliveryIssue.CleanupFailed;
            listPrinters.IsEnabled = printerChoices.IsEnabled = model.CanListPrinters;
            cancelJob.IsEnabled = !model.IsBusy && model.Receipt?.State == DeliveryState.Accepted;
            returnButton.IsEnabled = model.CanReturn && !model.IsBusy && model.Receipt?.State == DeliveryState.Accepted;
            if (model.Preview is { } frame && !ReferenceEquals(shown, frame)) { shown = frame; preview.Source = FeaturePreviewImage.Create(frame); }
            else if (model.Preview is null) { shown = null; preview.Source = null; }
        }
        model.PropertyChanged += (_, _) => Update(); Update();
    }
}
