using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>
/// Asks whether the phone shows the same number. An answer belongs to the number it was given for: a click that was
/// aimed at something else, or at the number before, must never confirm a number that nobody has compared.
/// </summary>
public sealed class PairingViewModel : Observable
{
    /// <summary>Nobody can compare a number faster than this. Answers before that do not count.</summary>
    public static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(1);

    private readonly UiThread _ui;
    private readonly Texts _texts;
    private readonly ITimer _reading;
    private DateTimeOffset _readFrom;
    private PairingPrompt? _prompt;
    private bool _isNewCode;
    private bool _isConfirmed;

    public PairingViewModel(IWebcamClient client, UiThread ui, Texts texts)
    {
        (_ui, _texts) = (ui, texts);
        _reading = ui.CreateTimer(NotifyAll);
        Confirm = new Command(() =>
        {
            if (AsksHere && CanAnswer)
            {
                _isConfirmed = true;
                client.AnswerPairing(_prompt!, true);
                NotifyAll();
            }
        });
        Reject = new Command(() =>
        {
            if (!CanAnswer)
            {
                return;
            }

            if (_prompt!.ConfirmHere)
            {
                client.AnswerPairing(_prompt, false);
            }
            else
            {
                client.Disconnect();
            }
        });
    }

    public bool IsOpen => _prompt is not null;

    /// <summary>The number has changed while the question was open.</summary>
    public bool IsNewCode => _isNewCode && !_isConfirmed;

    public bool CanAnswer => IsOpen && _ui.Now >= _readFrom + ReadingTime;

    /// <summary>The user has to confirm the number on this PC as well.</summary>
    public bool AsksHere => _prompt is { ConfirmHere: true } && !_isConfirmed;

    public string Title => _texts.Format("Pairing_Title", string.IsNullOrEmpty(_prompt?.PhoneName) ? _texts["Phone_Unnamed"] : _prompt.PhoneName);

    public string Text => _texts[_isConfirmed ? "Pairing_TextConfirmed" : AsksHere ? "Pairing_TextBoth" : "Pairing_TextPhone"];

    /// <summary>In two groups, which are easier to compare.</summary>
    public string Code => _prompt is { Code: { Length: 6 } code } ? $"{code[..3]} {code[3..]}" : _prompt?.Code ?? "";

    /// <summary>For screen readers, which would otherwise read it as one large number.</summary>
    public string SpokenCode => _texts.Format("Pairing_Code", string.Join(' ', (_prompt?.Code ?? "").AsEnumerable()));

    public string RejectText => _texts[_prompt is { ConfirmHere: true } ? "Pairing_No" : "Cancel"];

    public Command Confirm { get; }

    public Command Reject { get; }

    public void Update(ClientState state)
    {
        if (state.Pairing != _prompt)
        {
            _isNewCode = _prompt is not null && state.Pairing is not null;
            _isConfirmed = false;
            _prompt = state.Pairing;
            _readFrom = _ui.Now;
            if (IsOpen)
            {
                _reading.Change(ReadingTime, Timeout.InfiniteTimeSpan);
            }
        }

        NotifyAll();
    }
}
