using System.Windows;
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

        // Not in XAML, where the first value would already raise the event while the window is still being built.
        States.SelectionChanged += (_, _) => ShowState();
        Angle.ValueChanged += (_, _) => TurnPhone();
        Flat.Click += (_, _) => TurnPhone();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Theme.ColorTitleBar(this);
    }

    private void ShowState()
    {
        if (States.SelectedItem is DemoState demo)
        {
            _client.Show(demo.State);
            TurnPhone();
        }
    }

    private void TurnPhone() => _client.TurnPhone(Flat.IsChecked == true ? null : Angle.Value % 360);
}
