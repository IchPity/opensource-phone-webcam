using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>
/// How the phone lies and how its picture is turned and fitted, see "Position of the phone" in protocol/PROTOCOL.md.
/// Everything is described the way the user sees the phone when looking into the camera. With a camera on the back,
/// this is the mirror image of what the protocol describes, which looks at the screen.
/// </summary>
public sealed class PositionViewModel : Observable
{
    /// <summary>The fixed orientations in the sense of the protocol, by quarter turns of the phone.</summary>
    private static readonly Orientation[] FixedOrientations =
        [Core.Orientation.Up, Core.Orientation.Right, Core.Orientation.Down, Core.Orientation.Left];

    private readonly Texts _texts;
    private double _phoneAngle;
    private double _lean;
    private double _rotation = 90;
    private bool _isBack = true;
    private bool _isFlat;
    private bool _hasSensor;
    private bool _isLeaning;
    private bool _isMirrored;
    private double _measuredAngle;
    private double _detectedAngle;
    private string _message = "";
    private bool _needsAnswer;

    public PositionViewModel(IWebcamClient client, UiThread ui, Texts texts)
    {
        _texts = texts;
        Orientation = new(ui, Core.Orientation.Auto, value => client.ChangeSettings(new() { Orientation = value }));
        Tilt = new(ui, 0, value => client.ChangeSettings(new() { Tilt = value }), (a, b) => Math.Abs(a - b) < 0.05);
        Framing = new(ui, Core.Framing.Fill, value => client.ChangeSettings(new() { Framing = value }));
        Top = new(this, 0);
        Right = new(this, 90);
        Bottom = new(this, 180);
        Left = new(this, 270);
        Orientation.PropertyChanged += (_, _) => Refresh();
        Tilt.PropertyChanged += (_, _) => Refresh();
        Framing.PropertyChanged += (_, _) => Refresh();
        ResetTilt = new Command(() => Tilt.Value = 0);
    }

    public RemoteValue<Orientation> Orientation { get; }

    public RemoteValue<double> Tilt { get; }

    public RemoteValue<Framing> Framing { get; }

    /// <summary>The four fixed positions, each at the place on the dial to which the top edge of the phone points.</summary>
    public PositionPlace Top { get; }

    public PositionPlace Right { get; }

    public PositionPlace Bottom { get; }

    public PositionPlace Left { get; }

    public Command ResetTilt { get; }

    public bool HasSensor
    {
        get => _hasSensor;
        private set => Set(ref _hasSensor, value);
    }

    /// <summary>The camera in use is on the back, so the user sees the back of the phone.</summary>
    public bool IsBack
    {
        get => _isBack;
        private set => Set(ref _isBack, value);
    }

    public bool IsFlat
    {
        get => _isFlat;
        private set => Set(ref _isFlat, value);
    }

    /// <summary>Clockwise rotation of the phone as the user sees it. Never jumps by a full turn, so that it can be animated.</summary>
    public double PhoneAngle
    {
        get => _phoneAngle;
        private set => Set(ref _phoneAngle, value);
    }

    /// <summary>How far the picture is from upright, clockwise.</summary>
    public double Lean
    {
        get => _lean;
        private set => Set(ref _lean, value);
    }

    /// <summary>Clockwise rotation of the sideways camera picture in the output.</summary>
    public double Rotation
    {
        get => _rotation;
        private set => Set(ref _rotation, value);
    }

    public bool IsAutomatic
    {
        get => Orientation.Value == Core.Orientation.Auto;
        set => Choose(Core.Orientation.Auto, value);
    }

    public bool IsLevel
    {
        get => Orientation.Value == Core.Orientation.Level;
        set => Choose(Core.Orientation.Level, value);
    }

    /// <summary>One of the four places on the dial is chosen. Setting it keeps the place that is in effect right now.</summary>
    public bool IsFixed
    {
        get => FixedAngle(Orientation.Value) is not null;
        set
        {
            if (value && !IsFixed)
            {
                Orientation.Value = FixedOrientations[(int)(_detectedAngle / 90)];
            }
        }
    }

    public bool IsFill
    {
        get => Framing.Value == Core.Framing.Fill;
        set => Choose(Core.Framing.Fill, value);
    }

    public bool IsFit
    {
        get => Framing.Value == Core.Framing.Fit;
        set => Choose(Core.Framing.Fit, value);
    }

    public bool IsBlur
    {
        get => Framing.Value == Core.Framing.Blur;
        set => Choose(Core.Framing.Blur, value);
    }

    public string FramingHint => _texts[$"Framing_{Framing.Value}_Hint"];

    /// <summary>For the slider: clockwise as the user sees it, in half degrees, and 0 is easy to hit.</summary>
    public double TiltPosition
    {
        get => AsSeen(Tilt.Value);
        set
        {
            var isNearZero = Math.Abs(value) < 1.5 && Math.Abs(value - TiltPosition) < 1.5 && Math.Abs(value) < Math.Abs(TiltPosition);
            Tilt.Value = AsSeen(isNearZero ? 0 : Math.Round(value * 2) / 2);
        }
    }

    public string TiltText => string.Create(_texts.Culture, $"{TiltPosition:0.#}°").Replace('-', '\u2212');

    public bool IsTilted => Tilt.Value != 0;

    /// <summary>What is in effect, or what the user should do.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>The phone cannot tell its position, so the user has to.</summary>
    public bool NeedsAnswer
    {
        get => _needsAnswer;
        private set => Set(ref _needsAnswer, value);
    }

    public void Update(ClientState state)
    {
        if (state.Settings is not { } settings)
        {
            return;
        }

        HasSensor = state.HasOrientationSensor;
        IsBack = state.Cameras.FirstOrDefault(camera => camera.Id == settings.Camera)?.Facing != Facing.Front;
        _isMirrored = settings.Mirror;
        if (state.PhoneStatus is { } status)
        {
            // While the phone lies flat, the last angle stays in effect.
            IsFlat = status.Position == Position.Flat;
            _measuredAngle = status.Angle ?? _measuredAngle;
            _detectedAngle = status.Position <= Position.Left ? (int)status.Position * 90 : _detectedAngle;
        }

        Orientation.Update(settings.Orientation);
        Tilt.Update(settings.Tilt);
        Framing.Update(settings.Framing);
        Refresh();
    }

    /// <summary>Works out everything that follows from the settings and the measured position.</summary>
    public void Refresh()
    {
        var isMeasured = HasSensor && !IsFlat;
        var fixedAngle = FixedAngle(Orientation.Value);
        var usedAngle = fixedAngle ?? (IsLevel ? _measuredAngle : _detectedAngle);
        var realAngle = isMeasured ? _measuredAngle : usedAngle;

        var side = IsBack ? 1 : -1;
        PhoneAngle += ShortWay(-side * realAngle - PhoneAngle);
        Rotation = 90 + side * usedAngle + Tilt.Value;
        Lean = AsSeen(ShortWay(side * (usedAngle - realAngle) + Tilt.Value));

        // Two limits, so that the hint does not flicker.
        _isLeaning = IsAutomatic && Math.Abs(ShortWay(realAngle - usedAngle)) > (_isLeaning ? 4 : 7);

        foreach (var place in new[] { Top, Right, Bottom, Left })
        {
            place.Refresh(isDetected: fixedAngle is null && isMeasured && place.PhoneAngle == _detectedAngle);
        }

        NeedsAnswer = fixedAngle is null && !isMeasured;
        Message = Describe(fixedAngle, isMeasured);
        NotifyAll();
    }

    internal string NameOfPlace(double drawnAngle) => _texts[drawnAngle switch
    {
        0 => "Position_Up",
        90 => "Position_PortLeft",
        180 => "Position_Down",
        _ => "Position_PortRight",
    }];

    /// <summary>The orientation in the sense of the protocol for a phone that the user sees at an angle.</summary>
    internal Orientation OrientationAt(double drawnAngle) => FixedOrientations[(int)(FromOtherSide(drawnAngle) / 90)];

    internal static double? FixedAngle(Orientation orientation) =>
        Array.IndexOf(FixedOrientations, orientation) is >= 0 and var quarter ? quarter * 90 : null;

    private string Describe(double? fixedAngle, bool isMeasured)
    {
        if (fixedAngle is { } angle)
        {
            return isMeasured && _detectedAngle != angle
                ? _texts["Position_FixedDiffers"]
                : _texts.Format("Position_Fixed", NameSeenByUser(angle));
        }

        if (!isMeasured)
        {
            return _texts[HasSensor ? "Position_Flat" : "Position_NoSensor"];
        }

        if (IsLevel)
        {
            return _texts["Position_LevelNow"];
        }

        return _isLeaning
            ? _texts["Position_Leaning"]
            : _texts.Format("Position_Now", NameSeenByUser(_detectedAngle));
    }

    private string NameSeenByUser(double phoneAngle) => NameOfPlace(FromOtherSide(phoneAngle));

    /// <summary>Converts between looking at the screen, like the protocol, and looking into the camera, like the user.</summary>
    private double FromOtherSide(double angle) => IsBack ? (360 - angle) % 360 : angle;

    /// <summary>The phone mirrors last, so everything turns the other way in a mirrored picture. 0 stays 0 and never becomes -0.</summary>
    private double AsSeen(double degrees) => _isMirrored ? 0 - degrees : degrees;

    private void Choose(Orientation orientation, bool isChosen)
    {
        if (isChosen)
        {
            Orientation.Value = orientation;
        }
    }

    private void Choose(Framing framing, bool isChosen)
    {
        if (isChosen)
        {
            Framing.Value = framing;
        }
    }

    /// <summary>The same angle between -180 and 180 degrees.</summary>
    private static double ShortWay(double degrees) => ((degrees + 180) % 360 + 360) % 360 - 180;
}

/// <summary>One of the four phones on the dial.</summary>
/// <param name="owner">Knows from which side the user looks at the phone.</param>
/// <param name="drawnAngle">Clockwise rotation of the phone as it is drawn.</param>
public sealed class PositionPlace(PositionViewModel owner, double drawnAngle) : Observable
{
    private bool _isDetected;

    public double DrawnAngle => drawnAngle;

    public string Name => owner.NameOfPlace(drawnAngle);

    /// <summary>The rotation of the phone in the sense of the protocol.</summary>
    public double PhoneAngle => PositionViewModel.FixedAngle(Orientation)!.Value;

    /// <summary>Set to true when the user picks this position.</summary>
    public bool IsSelected
    {
        get => owner.Orientation.Value == Orientation;
        set
        {
            if (value)
            {
                owner.Orientation.Value = Orientation;
            }
        }
    }

    /// <summary>The phone lies like this right now, and the picture follows automatically.</summary>
    public bool IsDetected
    {
        get => _isDetected;
        private set => Set(ref _isDetected, value);
    }

    private Orientation Orientation => owner.OrientationAt(drawnAngle);

    internal void Refresh(bool isDetected)
    {
        IsDetected = isDetected;
        NotifyAll();
    }
}
