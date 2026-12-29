using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace PhoneWebcam.App.Look;

public enum ColorScheme
{
    Light,
    Dark,
    HighContrast,
}

/// <summary>Uses the colors that are set in Windows and follows when the user changes them.</summary>
public static partial class Theme
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static ColorScheme Current { get; private set; }

    /// <summary>False if the user has switched off animations in Windows.</summary>
    public static bool HasMotion => SystemParameters.ClientAreaAnimation;

    public static void FollowWindows()
    {
        Apply(ReadFromWindows());
        SystemEvents.UserPreferenceChanged += (_, _) =>
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(ReadFromWindows()));
    }

    public static void Apply(ColorScheme scheme)
    {
        Current = scheme;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        dictionaries[0] = new ResourceDictionary { Source = new Uri($"/PhoneWebcam;component/Look/{scheme}.xaml", UriKind.Relative) };
        foreach (Window window in Application.Current.Windows)
        {
            ColorTitleBar(window);
        }
    }

    /// <summary>Gives the title bar of Windows the color of the window below it.</summary>
    public static void ColorTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            return;
        }

        const int defaultColor = -1;
        var highContrast = Current == ColorScheme.HighContrast;
        SetAttribute(handle, WindowAttribute.UseImmersiveDarkMode, Current == ColorScheme.Dark ? 1 : 0);
        SetAttribute(handle, WindowAttribute.CaptionColor, highContrast ? defaultColor : ColorOf("Background"));
        SetAttribute(handle, WindowAttribute.TextColor, highContrast ? defaultColor : ColorOf("OnSurface"));
    }

    private static ColorScheme ReadFromWindows()
    {
        if (SystemParameters.HighContrast)
        {
            return ColorScheme.HighContrast;
        }

        return Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", 1) is 0 ? ColorScheme.Dark : ColorScheme.Light;
    }

    private static int ColorOf(string brush)
    {
        var color = ((SolidColorBrush)Application.Current.Resources[brush]).Color;
        return color.R | (color.G << 8) | (color.B << 16);
    }

    private static void SetAttribute(nint window, WindowAttribute attribute, int value) =>
        _ = DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, WindowAttribute attribute, ref int value, int size);

    private enum WindowAttribute
    {
        UseImmersiveDarkMode = 20,
        CaptionColor = 35,
        TextColor = 36,
    }
}
