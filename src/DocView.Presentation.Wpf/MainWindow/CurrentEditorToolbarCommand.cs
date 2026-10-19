using System.Windows.Input;

namespace DocView.Presentation.Wpf;

/// <summary>Находит текущий собственный редактор при выполнении, не удерживая команду закрытого редактора.</summary>
internal sealed class CurrentEditorToolbarCommand(Func<bool> available, Func<ICommand?> current) : ICommand
{
    public bool CanExecute(object? parameter) => available();
    public void Execute(object? parameter) { var command = current(); if (command?.CanExecute(parameter) == true) command.Execute(parameter); }
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
}
