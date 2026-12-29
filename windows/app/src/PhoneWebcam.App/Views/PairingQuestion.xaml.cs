using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using PhoneWebcam.App.ViewModels;

namespace PhoneWebcam.App.Views;

/// <summary>Shows the number to compare with the one on the phone.</summary>
public partial class PairingQuestion : UserControl
{
    public PairingQuestion()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => TakeFocus();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is PairingViewModel model)
            {
                model.PropertyChanged += OnModelChanged;
            }
        };
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsKeyboardFocusWithin)
        {
            TakeFocus();
        }
    }

    /// <summary>The question itself gets the keyboard, not one of the buttons: a key pressed in this moment must not answer it.</summary>
    private void TakeFocus() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => IsVisible && Focus());
}
