using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// A list whose items are controls themselves. Screen readers get only these, while an <see cref="ItemsControl"/>
/// puts an item around each of them that is named after its class.
/// </summary>
public sealed class ItemsGroup : ItemsControl
{
    static ItemsGroup() => FocusableProperty.OverrideMetadata(typeof(ItemsGroup), new FrameworkPropertyMetadata(false));

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Group);
}
