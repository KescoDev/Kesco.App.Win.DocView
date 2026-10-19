using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Прежний выбор штампа с виртуализированными метаданными, командами справа и просмотром только одного выбранного.</summary>
/// <remarks>Owns the model and joins lazy list/preview work before actual closure. Disabled definitions remain
/// selectable for approval explanations, without decoding blobs. No catalog maintenance or DB writes here.</remarks>
internal sealed class DocumentStampChoiceWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentStampChoiceViewModel model;
    private readonly ILogger logger;
    private readonly Image preview = new() { Stretch = Stretch.Uniform, MaxHeight = 140, Margin = new Thickness(8) };
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DocView.Imaging.Contracts.StampBitmap? displayed;
    private bool closing, allowClose;
    internal DocumentStampChoiceWindow(DocumentStampChoiceViewModel model, ILogger logger)
    {
        LegacyParityVisuals.Dialog(this);
        this.model = model; this.logger = logger; DataContext = model;
        Title = "Выбор штампа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 490; Height = 410; MinWidth = 459; MinHeight = 316;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "Stamp.Choice.Window");
        var root = new Grid { Margin = new Thickness(12) }; Content = root;
        root.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); root.ColumnDefinitions.Add(new() { Width = new GridLength(105) });
        var left = new Grid(); left.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new() { Height = GridLength.Auto }); left.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.Children.Add(left);
        var list = new ListBox { DisplayMemberPath = nameof(DocumentStampDefinition.Caption), BorderThickness = new Thickness(1) };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Definitions))); AutomationProperties.SetAutomationId(list, "Stamp.Choice.List");
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(list, new VirtualizationCacheLength(0));
        var style = new Style(typeof(ListBoxItem)); var denied = new DataTrigger { Binding = new Binding(nameof(DocumentStampDefinition.CanPlace)), Value = false };
        // Определение — объектная модель. Даём выбираемому контейнеру видимую подпись для UIA,
        // не ограничиваясь внутренним текстовым элементом при автоматически созданном имени типа строки.
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(DocumentStampDefinition.Caption))));
        denied.Setters.Add(new Setter(ForegroundProperty, InterfaceBrushes.GrayText)); style.Triggers.Add(denied);
        style.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(DocumentStampDefinition.RequiredSignatures)))); list.ItemContainerStyle = style;
        list.SelectionChanged += async (_, _) =>
        {
            if (closing) return;
            try { await model.SelectAsync((list.SelectedItem as DocumentStampDefinition)?.Id); }
            catch (Exception failure) { logger.LogWarning("Stamp selection failed with {ExceptionType}", failure.GetType().Name); }
        };
        left.Children.Add(list); Grid.SetRow(preview, 1); AutomationProperties.SetAutomationId(preview, "Stamp.Choice.Preview"); left.Children.Add(preview);
        var approvals = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 8, 0) };
        approvals.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.RequiredSignatures))); Grid.SetRow(approvals, 2); left.Children.Add(approvals);
        var right = new StackPanel { Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(right, 1); root.Children.Add(right);
        var select = DialogCaptions.Static(new Button { Content = "Установить", MinHeight = 25, Margin = new Thickness(0, 0, 0, 6), Command = model.AcceptCommand, IsDefault = true }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(select, "Stamp.Choice.OK"); right.Children.Add(select);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", MinHeight = 25, Margin = new Thickness(0, 0, 0, 6) }, ContentControl.ContentProperty); cancel.Click += (_, _) => Close();
        AutomationProperties.SetAutomationId(cancel, "Stamp.Choice.Cancel"); right.Children.Add(cancel);
        var reload = DialogCaptions.Static(new Button { Content = "Обновить", MinHeight = 25, Command = model.LoadCommand }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(reload, "Stamp.Choice.Reload"); right.Children.Add(reload);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); right.Children.Add(status);
        Loaded += async (_, _) => { if (!closing) await model.LoadCommand.ExecuteAsync(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        model.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closing) return;
        if (model.Result is not null || model.IsCancelled) { Close(); return; }
        if (ReferenceEquals(displayed, model.Preview)) return; displayed = model.Preview;
        try { preview.Source = displayed is null ? null : StampViewImage.Create(displayed); }
        catch (Exception failure) { preview.Source = null; logger.LogWarning("Stamp preview display failed with {ExceptionType}", failure.GetType().Name); model.Invalidate(); }
    }
    internal async Task<DocView.Application.DocumentStampPlacementDraft?> PickAsync() { Show(); await completion.Task; return model.Result; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await model.DisposeAsync(); }
        finally
        {
            model.PropertyChanged -= Changed; preview.Source = null; displayed = null;
            // Завершённое чтение не требует асинхронного ожидания; всё равно выходим из первого обработчика закрытия WPF до окончательного закрытия.
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
    }
}
