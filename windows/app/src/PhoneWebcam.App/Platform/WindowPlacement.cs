namespace PhoneWebcam.App.Platform;

/// <summary>Where the window was, in physical pixels, and the scale of the screen it was on.</summary>
public sealed record WindowPlacement(int Left, int Top, int Width, int Height, double Scale, bool IsMaximized);
