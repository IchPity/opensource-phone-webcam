using System.Diagnostics;
using System.Windows;

namespace PhoneWebcam.App.Platform;

public sealed class Desktop : IDesktop
{
    public bool StartsWithWindows
    {
        get => Autostart.ForThisProgram.IsOn;
        set => Autostart.ForThisProgram.IsOn = value;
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

    public void Exit() => Application.Current.Shutdown();
}
