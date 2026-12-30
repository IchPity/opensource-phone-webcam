using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// Lets screen readers read an element whenever its text changes or appears. For this, WPF only has
/// AutomationProperties.LiveSetting and leaves it to the program to say when something has changed.
/// </summary>
public static class Announce
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Announce), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(UIElement element) => (string?)element.GetValue(TextProperty);

    /// <summary>The text whose changes count. What is read is the automation name of the element.</summary>
    public static void SetText(UIElement element, string? value) => element.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var element = (UIElement)sender;
        if (e.OldValue is null)
        {
            element.IsVisibleChanged += (_, _) => Tell(element);
        }

        if (AutomationProperties.GetLiveSetting(element) == AutomationLiveSetting.Off)
        {
            AutomationProperties.SetLiveSetting(element, AutomationLiveSetting.Polite);
        }

        Tell(element);
    }

    /// <summary>Waits until all other changes have reached the element, too.</summary>
    private static void Tell(UIElement element) => element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (element.IsVisible && !string.IsNullOrEmpty(GetText(element)) && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    });
}
