using System.Windows;
using System.Windows.Controls;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.Text;

namespace PhoneWebcam.App.Demo;

/// <summary>Decides what happens to the simulated phone.</summary>
public partial class DemoWindow : Window
{
    private readonly FakeWebcamClient _client;

    public DemoWindow(FakeWebcamClient client)
    {
        _client = client;
        InitializeComponent();
        States.ItemsSource = DemoStates.All(Texts.Current).ToList();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Theme.ColorTitleBar(this);
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        if (States.SelectedItem is DemoState demo)
        {
            _client.Show(demo.State);
        }
    }

    private void OnTurned(object sender, RoutedEventArgs e) => _client.TurnPhone(Flat.IsChecked == true ? null : Angle.Value % 360);
}
