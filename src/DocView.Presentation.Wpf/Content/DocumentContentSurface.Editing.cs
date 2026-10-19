using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Встроенные визуальные элементы редактора под существующей полосой вариантов; переносимое состояние панели управляет входом и выходом.</summary>
internal sealed partial class DocumentContentSurface
{
    private readonly ContentControl editingBody = new() { Visibility = Visibility.Collapsed };
    private readonly DocumentEditingRuntime? embeddedRuntime;
    private readonly DocumentEditorPaneViewModel? inlineEditor;
    private DocumentEditorSurface? editorSurface;
    private DocumentEditorViewModel? displayedEditor;
    /// <summary>Основная рабочая область заимствует ту же проверку перед переходом, что смена варианта.</summary>
    internal DocumentEditorPaneViewModel? InlineEditor => inlineEditor;
    /// <summary>Позволяет основному окну оставить клавиши отмены и повтора редактора его собственным привязкам ввода.</summary>
    internal bool InlineEditorHasKeyboardFocus => editorSurface?.IsKeyboardFocusWithin == true;

    /// <summary>Однократно создаёт активное представление; несовпадение контекста скрывает пиксели черновика, сохраняя явное закрытие.</summary>
    private bool RenderEmbeddedEditor()
    {
        var model = inlineEditor?.Editor;
        if (model is null) { displayedEditor = null; editingBody.Content = null; editingBody.Visibility = Visibility.Collapsed; return false; }
        if (!ReferenceEquals(displayedEditor, model))
        {
            var root = new DockPanel(); var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3) };
            var close = new Button { Content = "Вернуться к просмотру", Command = inlineEditor!.CloseCommand, Padding = new Thickness(6, 3, 6, 3) };
            CommandIcons.Toolbar(close, "Editor.ReturnToPreview", "Вернуться к просмотру");
            AutomationProperties.SetAutomationId(close, "Editor.ReturnToPreview"); controls.Children.Add(close);
            DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
            editorSurface = embeddedRuntime!.CreateEmbeddedSurface(model); root.Children.Add(editorSurface);
            displayedEditor = model; editingBody.Content = root;
        }
        if (editorSurface is not null) editorSurface.Visibility = inlineEditor!.MatchesContext ? Visibility.Visible : Visibility.Collapsed;
        editingBody.Visibility = Visibility.Visible; return true;
    }

    /// <summary>Вызывается и ожидается переносимой панелью после принятого выхода до освобождения модели редактора и заимствования.</summary>
    private async Task DrainEmbeddedEditorAsync(DocumentEditorViewModel model)
    {
        Dispatcher.VerifyAccess();
        if (!ReferenceEquals(displayedEditor, model)) return;
        if (editorSurface is not null) await editorSurface.DisposeAsync();
        editorSurface = null; editingBody.Content = null;
        // Сохраняем идентификатор до очистки или замены при публикации панели; уведомления освобождения не должны пересоздавать это представление.
    }
}
