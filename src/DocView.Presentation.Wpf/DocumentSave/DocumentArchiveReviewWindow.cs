using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Отделённая проверка исходной компоновки, связывающая переносимый выбор и явно показывающая неизвестный серверный перечень.</summary>
/// <remarks>No SQL/files/property edits are executed here. The desktop owns the finite modeless lifetime;
/// closure cancels/joins the model and actual prompt before HWND teardown. Accepted review is not a merge receipt.</remarks>
internal sealed class DocumentArchiveReviewWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentArchiveReviewViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock preview = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) };
    private bool allowClose;
    private Task? shutdown;

    internal DocumentArchiveReviewWindow(DocumentArchiveReviewViewModel model, ILoggerFactory logging)
    {
        this.model = model; logger = logging.CreateLogger<DocumentArchiveReviewWindow>(); DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = model.Kind switch { DocumentArchiveReviewKind.Merge => "Объединение документов", DocumentArchiveReviewKind.DocumentDelete => "Удаление документа", _ => "Удаление электронной формы" };
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        Width = 760; Height = 570; MinWidth = 600; MinHeight = 450; Background = InterfaceBrushes.Control;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Id(this, "Window");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var bottom = new StackPanel(); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); Id(status, "Status"); bottom.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; bottom.Children.Add(actions);
        var confirm = LegacyParityVisuals.ActionButton(new Button { Content = model.HasNativeBoundary ? model.Kind == DocumentArchiveReviewKind.Merge ? "Объединить" : "Удалить" : "Проверить действие", Command = model.ConfirmCommand, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(4) });
        var recover = LegacyParityVisuals.ActionButton(new Button
        {
            Content = "Проверить исход…",
            Command = model.RecoverCommand,
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(4),
            Visibility = model.HasNativeBoundary ? Visibility.Visible : Visibility.Collapsed
        }); DesktopLanguagePresentation.Mark(recover, ContentControl.ContentProperty); Id(recover, "Recover"); actions.Children.Add(recover);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", IsDefault = true, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(4) });
        DesktopLanguagePresentation.Mark(confirm, ContentControl.ContentProperty); DesktopLanguagePresentation.Mark(cancel, ContentControl.ContentProperty);
        Id(confirm, "Confirm"); Id(cancel, "Cancel"); cancel.Click += (_, _) => Close(); actions.Children.Add(confirm); actions.Children.Add(cancel);
        var body = new StackPanel(); root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var known = DialogCaptions.Text("Известные данные выбранных документов"); known.FontWeight = FontWeights.SemiBold; body.Children.Add(known);
        Id(preview, "Preview"); body.Children.Add(preview); UpdatePreview();
        if (model.MergeChoice is { } merge)
        {
            var choices = new StackPanel(); choices.SetBinding(IsEnabledProperty, new Binding("MergeChoice.CanEdit")); body.Children.Add(choices);
            var removed = DialogCaptions.Text("Удаляемый документ (второй сохраняется):"); removed.Margin = new Thickness(0, 8, 0, 5); choices.Children.Add(removed);
            foreach (var facts in new[] { model.First, model.Second! })
            {
                int documentId = facts.Properties.DocumentId;
                var radio = new RadioButton
                {
                    Content = $"Документ {documentId}",
                    GroupName = "RemovedDocument",
                    IsChecked = merge.Candidate.RemovedDocumentId == documentId,
                    IsEnabled = merge.Candidate.RequiresRemovedChoice,
                    Margin = new Thickness(4)
                };
                Id(radio, "Remove." + documentId); radio.Checked += (_, _) => merge.ChooseRemoved(documentId); choices.Children.Add(radio);
            }
            if (merge.Candidate.RequiresDescriptionChoice)
            {
                choices.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Описание сохраняемого документа:", Margin = new Thickness(0, 8, 0, 5) }, TextBlock.TextProperty));
                var text = new TextBox { Text = merge.Candidate.Description ?? "", MaxLength = 500, MinHeight = 50, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
                Id(text, "Description"); DialogCaptions.Name(text, "Описание"); text.TextChanged += (_, _) => merge.ChooseDescription(text.Text); choices.Children.Add(text);
            }
            var mergeStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
            mergeStatus.SetBinding(TextBlock.TextProperty, new Binding("MergeChoice.Status")); body.Children.Add(mergeStatus);
        }
        model.PropertyChanged += Changed;
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => { model.PropertyChanged -= Changed; closed.TrySetResult(); };
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => UpdatePreview();
    private void UpdatePreview()
    {
        var facts = model.Second is null ? new[] { model.First } : new[] { model.First, model.Second };
        var paragraphs = new List<(string Format, object[] Values)>();
        foreach (var f in facts)
            paragraphs.Add(("Документ {0}: {1}\nИзображения (страницы): {2}\nЛица: {3}; подписи: {4}; электронная форма: {5}",
                [f.Properties.DocumentId, f.Properties.Values.Name, string.Join(", ", f.Images.Select(i => $"{i.ImageId} ({i.Pages})")),
                 f.Properties.Persons.Length, f.Properties.Signatures.Length, f.Properties.HasElectronicData]));
        if (model.MergeChoice is { } merge)
            paragraphs.Add(("Сохранится документ {0}; выбран для удаления {1}.", [merge.Candidate.SurvivingDocumentId, merge.Candidate.RemovedDocumentId]));
        paragraphs.Add((model.HasNativeBoundary
            ? "Связи, принадлежности, сообщения и финансовые данные обрабатываются исходной серверной процедурой. Полный состав переноса не представлен этим списком."
            : "Связи, принадлежности, сообщения, финансовые данные и электронная форма: состав переноса неизвестен. Действие недоступно.", []));
        DialogCaptions.FormatParagraphs(preview, paragraphs.ToArray());
    }
    private static void Id(DependencyObject value, string suffix) => AutomationProperties.SetAutomationId(value, "Save.ArchiveReview." + suffix);
    internal Task ShowAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync()
    {
        if (shutdown is not null) return shutdown;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainAsync(completion); return completion.Task;
    }
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try { await model.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); await closed.Task; completion.TrySetResult(); }
        catch (Exception error) { shutdown = null; completion.TrySetException(error); }
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        try { await CloseOwnedAsync(); }
        catch (Exception error) { try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Archive review close failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
