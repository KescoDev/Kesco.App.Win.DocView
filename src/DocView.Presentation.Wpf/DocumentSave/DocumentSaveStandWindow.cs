using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Корень стенда разработки, связывающий переносимые команды и состояние с явным отдельным подключением приложения.</summary>
/// <remarks>No fixture, save or dependency logic lives in input handlers. The ViewModel owns requests and
/// close decisions; platform adapter owns children/runtime. This root owns actual HWND/log flush. Refused
/// close preserves the visible window; fatal GUI states remain subject to the external test supervisor.</remarks>
internal sealed class DocumentSaveStandWindow : Window
{
    private readonly DocumentSaveStandViewModel model;
    private readonly JsonFileLoggerProvider logs;
    private readonly ILogger logger;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
    private bool closing, allowClose;
    private Task? shutdown;

    internal DocumentSaveStandWindow(bool unc, JsonFileLoggerProvider logs, ILoggerFactory logging, bool recoveryDemo = false,
        IDocumentSaveStandInteraction? nonFaxFixture = null)
    {
        this.logs = logs; logger = logging.CreateLogger<DocumentSaveStandWindow>();
        // Явно переданное управляемое тестовое окружение предоставляет свои частные корни и порты
        // регистрации. Создание и Show не инициализируют фиксированный общий стенд SaveGui.
        // Производственные и демонстрационные вызовы без этой границы сохраняют исходную композицию.
        model = new(nonFaxFixture ?? new DocumentSaveStandDesktop(this, unc, logging, recoveryDemo), logging.CreateLogger<DocumentSaveStandViewModel>());
        DataContext = model;
        Title = "DocView — тестовый стенд сохранения"; WindowState = WindowState.Maximized;
        MinWidth = 750; MinHeight = 450; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Stand.Window");
        var root = new DockPanel(); Content = root; DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(DocumentSaveStandViewModel.Status)));
        AutomationProperties.SetAutomationId(status, "Save.Stand.Status");
        var actions = new WrapPanel { Margin = new Thickness(12) }; DockPanel.SetDock(actions, Dock.Top); root.Children.Add(actions);
        Add("Сохранить документ…", "New", model.SaveLocalCommand);
        if (nonFaxFixture is null)
        {
            Add("Открыть тестовый факс…", "OpenFax", model.OpenFaxCommand);
            Add("Сохранить факс…", "SaveFax", model.SaveFaxCommand);
        }
        Add("Подключить стенд", "Initialize", model.InitializeCommand);
        Add("Проверить сохранение…", "Recovery", model.RecoverCommand); Add("Переоткрыть стенд", "Reopen", model.ReopenCommand);
        Add("Открыть сохранённое…", "OpenSaved", model.OpenSavedCommand); Add("Сохранить часть…", "SavePart", model.SavePartCommand);
        Add("Остаток…", "Remainder", model.RemainderCommand);
        Add("Добавить изображение…", "Rendition", model.SaveRenditionCommand);
        Add("Печатная форма…", "PrintedForm", model.SavePrintedFormCommand);
        Add("Выбрать изображение…", "ChooseTarget", model.ChooseTargetCommand);
        Add("Открыть выбранное…", "OpenTarget", model.OpenTargetCommand);
        Add("Сохранить всё как документ…", "SaveAll", model.SaveAllCommand);
        Add("Сохранить изменения…", "ReplaceImage", model.ReplaceImageCommand);
        Add("Удалить изображение…", "DeleteImage", model.DeleteImageCommand);
        Add("Проверить удаление…", "DeletionRecovery", model.RecoverDeletionCommand);
        Add("Объединить документы…", "Merge", model.ReviewMergeCommand);
        Add("Удалить документ…", "DeleteDocument", model.ReviewDocumentDeleteCommand);
        Add("Удалить электронную форму…", "DeleteElectronicForm", model.ReviewElectronicFormDeleteCommand);
        var selected = new TextBlock { Margin = new Thickness(16, 0, 16, 6) };
        selected.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.SelectedTargetCaption)));
        AutomationProperties.SetAutomationId(selected, "Save.Stand.SelectedTarget");
        DockPanel.SetDock(selected, Dock.Top); root.Children.Add(selected);
        var content = new ListBox { Margin = new Thickness(16) };
        VirtualizingPanel.SetIsVirtualizing(content, true); VirtualizingPanel.SetVirtualizationMode(content, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(content, true);
        AutomationProperties.SetAutomationId(content, "Save.Stand.Images");
        content.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(DocumentSaveStandViewModel.CommittedImageCaptions)));
        root.Children.Add(content);
        if (nonFaxFixture is null) Loaded += async (_, _) => await model.InitializeCommand.ExecuteAsync();
        void Add(string caption, string id, AsyncUiCommand command)
        {
            var button = new Button { Content = caption, Command = command, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(4) };
            AutomationProperties.SetAutomationId(button, "Save.Stand." + id); actions.Children.Add(button);
        }
    }

    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; shutdown = CloseCoreAsync(); await shutdown;
    }

    /// <summary>Наблюдает переносимое решение закрытия и сброс журнала до фактического завершения HWND; ошибка допускает повтор.</summary>
    private async Task CloseCoreAsync()
    {
        try
        {
            if (!await model.PrepareCloseAsync()) return;
            await logs.DisposeAsync();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception failure)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), failure, "Standalone root close failed with {ExceptionType}", failure.GetType().Name); } catch { }
            status.SetCurrentValue(TextBlock.TextProperty, "Стенд не удалось закрыть. Повторите закрытие.");
        }
        finally { if (!allowClose) closing = false; }
    }
}
