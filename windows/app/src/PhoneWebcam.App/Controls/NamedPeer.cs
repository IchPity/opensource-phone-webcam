using System.Windows;
using System.Windows.Automation.Peers;

namespace PhoneWebcam.App.Controls;

/// <summary>Shows an element to screen readers under its AutomationProperties.Name.</summary>
public sealed class NamedPeer(FrameworkElement owner, AutomationControlType kind) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => kind;

    protected override string GetClassNameCore() => Owner.GetType().Name;
}
