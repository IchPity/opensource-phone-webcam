using System.Windows;
using System.Windows.Media.Animation;

namespace PhoneWebcam.App;

/// <summary>Holds the resources. What happens at the start is in <see cref="Program"/>.</summary>
public partial class App : Application
{
    static App()
    {
        // As many as the preview shows. Animations would follow the screen otherwise, which can be 144 or more.
        const int picturesPerSecond = 30;
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(picturesPerSecond));
    }
}
