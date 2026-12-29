using System.Windows;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// How the phone turns and fits the camera picture, see "Framing the picture" in protocol/PROTOCOL.md.
/// Used to draw small examples; the real work happens on the phone.
/// </summary>
public static class PictureGeometry
{
    /// <summary>The scale of a picture that fills the output without borders.</summary>
    public static double FillScale(Size picture, Size output, double rotation)
    {
        var (c, s) = AbsoluteCosSin(rotation);
        return Math.Max(
            (output.Width * c + output.Height * s) / picture.Width,
            (output.Width * s + output.Height * c) / picture.Height);
    }

    /// <summary>The scale of a picture that is completely visible.</summary>
    public static double FitScale(Size picture, Size output, double rotation)
    {
        var (c, s) = AbsoluteCosSin(rotation);
        return Math.Min(
            output.Width / (picture.Width * c + picture.Height * s),
            output.Height / (picture.Width * s + picture.Height * c));
    }

    private static (double Cos, double Sin) AbsoluteCosSin(double degrees)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        return (Math.Abs(cos), Math.Abs(sin));
    }
}
