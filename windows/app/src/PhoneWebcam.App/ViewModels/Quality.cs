namespace PhoneWebcam.App.ViewModels;

/// <summary>Size and speed of the picture.</summary>
public readonly record struct Quality(int Width, int Height, int Fps)
{
    /// <summary>Works on almost every phone and is enough for video calls.</summary>
    public static readonly Quality Default = new(1280, 720, 30);

    public static string NameOf(int width, int height) => height switch
    {
        720 => "HD",
        1080 => "Full HD",
        1440 => "Quad HD",
        2160 => "4K",
        _ => $"{width} × {height}",
    };
}
