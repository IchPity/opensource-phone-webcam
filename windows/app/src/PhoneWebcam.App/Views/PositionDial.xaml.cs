using System.Windows.Controls;
using System.Windows.Input;

namespace PhoneWebcam.App.Views;

/// <summary>
/// The phone as it lies right now, surrounded by the four positions it can be fixed to.
/// The arrow keys pick the position in their direction.
/// </summary>
public partial class PositionDial : UserControl
{
    public PositionDial() => InitializeComponent();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var place = e.Key switch
        {
            Key.Up => TopPlace,
            Key.Right => RightPlace,
            Key.Down => BottomPlace,
            Key.Left => LeftPlace,
            _ => null,
        };
        if (place is not null)
        {
            place.Focus();
            place.IsChecked = true;
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }
}
