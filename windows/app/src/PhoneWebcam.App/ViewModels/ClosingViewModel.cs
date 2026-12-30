using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.ViewModels;

/// <summary>
/// What happens when the window is closed: the program keeps running next to the clock, or it ends.
/// The first time, it asks.
/// </summary>
public sealed class ClosingViewModel : Observable
{
    private readonly SettingsStore _store;
    private readonly IDesktop _desktop;
    private bool _isOpen;
    private bool _isRemembered = true;

    public ClosingViewModel(SettingsStore store, IDesktop desktop)
    {
        (_store, _desktop) = (store, desktop);
        Keep = new Command(() => Answer(true));
        Exit = new Command(() => Answer(false));
        Cancel = new Command(() => IsOpen = false);
    }

    /// <summary>The question is on the screen.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    public bool IsRemembered
    {
        get => _isRemembered;
        set => Set(ref _isRemembered, value);
    }

    public Command Keep { get; }

    public Command Exit { get; }

    public Command Cancel { get; }

    /// <summary>The user wants to close the window.</summary>
    public void Close()
    {
        if (_store.Current.KeepRunning is { } keepRunning)
        {
            Do(keepRunning);
        }
        else
        {
            IsOpen = true;
        }
    }

    private void Answer(bool keepRunning)
    {
        IsOpen = false;
        if (IsRemembered)
        {
            _store.Change(settings => settings with { KeepRunning = keepRunning });
        }

        Do(keepRunning);
    }

    private void Do(bool keepRunning)
    {
        if (keepRunning)
        {
            _desktop.HideWindow();
        }
        else
        {
            _desktop.Exit();
        }
    }
}
