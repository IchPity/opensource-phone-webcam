using System.IO;
using System.Text.Json;
using System.Windows;
using PhoneWebcam.App.Controls;

namespace PhoneWebcam.App.Tests.Controls;

public sealed class PictureGeometryTests
{
    [Fact]
    public void Draws_pictures_as_large_as_the_phone_does()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestVectors", "geometry.json")));
        foreach (var vector in file.RootElement.GetProperty("scale").EnumerateArray())
        {
            var source = SizeOf(vector.GetProperty("source"));
            var output = SizeOf(vector.GetProperty("output"));
            var rotation = vector.GetProperty("rotation").GetDouble();

            Assert.Equal(vector.GetProperty("fill").GetDouble(), PictureGeometry.FillScale(source, output, rotation), 0.000001);
            Assert.Equal(vector.GetProperty("fit").GetDouble(), PictureGeometry.FitScale(source, output, rotation), 0.000001);
        }
    }

    private static Size SizeOf(JsonElement size) => new(size[0].GetDouble(), size[1].GetDouble());
}
