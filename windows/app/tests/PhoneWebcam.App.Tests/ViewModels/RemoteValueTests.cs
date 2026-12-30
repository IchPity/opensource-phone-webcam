using Microsoft.Extensions.Time.Testing;
using PhoneWebcam.App.ViewModels;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class RemoteValueTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly List<int> _sent = [];
    private readonly RemoteValue<int> _value;

    public RemoteValueTests() => _value = new(new UiThread(action => action(), _time), 0, _sent.Add);

    [Fact]
    public void Slider_sends_at_a_steady_rate_and_never_forgets_the_last_value()
    {
        for (var i = 1; i <= 100; i++)
        {
            _value.Value = i;
            _time.Advance(TimeSpan.FromMilliseconds(5));
        }

        _time.Advance(RemoteValue<int>.SendInterval);

        Assert.Equal(1, _sent[0]);
        Assert.Equal(100, _sent[^1]);
        Assert.InRange(_sent.Count, 5, 12);
    }

    [Fact]
    public void Late_answers_of_the_phone_do_not_move_the_slider_back()
    {
        _value.Value = 1;
        _value.Value = 2;

        _value.Update(1);
        Assert.Equal(2, _value.Value);

        _value.Update(2);
        Assert.Equal(2, _value.Value);
    }

    [Fact]
    public void Phone_has_the_last_word_if_it_does_not_accept_a_change()
    {
        _value.Value = 9;
        _value.Update(5);
        Assert.Equal(9, _value.Value);

        _time.Advance(RemoteValue<int>.Patience);

        Assert.Equal(5, _value.Value);
    }

    [Fact]
    public void Changes_made_on_the_phone_show_up_at_once_and_are_not_sent_back()
    {
        _value.Update(7);

        Assert.Equal(7, _value.Value);
        Assert.Empty(_sent);
    }
}
