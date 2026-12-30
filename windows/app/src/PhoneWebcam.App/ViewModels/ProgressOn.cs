namespace PhoneWebcam.App.ViewModels;

/// <summary>Brings the progress of a download to the user interface.</summary>
internal sealed class ProgressOn(UiThread ui, Action<double> show) : IProgress<double>
{
    public void Report(double value) => ui.Post(() => show(value));
}
