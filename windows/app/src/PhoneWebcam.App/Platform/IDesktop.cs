namespace PhoneWebcam.App.Platform;

/// <summary>What the view models need from Windows. Tests replace it.</summary>
public interface IDesktop
{
    bool StartsWithWindows { get; set; }

    /// <summary>Opens a web page, a page of the Windows settings, an app or a folder.</summary>
    void Open(string address);

    /// <summary>Brings the window to the front.</summary>
    void ShowWindow();

    /// <summary>Leaves only the icon next to the clock.</summary>
    void HideWindow();

    /// <summary>Ends the program.</summary>
    void Exit();
}
