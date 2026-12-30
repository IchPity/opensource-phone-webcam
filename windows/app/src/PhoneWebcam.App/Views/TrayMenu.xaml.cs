using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace PhoneWebcam.App.Views;

/// <summary>The menu of the icon next to the clock.</summary>
public partial class TrayMenu : ContextMenu
{
    public TrayMenu() => InitializeComponent();

    protected override void OnOpened(System.Windows.RoutedEventArgs e)
    {
        base.OnOpened(e);

        // Without this, a click somewhere else would not close the menu, and the keyboard would not reach it.
        if (System.Windows.PresentationSource.FromVisual(this) is HwndSource source)
        {
            SetForegroundWindow(source.Handle);
        }

        MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);
}
