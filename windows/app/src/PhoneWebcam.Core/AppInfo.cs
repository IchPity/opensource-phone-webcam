using System.Reflection;

namespace PhoneWebcam.Core;

internal static class AppInfo
{
    /// <summary>For example "1.0.0".</summary>
    public static readonly string Version = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion.Split('+')[0];
}
