using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Reviews a private source editor before archive save, without opening a release transport or changing the selected original.</summary>
internal sealed class DocumentSaveSourceReviewWindow : Window, IOwnedLookupWindow
{
    private readonly ImageOutputWorkspace workspace;
    private readonly ProcessEditingArtifactProvider artifacts;
    private readonly List<LocalEditorDocumentSaveImport> imports = [];
    private readonly ILogger logger;
    private readonly ImageOutputRow row;
    private readonly DocumentEditorSurface surface;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Button accept;
    private readonly DockPanel selection;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    private Task? captureTask, shutdown;
    private bool allowClose;
    internal LocalEditorDocumentSaveImport? Result { get; private set; }
    /// <summary>Optional in-process observer for controlled close races; normal composition leaves it unset.</summary>
    internal Func<Task>? BeforePublish { get; init; }

    internal DocumentSaveSourceReviewWindow(ImageOutputWorkspace workspace, ProcessEditingArtifactProvider artifacts, ILoggerFactory logging)
    {
        this.workspace = workspace;
        this.artifacts = artifacts;
        logger = logging.CreateLogger<DocumentSaveSourceReviewWindow>();
        row = new(workspace.Items.Single(), logging);
        var editor = row.Editor ?? throw new DocumentContentException("Редактор выбранного файла недоступен.");
        LegacyParityVisuals.Dialog(this);
        Title = "Подготовка изображения перед сохранением"; Width = 1000; Height = 760; MinWidth = 700; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, "Save.SourceReview.Window");
        AutomationProperties.SetAutomationId(status, "Save.SourceReview.Status");
        var root = new DockPanel(); Content = root;
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        accept = new Button { Content = "Продолжить", MinWidth = 100, Margin = new Thickness(4), IsDefault = true, IsEnabled = false };
        var cancel = new Button { Content = "Отмена", MinWidth = 100, Margin = new Thickness(4), IsCancel = true };
        AutomationProperties.SetAutomationId(accept, "Save.SourceReview.Accept"); AutomationProperties.SetAutomationId(cancel, "Save.SourceReview.Cancel");
        accept.Click += (_, _) => { if (captureTask is null or { IsCompleted: true }) captureTask = AcceptAsync(); };
        cancel.Click += (_, _) => Close(); footer.Children.Add(accept); footer.Children.Add(cancel);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        selection = new DockPanel { Margin = new Thickness(4) };
        var mode = new ComboBox { Width = 160, DisplayMemberPath = "Value", SelectedValuePath = "Key", ItemsSource = new Dictionary<ImageOutputPageMode, string>
        { [ImageOutputPageMode.All] = "Все страницы", [ImageOutputPageMode.Span] = "Диапазон страниц", [ImageOutputPageMode.List] = "Список страниц" } };
        mode.SetBinding(ComboBox.SelectedValueProperty, new Binding(nameof(row.PageMode)) { Source = row, Mode = BindingMode.TwoWay });
        var pages = new TextBox { MinWidth = 150, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Диапазон 2-4 либо список 1,3,5" };
        pages.SetBinding(TextBox.TextProperty, new Binding(nameof(row.Pages)) { Source = row, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        AutomationProperties.SetAutomationId(mode, "Save.SourceReview.PageMode"); AutomationProperties.SetAutomationId(pages, "Save.SourceReview.Pages");
        DockPanel.SetDock(mode, Dock.Left); selection.Children.Add(mode); selection.Children.Add(pages);
        DockPanel.SetDock(selection, Dock.Top); root.Children.Add(selection);
        surface = new(editor, logging, outputCopy: true); root.Children.Add(surface);
        editor.PropertyChanged += Changed;
        Closed += (_, _) => closed.TrySetResult();
        Refresh();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e) => Refresh();
    private void Refresh() { if (shutdown is null) accept.IsEnabled = row.Editor is { CanEdit: true, IsBusy: false } && captureTask is not { IsCompleted: false }; }
    private async Task AcceptAsync()
    {
        accept.IsEnabled = false;
        selection.IsEnabled = surface.IsEnabled = false;
        try
        {
            var choice = row.Capture(); var editor = row.Editor!;
            bool selectedOnly = choice.PageChoice == OutputPageChoice.Selected;
            if (selectedOnly) editor.SetSelection(choice.SelectedPageIds);
            var capture = await editor.CaptureOutputCopyAsync(selectedOnly, lifetime.Token);
            var prepared = new LocalEditorDocumentSaveImport(artifacts, capture); imports.Add(prepared);
            await prepared.InitializeAsync(lifetime.Token);
            if (BeforePublish is { } observer) await observer();
            lifetime.Token.ThrowIfCancellationRequested();
            if (shutdown is not null) throw new OperationCanceledException(lifetime.Token);
            Result = prepared;
            Close();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            logger.LogWarning("Source correction preparation failed with {ExceptionType}", error.GetType().Name);
            status.Text = error is DocumentContentException content ? content.Message :
                "Не удалось подготовить выбранные страницы. Проверьте параметры и повторите действие.";
        }
        finally
        {
            if (shutdown is null) selection.IsEnabled = surface.IsEnabled = true;
            _ = Dispatcher.BeginInvoke((Action)Refresh);
        }
    }
    internal Task ShowAsync() { Show(); return closed.Task; }
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true;
        var pending = shutdown ??= CloseCoreAsync();
        try { await pending; }
        catch { status.Text = "Освобождение рабочих файлов не завершено. Повторите закрытие."; IsEnabled = true; shutdown = null; }
    }
    private async Task CloseCoreAsync()
    {
        IsEnabled = false; await lifetime.CancelAsync();
        // Accept may request closure from inside its own task; join it after that callback returns.
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        if (captureTask is { } pending) await pending;
        row.Editor!.PropertyChanged -= Changed;
        await surface.DisposeAsync(); await row.DisposeAsync(); await workspace.DisposeAsync();
        foreach (var owned in imports.Where(value => !ReferenceEquals(value, Result))) await owned.DisposeAsync();
        lifetime.Dispose(); allowClose = true; Close();
    }
    public async Task CloseOwnedAsync() { if (!allowClose) Close(); if (shutdown is not null) await shutdown; await closed.Task; }
}
