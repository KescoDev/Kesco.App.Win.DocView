using System.Windows.Input;
using System.Windows.Data;
using System.Globalization;

namespace DocView.Presentation.Wpf;

/// <summary>Routes the existing command's asynchronous execution; its owner still observes errors, cancellation and completion.</summary>
internal sealed class PanelScopedCommand(ICommand command, DatabaseWaitCursor.PanelRegistration panel) : ICommand
{
    public bool CanExecute(object? parameter) => command.CanExecute(parameter);
    public event EventHandler? CanExecuteChanged { add => command.CanExecuteChanged += value; remove => command.CanExecuteChanged -= value; }
    public void Execute(object? parameter) { using var route = panel.Route(); command.Execute(parameter); }
}
internal sealed class PanelCommandConverter(DatabaseWaitCursor.PanelRegistration panel) : IValueConverter
{
    public object Convert(object value, Type target, object parameter, CultureInfo culture) => value is ICommand command ? new PanelScopedCommand(command, panel) : Binding.DoNothing;
    public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
}
