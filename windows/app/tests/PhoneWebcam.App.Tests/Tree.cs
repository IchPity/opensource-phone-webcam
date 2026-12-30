using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace PhoneWebcam.App.Tests;

/// <summary>What is inside a window, for the tests and for screen readers.</summary>
internal static class Tree
{
    public static IEnumerable<DependencyObject> Below(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var other in Below(child))
            {
                yield return other;
            }
        }
    }

    public static T Find<T>(DependencyObject parent)
        where T : DependencyObject => Below(parent).OfType<T>().First();

    /// <summary>Everything a screen reader finds on the screen right now.</summary>
    public static IEnumerable<AutomationPeer> SeenByScreenReaders(FrameworkElement parent) =>
        Below(new FrameworkElementAutomationPeer(parent));

    private static IEnumerable<AutomationPeer> Below(AutomationPeer parent)
    {
        parent.ResetChildrenCache();
        foreach (var child in parent.GetChildren() ?? [])
        {
            yield return child;
            foreach (var other in Below(child))
            {
                yield return other;
            }
        }
    }
}
