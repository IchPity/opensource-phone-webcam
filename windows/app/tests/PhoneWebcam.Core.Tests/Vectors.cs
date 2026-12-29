using System.Text.Json;

namespace PhoneWebcam.Core.Tests;

/// <summary>The files in protocol/test-vectors.</summary>
internal static class Vectors
{
    public static JsonElement Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestVectors", name);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    /// <summary>Test cases from a list of objects that each explain themselves in "why" and carry bytes in "hex".</summary>
    public static TheoryData<string, string> Explained(string file, string list)
    {
        var data = new TheoryData<string, string>();
        foreach (var entry in Load(file).GetProperty(list).EnumerateArray())
        {
            data.Add(entry.Text("why"), entry.Text("hex"));
        }

        return data;
    }

    public static string Text(this JsonElement element, string property) => element.GetProperty(property).GetString()!;

    public static byte[] Hex(this JsonElement element, string property) => Convert.FromHexString(element.Text(property));
}
