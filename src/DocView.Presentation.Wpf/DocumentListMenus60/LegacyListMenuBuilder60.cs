using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Общее отображение меню строк. Нереализованные интерфейсы явно сообщаются, а не заменяются бездействующими командами.</summary>
internal static class LegacyListMenuBuilder60
{
    internal static IReadOnlyList<string> Populate(ContextMenu menu, LegacyListMenuContext60 context, Func<string, MenuItem?> resolve)
    {
        List<string> missing = [];
        bool separator = false;
        foreach (var entry in LegacyListMenu60.Describe(context))
        {
            if (entry.Key is null) { separator = menu.Items.Count > 0; continue; }
            if (resolve(entry.Key) is not { } item) { missing.Add(entry.Key); continue; }
            if (separator && menu.Items.Count > 0) menu.Items.Add(new Separator());
            separator = false;
            item.Header ??= entry.Caption;
            item.InputGestureText = entry.Gesture;
            if (AutomationProperties.GetAutomationId(item).Length == 0)
                AutomationProperties.SetAutomationId(item, "DocumentList60." + entry.Key);
            DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
            menu.Items.Add(item);
        }
        return missing;
    }

    /// <summary>Заимствует действующую команду, отклоняя изменение зафиксированного исходного выбора.</summary>
    internal static MenuItem Command(string caption, ICommand command, Func<bool> current, string? icon = null) =>
        new() { Header = caption, Command = new CapturedCommand60(command, current), Icon = icon is null ? null : CommandIcons.Create(icon) };

    private sealed class CapturedCommand60(ICommand command, Func<bool> current) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add => command.CanExecuteChanged += value; remove => command.CanExecuteChanged -= value; }
        public bool CanExecute(object? parameter) => current() && command.CanExecute(parameter);
        public void Execute(object? parameter) { if (CanExecute(parameter)) command.Execute(parameter); }
    }
}
