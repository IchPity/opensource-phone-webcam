using System.Diagnostics;
using System.Windows;

namespace PhoneWebcam.App.Platform;

/// <param name="autostart">Null leaves Windows alone.</param>
public sealed class Desktop(Autostart? autostart) : IDesktop
{
    private bool _wouldStart;

    public bool StartsWithWindows
    {
        get => autostart?.IsOn ?? _wouldStart;
        set
        {
            _wouldStart = value;
            autostart?.IsOn = value;
        }
    }

    public void Open(string address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Nothing is registered for this kind of address. There is nothing the user could do about it here.
        }
    }

    public void ShowWindow()
    {
        var window = Application.Current.MainWindow;
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(window);
        }

        window.Activate();
    }

    public void HideWindow() => Application.Current.MainWindow.Hide();

    public void Exit() => Application.Current.Shutdown();
}
