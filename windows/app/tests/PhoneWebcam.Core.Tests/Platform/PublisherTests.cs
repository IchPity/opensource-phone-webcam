using System.Runtime.InteropServices;
using PhoneWebcam.Core.Platform;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Platform;

public sealed class PublisherTests
{
    [Fact]
    public void Only_an_unchanged_signed_file_has_a_publisher()
    {
        using var folder = new TemporaryFolder();
        var file = folder.File("copy.dll");
        var content = File.ReadAllBytes(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "coreclr.dll"));
        File.WriteAllBytes(file, content);
        Assert.Equal(".NET", Publisher.Of(file));

        content[content.Length / 2] ^= 1;
        File.WriteAllBytes(file, content);
        Assert.Null(Publisher.Of(file));

        File.WriteAllText(file, "not a program");
        Assert.Null(Publisher.Of(file));
        Assert.Null(Publisher.Of(folder.File("missing.dll")));
    }
}
