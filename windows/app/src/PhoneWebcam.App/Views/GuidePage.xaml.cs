using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Views;

/// <summary>Leads from nothing to the first picture.</summary>
public partial class GuidePage : UserControl
{
    /// <summary>Marks a step as done.</summary>
    public static readonly DependencyProperty IsDoneProperty =
        DependencyProperty.RegisterAttached("IsDone", typeof(bool), typeof(GuidePage));

    public GuidePage() => InitializeComponent();

    public static bool GetIsDone(DependencyObject step) => (bool)step.GetValue(IsDoneProperty);

    public static void SetIsDone(DependencyObject step, bool value) => step.SetValue(IsDoneProperty, value);
}
