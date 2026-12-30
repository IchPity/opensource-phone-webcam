using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.Tests.Platform;

public sealed class SingleInstanceTests
{
    private readonly string _name = $"PhoneWebcam.Tests.{Guid.NewGuid():N}";

    [Fact]
    public void Starting_again_shows_the_window_of_the_first_one()
    {
        using var first = SingleInstance.Start(_name, showOther: true);
        var timesShown = 0;
        first!.Listen(() => Interlocked.Increment(ref timesShown));

        Assert.False(new Other(_name, showOther: true).IsRunning);
        Assert.False(new Other(_name, showOther: true).IsRunning);

        Assert.Equal(2, timesShown);
    }

    [Fact]
    public void Starting_again_in_the_background_shows_nothing()
    {
        using var first = SingleInstance.Start(_name, showOther: true);
        var wasShown = false;
        first!.Listen(() => wasShown = true);

        Assert.False(new Other(_name, showOther: false).IsRunning);

        Assert.False(wasShown);
    }

    [Fact]
    public void Starting_again_while_the_first_one_ends_takes_its_place()
    {
        var first = SingleInstance.Start(_name, showOther: true)!;
        var second = new Other(_name, showOther: true);
        using (var asked = EventWaitHandle.OpenExisting($@"Local\{_name}.Asked"))
        {
            // Nobody answers the second one, because the first one does not listen any more.
            asked.WaitOne();
        }

        first.Dispose();

        Assert.True(second.IsRunning);
    }

    [Fact]
    public void Starting_again_after_a_crash_works()
    {
        // A thread that ends without giving the mutex back leaves it like a process that has crashed.
        var crashing = new Thread(() => SingleInstance.Start(_name, showOther: true));
        crashing.Start();
        crashing.Join();

        Assert.True(new Other(_name, showOther: true).IsRunning);
    }

    /// <summary>
    /// Starts the program again, on a thread of its own, because the first one belongs to the thread of the test.
    /// </summary>
    private sealed class Other
    {
        private readonly Thread _thread;
        private bool _isRunning;

        public Other(string name, bool showOther)
        {
            _thread = new Thread(() =>
            {
                using var instance = SingleInstance.Start(name, showOther);
                _isRunning = instance is not null;
            });
            _thread.Start();
        }

        /// <summary>True if it runs itself, false if it leaves the work to the first one.</summary>
        public bool IsRunning
        {
            get
            {
                _thread.Join();
                return _isRunning;
            }
        }
    }
}
