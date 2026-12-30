using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>One step of an instruction, with its number. The content is a text.</summary>
public sealed class Step : ContentControl
{
    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(nameof(Number), typeof(int), typeof(Step));

    public static readonly DependencyProperty IsDoneProperty = DependencyProperty.Register(nameof(IsDone), typeof(bool), typeof(Step));

    public int Number
    {
        get => (int)GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    /// <summary>Shows a check mark instead of the number.</summary>
    public bool IsDone
    {
        get => (bool)GetValue(IsDoneProperty);
        set => SetValue(IsDoneProperty, value);
    }
}
