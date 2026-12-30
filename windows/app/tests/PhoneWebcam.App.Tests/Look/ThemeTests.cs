using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using PhoneWebcam.App.Look;

namespace PhoneWebcam.App.Tests.Look;

public sealed partial class ThemeTests
{
    /// <summary>What WCAG 2.2 asks for on level AA.</summary>
    private const double EnoughForText = 4.5;
    private const double EnoughForShapes = 3;

    [Theory]
    [InlineData(ColorScheme.Light)]
    [InlineData(ColorScheme.Dark)]
    public Task Contrast_is_high_enough_everywhere(ColorScheme colors) => Wpf.Run(() =>
    {
        var theme = Load(colors);
        string[] grounds = ["Background", "Surface", "SurfaceVariant"];
        var texts = grounds.SelectMany(ground => new[] { ("OnSurface", ground), ("OnSurfaceVariant", ground) })
            .Concat(new[] { "Primary", "Live", "Warning", "Error" }.Select(name => (name, "Surface")))
            .Concat([("Primary", "Background"), ("OnPrimary", "Primary")])
            .Concat(new[] { "Primary", "Live", "Warning", "Error" }.Select(name => ($"On{name}Container", $"{name}Container")));

        Assert.All(texts, pair => Assert.True(Contrast(pair.Item1, pair.Item2) >= EnoughForText, $"{pair}: {Contrast(pair.Item1, pair.Item2):0.0}"));
        Assert.All(["Background", "Surface"], ground => Assert.True(Contrast("Outline", ground) >= EnoughForShapes, $"Outline on {ground}"));

        double Contrast(string one, string other)
        {
            var (a, b) = (Luminance(((SolidColorBrush)theme[one]).Color), Luminance(((SolidColorBrush)theme[other]).Color));
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }
    });

    [Fact]
    public Task Every_color_exists_in_all_themes() => Wpf.Run(() =>
    {
        var names = Load(ColorScheme.Light).Keys.Cast<string>().Order().ToList();
        Assert.Equal(names, Load(ColorScheme.Dark).Keys.Cast<string>().Order());
        Assert.Equal(names, Load(ColorScheme.HighContrast).Keys.Cast<string>().Order());
    });

    /// <summary>WPF is silent about a DynamicResource that does not exist. The element then has no color.</summary>
    [Fact]
    public Task Every_resource_a_view_asks_for_exists() => Wpf.Run(() =>
    {
        var xaml = string.Join('\n', Sources.Read("*.xaml"));
        var known = KeyDefinition().Matches(xaml).Select(match => match.Groups[1].Value).Append("Logo").ToHashSet();
        var used = KeyUse().Matches(xaml).Select(match => match.Groups[1].Value).ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(known));
    });

    private static ResourceDictionary Load(ColorScheme colors) =>
        new() { Source = new Uri($"/PhoneWebcam;component/Look/{colors}.xaml", UriKind.Relative) };

    /// <summary>As defined by WCAG 2.2.</summary>
    private static double Luminance(Color color)
    {
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        static double Linear(byte value) => value / 255.0 is var part && part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    [GeneratedRegex(@"x:Key=""([\w.]+)""")]
    private static partial Regex KeyDefinition();

    [GeneratedRegex(@"\{(?:Static|Dynamic)Resource ([\w.]+)\}")]
    private static partial Regex KeyUse();
}
