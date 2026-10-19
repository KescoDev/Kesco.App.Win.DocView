using System.Windows.Input;

namespace DocView.Presentation.Wpf;

/// <summary>Resolves the currently owned editor at execution, never retaining a closed editor command.</summary>
internal sealed class CurrentEditorToolbarCommand(Func<bool> available, Func<ICommand?> current) : ICommand
{
    public bool CanExecute(object? parameter) => available();
    public void Execute(object? parameter) { var command = current(); if (command?.CanExecute(parameter) == true) command.Execute(parameter); }
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
}
