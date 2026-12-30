using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace PhoneWebcam.App.Platform;

/// <summary>Where the window was, in physical pixels, and the scale of the screen it was on.</summary>
public sealed partial record WindowPlacement(int Left, int Top, int Width, int Height, double Scale, bool IsMaximized)
{
    private const uint NoOrderChangeOrActivation = 0x0004 | 0x0010;

    /// <returns>Null if the window has not been shown yet.</returns>
    public static WindowPlacement? Of(Window window)
    {
        var bounds = window.RestoreBounds;
        if (bounds.IsEmpty)
        {
            return null;
        }

        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        return new(
            (int)Math.Round(bounds.Left * scale),
            (int)Math.Round(bounds.Top * scale),
            (int)Math.Round(bounds.Width * scale),
            (int)Math.Round(bounds.Height * scale),
            scale,
            window.WindowState == WindowState.Maximized);
    }

    /// <summary>
    /// Puts the window where it was, or as close as the screens allow: they may be others now, or scaled differently.
    /// </summary>
    public void ApplyTo(Window window)
    {
        // Going to the screen first makes Windows and WPF switch to its scale.
        var screen = Screen.FromRectangle(new Rectangle(Left, Top, Width, Height)).WorkingArea;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowPos(handle, 0, screen.Left, screen.Top, Math.Min(Width, screen.Width), Math.Min(Height, screen.Height), NoOrderChangeOrActivation);
        var place = FitInto(screen, VisualTreeHelper.GetDpi(window).DpiScaleX);
        SetWindowPos(handle, 0, place.Left, place.Top, place.Width, place.Height, NoOrderChangeOrActivation);
        if (IsMaximized)
        {
            window.WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Keeps the size that the user sees, but nothing of the window ends up outside of the screen.</summary>
    internal Rectangle FitInto(Rectangle screen, double scale)
    {
        // The file with the settings may have been edited.
        var growth = Scale is > 0.1 and < 100 ? scale / Scale : 1;
        var width = Fit(Width, screen.Width);
        var height = Fit(Height, screen.Height);
        return new(
            Math.Clamp(Left, screen.Left, screen.Right - width),
            Math.Clamp(Top, screen.Top, screen.Bottom - height),
            width,
            height);

        int Fit(int size, int available) => (int)Math.Clamp(size * growth, 1, available);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int left, int top, int width, int height, uint flags);
}
