using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private bool _isLocked;

    public MainWindow(MainViewModel model, IWebcamClient client)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        client.PictureReady += CameraPage.Preview.OnPictureReady;
        CameraPage.Preview.PictureShown += model.OnPictureShown;
        IsVisibleChanged += (_, _) => UpdatePreview();
        StateChanged += (_, _) => UpdatePreview();
        model.PropertyChanged += OnModelChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        base.OnClosed(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Theme.ColorTitleBar(this);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Page))
        {
            UpdatePreview();
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        _isLocked = e.Reason switch
        {
            SessionSwitchReason.SessionLock => true,
            SessionSwitchReason.SessionUnlock => false,
            _ => _isLocked,
        };
        UpdatePreview();
    });

    /// <summary>Pictures are only drawn, and the camera of the phone only runs for them, while somebody can see them.</summary>
    private void UpdatePreview()
    {
        var isVisible = IsVisible && !_isLocked && WindowState != WindowState.Minimized && _model.Page == Page.Camera;
        CameraPage.Preview.IsActive = isVisible;
        _model.SetPreviewVisible(isVisible);
    }
}
