using Microsoft.Win32;

namespace PhoneWebcam.App.Platform;

/// <summary>Starts the program together with Windows: only for this user, and only if the user has switched it on.</summary>
/// <param name="user">The user's part of the registry.</param>
/// <param name="command">What Windows starts.</param>
public sealed class Autostart(RegistryKey user, string command)
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Here Windows remembers what the user has switched off in the task manager.</summary>
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private const string ValueName = "OpenSourcePhoneWebcam";

    public static Autostart ForThisProgram { get; } = new(Registry.CurrentUser, $"\"{Environment.ProcessPath}\" {Program.BackgroundOption}");

    public bool IsOn
    {
        get
        {
            using var run = user.OpenSubKey(RunKey);
            return run?.GetValue(ValueName) is string && !IsSwitchedOffInTaskManager;
        }

        set
        {
            using var run = user.CreateSubKey(RunKey);
            using var approved = user.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
            if (value)
            {
                run.SetValue(ValueName, command);
            }
            else
            {
                run.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
    }

    /// <summary>The first byte of the entry is odd if it is switched off.</summary>
    private bool IsSwitchedOffInTaskManager
    {
        get
        {
            using var approved = user.OpenSubKey(ApprovedKey);
            return approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
        }
    }
}
