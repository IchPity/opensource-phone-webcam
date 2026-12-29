using System.Windows.Input;

namespace PhoneWebcam.App.ViewModels;

/// <summary>An action for a button. Buttons that do not apply are hidden or disabled by their view model.</summary>
public sealed class Command(Action<object?> execute) : ICommand
{
    public Command(Action execute)
        : this(_ => execute())
    {
    }

    event EventHandler? ICommand.CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => execute(parameter);
}
