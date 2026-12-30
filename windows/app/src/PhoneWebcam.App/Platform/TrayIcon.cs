using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;
using Application = System.Windows.Application;

namespace PhoneWebcam.App.Platform;

/// <summary>The icon next to the clock.</summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>Windows does not take more.</summary>
    private const int LongestTip = 127;

    private readonly Dictionary<TrayState, Icon> _icons = new()
    {
        [TrayState.Off] = Load("tray-off"),
        [TrayState.Ready] = Load("tray"),
        [TrayState.Live] = Load("tray-live"),
    };

    private readonly TrayViewModel _model;
    private readonly TrayMenu _menu;
    private readonly NotifyIcon _icon = new();

    public TrayIcon(TrayViewModel model)
    {
        _model = model;
        _menu = new TrayMenu { DataContext = model };
        _icon.MouseClick += OnClick;
        model.PropertyChanged += OnModelChanged;
        Update();
        _icon.Visible = true;
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _icon.Dispose();
        foreach (var icon in _icons.Values)
        {
            icon.Dispose();
        }
    }

    private static Icon Load(string name)
    {
        var file = Application.GetResourceStream(new Uri($"/PhoneWebcam;component/Look/{name}.ico", UriKind.Relative));
        using var stream = file.Stream;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        var icon = _icons[_model.State];
        if (_icon.Icon != icon)
        {
            _icon.Icon = icon;
        }

        var tip = _model.Tip.Length <= LongestTip ? _model.Tip : _model.Tip[..(LongestTip - 1)] + "…";
        if (_icon.Text != tip)
        {
            _icon.Text = tip;
        }
    }

    private void OnClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _model.Open.Execute(null);
        }
        else if (e.Button == MouseButtons.Right)
        {
            _menu.IsOpen = true;
        }
    }
}
