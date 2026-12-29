using System.Windows.Media;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>What the user can set on the camera of the phone. Only offers what the camera can do.</summary>
public sealed class CameraViewModel : Observable
{
    private readonly Texts _texts;
    private IReadOnlyList<CameraInfo> _cameras = [];
    private CameraInfo? _camera;

    public CameraViewModel(IWebcamClient client, UiThread ui, Texts texts)
    {
        _texts = texts;
        CameraId = new(ui, "", value => client.ChangeSettings(new() { Camera = value }));
        Quality = new(ui, ViewModels.Quality.Default, value =>
            client.ChangeSettings(new() { Width = value.Width, Height = value.Height, Fps = value.Fps }));
        Zoom = new(ui, 1, value => client.ChangeSettings(new() { Zoom = value }), (a, b) => Math.Abs(a - b) < 0.02);
        Exposure = new(ui, 0, value => client.ChangeSettings(new() { Exposure = value }), (a, b) => Math.Abs(a - b) < 0.05);
        Torch = new(ui, false, value => client.ChangeSettings(new() { Torch = value }));
        Mirror = new(ui, false, value => client.ChangeSettings(new() { Mirror = value }));
        Focus = new(ui, Core.Focus.Auto, value => client.ChangeSettings(new() { Focus = value }));

        Cameras = new(id => CameraId.Value = id);
        Sizes = new(size => Quality.Value = Closest(size, Quality.Value.Fps));
        FrameRates = new(fps => Quality.Value = Quality.Value with { Fps = fps });

        CameraId.PropertyChanged += (_, _) => Refresh();
        Quality.PropertyChanged += (_, _) => Refresh();
        Zoom.PropertyChanged += (_, _) => Refresh();
        Exposure.PropertyChanged += (_, _) => Refresh();
        Focus.PropertyChanged += (_, _) => Refresh();
        ResetZoom = new Command(() => Zoom.Value = 1);
        ResetExposure = new Command(() => Exposure.Value = 0);
    }

    public RemoteValue<string> CameraId { get; }

    public RemoteValue<Quality> Quality { get; }

    public RemoteValue<double> Zoom { get; }

    /// <summary>In EV, the unit of photographers: one step is twice the light.</summary>
    public RemoteValue<double> Exposure { get; }

    public RemoteValue<bool> Torch { get; }

    public RemoteValue<bool> Mirror { get; }

    public RemoteValue<Focus> Focus { get; }

    public ChoiceList<string> Cameras { get; }

    public ChoiceList<(int Width, int Height)> Sizes { get; }

    public ChoiceList<int> FrameRates { get; }

    public Command ResetZoom { get; }

    public Command ResetExposure { get; }

    public string QualityText => _texts.Format(
        "Picture_Mode", ViewModels.Quality.NameOf(Quality.Value.Width, Quality.Value.Height), Quality.Value.Fps);

    public bool CanChangeQuality => Sizes.HasAlternatives || FrameRates.HasAlternatives;

    public bool CanZoom => _camera is { Zoom: var zoom } && zoom.Max > zoom.Min;

    // The slider moves in powers of two, so that every step feels equally large.

    public double ZoomMinimum => CanZoom ? Math.Log2(_camera!.Zoom.Min) : 0;

    public double ZoomMaximum => CanZoom ? Math.Log2(_camera!.Zoom.Max) : 1;

    public double ZoomPosition
    {
        get => Math.Log2(Zoom.Value);
        set
        {
            // The slider also writes when its limits change, which is not a wish of the user.
            if (CanZoom && Math.Abs(value - ZoomPosition) > 0.001)
            {
                Zoom.Value = Math.Abs(value) < 0.05 ? 1 : Math.Round(Math.Pow(2, value), 2);
            }
        }
    }

    /// <summary>Marks at 1x, 2x, 4x and so on.</summary>
    public DoubleCollection ZoomMarks { get; } = [0, 1, 2, 3, 4, 5, 6];

    public string ZoomText => string.Create(_texts.Culture, $"{Zoom.Value:0.0}×");

    public bool IsZoomed => Zoom.Value != 1;

    public bool CanChangeExposure => _camera is { Exposure: var exposure } && exposure.Max > exposure.Min;

    public double ExposureMinimum => CanChangeExposure ? _camera!.Exposure.Min : -1;

    public double ExposureMaximum => CanChangeExposure ? _camera!.Exposure.Max : 1;

    public double ExposureStep => CanChangeExposure && _camera!.Exposure.Step > 0 ? _camera.Exposure.Step : 0.1;

    public double ExposurePosition
    {
        get => Exposure.Value;
        set
        {
            var rounded = Math.Round(value / ExposureStep) * ExposureStep;
            if (CanChangeExposure && Math.Abs(rounded - Exposure.Value) > ExposureStep / 2)
            {
                Exposure.Value = Math.Abs(rounded) < ExposureStep / 2 ? 0 : rounded;
            }
        }
    }

    /// <summary>Marks at every full step, like the exposure scale of a camera.</summary>
    public DoubleCollection ExposureMarks { get; } = [-4, -3, -2, -1, 0, 1, 2, 3, 4];

    public string ExposureText => Exposure.Value.ToString("+0.0;\u22120.0;0", _texts.Culture);

    public bool IsExposureChanged => Exposure.Value != 0;

    public bool HasTorch => _camera?.Torch == true;

    public bool IsFocusLocked
    {
        get => Focus.Value == Core.Focus.Locked;
        set => Focus.Value = value ? Core.Focus.Locked : Core.Focus.Auto;
    }

    public void Update(ClientState state)
    {
        if (state.Settings is not { } settings || state.Cameras.Count == 0)
        {
            return;
        }

        _cameras = state.Cameras;
        CameraId.Update(settings.Camera);
        Refresh();
        Quality.Update(new(settings.Width, settings.Height, settings.Fps));
        Zoom.Update(settings.Zoom);
        Exposure.Update(settings.Exposure);
        Torch.Update(settings.Torch);
        Mirror.Update(settings.Mirror);
        Focus.Update(settings.Focus);
    }

    public void Refresh()
    {
        if (_cameras.Count == 0)
        {
            return;
        }

        _camera = _cameras.FirstOrDefault(camera => camera.Id == CameraId.Value) ?? _cameras[0];
        Cameras.Offer(_cameras.Select(camera => (camera.Id, NameOf(camera), _texts[$"Camera_{camera.Kind}_Hint"])));
        Cameras.Select(_camera.Id);

        Sizes.Offer(_camera.Modes.Select(mode =>
            ((mode.Width, mode.Height), ViewModels.Quality.NameOf(mode.Width, mode.Height), $"{mode.Width} × {mode.Height}")));
        Sizes.Select((Quality.Value.Width, Quality.Value.Height));
        FrameRates.Offer(FrameRatesFor((Quality.Value.Width, Quality.Value.Height)).Select(fps => (fps, $"{fps}", "")));
        FrameRates.Select(Quality.Value.Fps);
        NotifyAll();
    }

    /// <summary>Cameras of the same kind are numbered.</summary>
    private string NameOf(CameraInfo camera)
    {
        var name = _texts[$"Camera_{camera.Kind}"];
        var sameKind = _cameras.Where(other => other.Kind == camera.Kind).ToList();
        return sameKind.Count > 1 ? $"{name} {sameKind.IndexOf(camera) + 1}" : name;
    }

    private Quality Closest((int Width, int Height) size, int fps) =>
        new(size.Width, size.Height, FrameRatesFor(size).DefaultIfEmpty(fps).MinBy(other => Math.Abs(other - fps)));

    private IReadOnlyList<int> FrameRatesFor((int Width, int Height) size) =>
        _camera?.Modes.FirstOrDefault(mode => (mode.Width, mode.Height) == size)?.Fps ?? [];
}
