using System.Text.Json;

namespace PhoneWebcam.Core.Tests;

public class TestVectorTests
{
    [Theory]
    [InlineData("pairing.json")]
    [InlineData("framing.json")]
    [InlineData("geometry.json")]
    [InlineData("frame-pipe.json")]
    public void Vectors_are_available(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestVectors", name);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
    }
}
