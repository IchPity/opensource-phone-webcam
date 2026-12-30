using Microsoft.Win32;

namespace PhoneWebcam.Core.Camera;

/// <summary>What the privacy settings of Windows say about cameras for desktop programs.</summary>
internal static class CameraPrivacy
{
    private const string Consent = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
    private const string Policy = @"SOFTWARE\Policies\Microsoft\Camera";

    /// <summary>
    /// Windows treats a missing answer like a no, as on servers. There are three switches: for the whole device,
    /// for the user, and for the desktop programs of the user. A company can also forbid cameras altogether.
    /// </summary>
    public static bool IsAllowed =>
        HasConsent(Registry.LocalMachine, Consent)
        && HasConsent(Registry.CurrentUser, Consent)
        && HasConsent(Registry.CurrentUser, Consent + @"\NonPackaged")
        && Read(Registry.LocalMachine, Policy, "AllowCamera") is not 0;

    private static bool HasConsent(RegistryKey root, string path) => Read(root, path, "Value") is "Allow";

    private static object? Read(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name);
    }
}
