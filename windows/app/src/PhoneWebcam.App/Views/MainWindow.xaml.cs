using System.ComponentModel;
using System.Windows;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;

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

    /// <summary>Pictures are only drawn, and the camera of the phone only runs for them, while somebody can see them.</summary>
    private void UpdatePreview()
    {
        var isVisible = IsVisible && WindowState != WindowState.Minimized && _model.Page == Page.Camera;
        CameraPage.Preview.IsActive = isVisible;
        _model.SetPreviewVisible(isVisible);
    }
}
