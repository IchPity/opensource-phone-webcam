using System.IO;

namespace PhoneWebcam.App.Tests;

/// <summary>The source code of the program, for things that neither the compiler nor WPF complains about.</summary>
internal static class Sources
{
    public static string Folder { get; } = Find();

    public static IEnumerable<string> Read(string pattern) => Directory.EnumerateFiles(Folder, pattern, SearchOption.AllDirectories)
        .Where(file => !file.StartsWith(Path.Combine(Folder, "obj"), StringComparison.OrdinalIgnoreCase)
            && !file.StartsWith(Path.Combine(Folder, "bin"), StringComparison.OrdinalIgnoreCase))
        .Select(File.ReadAllText);

    private static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var sources = Path.Combine(folder.FullName, "src", "PhoneWebcam.App");
            if (Directory.Exists(sources))
            {
                return sources;
            }
        }

        throw new DirectoryNotFoundException("The tests do not run inside the repository");
    }
}
