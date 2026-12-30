using System.Windows.Controls;
using System.Windows.Threading;

namespace PhoneWebcam.App.Views;

/// <summary>Asks whether the program keeps running without its window.</summary>
public partial class ClosingQuestion : UserControl
{
    public ClosingQuestion()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => IsVisible && KeepButton.Focus());
    }
}
