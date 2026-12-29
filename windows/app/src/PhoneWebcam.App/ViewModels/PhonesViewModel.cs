using System.Collections.ObjectModel;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>The list of phones and the field for an address.</summary>
public sealed class PhonesViewModel : Observable
{
    private readonly Texts _texts;
    private string _address = "";
    private bool _isAddressWrong;

    public PhonesViewModel(MainViewModel main, IWebcamClient client, Texts texts)
    {
        _texts = texts;
        Client = client;
        Main = main;
        ConnectToAddress = new Command(() =>
        {
            IsAddressWrong = !main.ConnectToAddress(Address.Trim());
        });
    }

    public ObservableCollection<PhoneItem> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;

    public string Address
    {
        get => _address;
        set
        {
            Set(ref _address, value);
            IsAddressWrong = false;
        }
    }

    public bool IsAddressWrong
    {
        get => _isAddressWrong;
        private set => Set(ref _isAddressWrong, value);
    }

    public Command ConnectToAddress { get; }

    internal MainViewModel Main { get; }

    internal IWebcamClient Client { get; }

    /// <summary>Changes the existing items instead of replacing them, so that the keyboard focus stays where it is.</summary>
    public void Update(ClientState state)
    {
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (state.Phones.All(phone => phone.Id != Items[i].Id))
            {
                Items.RemoveAt(i);
            }
        }

        for (var i = 0; i < state.Phones.Count; i++)
        {
            var phone = state.Phones[i];
            var item = Items.FirstOrDefault(item => item.Id == phone.Id);
            if (item is null)
            {
                item = new PhoneItem(this, phone.Id);
                Items.Insert(i, item);
            }
            else if (Items.IndexOf(item) != i)
            {
                Items.Move(Items.IndexOf(item), i);
            }

            item.Update(phone, state.Connection, _texts);
        }

        Notify(nameof(IsEmpty));
    }
}

public sealed class PhoneItem : Observable
{
    private string _name = "";
    private string _model = "";
    private string _status = "";
    private string _forgetQuestion = "";
    private string _forgetName = "";
    private Link? _link;
    private bool _isConnected;
    private bool _isBusy;
    private bool _canConnect;
    private bool _isNew;
    private bool _needsAttention;
    private bool _isAskingToForget;

    public PhoneItem(PhonesViewModel owner, string id)
    {
        Id = id;
        Connect = new Command(() => owner.Main.Connect(id));
        Disconnect = new Command(owner.Client.Disconnect);
        AskToForget = new Command(() => IsAskingToForget = true);
        KeepPhone = new Command(() => IsAskingToForget = false);
        Forget = new Command(() => owner.Client.ForgetPhone(id));
    }

    public string Id { get; }

    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    /// <summary>Empty if it says nothing new.</summary>
    public string Model
    {
        get => _model;
        private set => Set(ref _model, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public Link? Link
    {
        get => _link;
        private set => Set(ref _link, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set => Set(ref _isConnected, value);
    }

    /// <summary>Connecting, pairing or reconnecting.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    public bool CanConnect
    {
        get => _canConnect;
        private set => Set(ref _canConnect, value);
    }

    /// <summary>Not paired yet.</summary>
    public bool IsNew
    {
        get => _isNew;
        private set => Set(ref _isNew, value);
    }

    /// <summary>The user has to do something on the phone.</summary>
    public bool NeedsAttention
    {
        get => _needsAttention;
        private set => Set(ref _needsAttention, value);
    }

    public bool IsAskingToForget
    {
        get => _isAskingToForget;
        private set => Set(ref _isAskingToForget, value);
    }

    public string ForgetQuestion
    {
        get => _forgetQuestion;
        private set => Set(ref _forgetQuestion, value);
    }

    public string ForgetName
    {
        get => _forgetName;
        private set => Set(ref _forgetName, value);
    }

    public Command Connect { get; }

    public Command Disconnect { get; }

    public Command AskToForget { get; }

    public Command KeepPhone { get; }

    public Command Forget { get; }

    public void Update(Phone phone, Connection connection, Texts texts)
    {
        var isThis = connection.PhoneId == phone.Id;
        var route = phone.Routes.FirstOrDefault();
        IsConnected = isThis && connection.Phase is ConnectionPhase.Connected or ConnectionPhase.Streaming;
        IsBusy = isThis && connection.Phase is ConnectionPhase.Connecting or ConnectionPhase.Pairing or ConnectionPhase.Reconnecting;
        Link = IsConnected ? connection.Link : route?.Link;
        CanConnect = !IsConnected && !IsBusy && route?.State == RouteState.Ready;
        IsNew = !phone.IsPaired;
        NeedsAttention = !IsConnected && !IsBusy && route is { State: not RouteState.Ready };
        Name = Notice.NameOf(phone, texts);
        Model = phone.Model is { } model && !model.EndsWith(phone.Name, StringComparison.OrdinalIgnoreCase) ? model : "";
        ForgetQuestion = texts.Format("Phones_Forget_Question", Name);
        ForgetName = texts.Format("Phones_Forget_Name", Name);
        Status = this switch
        {
            { IsConnected: true } => texts[$"Phones_Connected_{Link}"],
            { IsBusy: true } => texts[$"Path_{connection.Phase}"],
            _ => route switch
            {
                null => texts["Phones_Away"],
                { State: RouteState.Ready } => texts[$"Phones_Ready_{route.Link}"],
                _ => texts.Format($"Route_{route.State}_Text", Name),
            },
        };
    }
}
