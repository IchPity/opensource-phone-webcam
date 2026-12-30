using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using PhoneWebcam.Core.Camera;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Camera;

public sealed class FramePipeServerTests : IAsyncLifetime
{
    private const int Width = 64;
    private const int Height = 32;

    private readonly string _name = $"PhoneWebcam.Tests.{Guid.NewGuid():N}";
    private readonly TemporaryFolder _folder = new();
    private readonly PictureHub _pictures = new();
    private readonly FramePipeServer _server;

    public FramePipeServerTests() => _server = new FramePipeServer(_name, _pictures, new Log(_folder.Path), () => { });

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _server.StopAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task Each_picture_comes_once_and_at_once()
    {
        _server.Start();
        await using var camera = await TestCamera.OpenAsync(_name);
        Publish(1);
        var first = await camera.AskAsync(0, 1000);
        Assert.Equal((Answer.Frame, 1L, Width, Height, Width), (first.Status, first.Sequence, first.Width, first.Height, first.Stride));
        Assert.Equal((2u, 1u), (first.Matrix, first.Range));
        Assert.Equal(Enumerable.Repeat((byte)1, Width * Height * 3 / 2), first.Picture);
        Assert.Equal(Stopwatch.Frequency, first.Time);

        var again = await camera.AskAsync(1, 50);
        Assert.Equal((Answer.NoNewFrame, 0), (again.Status, again.Picture.Length));

        await camera.SendRequestAsync(1, 1000);
        Publish(2);
        var second = await camera.ReadAnswerAsync();
        Assert.Equal((Answer.Frame, 2L, (byte)2), (second.Status, second.Sequence, second.Picture[0]));
    }

    [Fact]
    public async Task A_slow_camera_gets_the_newest_picture()
    {
        _server.Start();
        await using var camera = await TestCamera.OpenAsync(_name);
        for (byte number = 1; number <= 5; number++)
        {
            Publish(number);
        }

        var answer = await camera.AskAsync(0, 0);

        Assert.Equal((5L, (byte)5), (answer.Sequence, answer.Picture[0]));
    }

    [Fact]
    public async Task The_end_of_the_pictures_is_told_at_once()
    {
        _server.Start();
        await using var camera = await TestCamera.OpenAsync(_name);

        // A camera that has just come learns it at once, and then once per waiting time.
        Assert.Equal(Answer.NoPicture, (await camera.AskAsync(0, 1000)).Status);
        var watch = Stopwatch.StartNew();
        Assert.Equal(Answer.NoPicture, (await camera.AskAsync(0, 300)).Status);
        Assert.InRange(watch.ElapsedMilliseconds, 280, 20_000);

        Publish(1);
        Assert.Equal(Answer.Frame, (await camera.AskAsync(0, 1000)).Status);
        await camera.SendRequestAsync(1, 1000);
        _pictures.DropOlderThan(TimeSpan.FromMilliseconds(-1));
        Assert.Equal(Answer.NoPicture, (await camera.ReadAnswerAsync()).Status);
    }

    [Fact]
    public async Task A_stuck_camera_disturbs_nobody()
    {
        _server.Start();
        await using var stuck = await TestCamera.OpenAsync(_name);
        await using var camera = await TestCamera.OpenAsync(_name);
        Publish(1);
        await stuck.SendRequestAsync(0, 1000);

        for (byte number = 2; number < 100; number++)
        {
            Publish(number);
            var answer = await camera.AskAsync(number - 1, 1000);
            Assert.Equal((number, number), (answer.Sequence, answer.Picture[0]));
        }

        // Its picture has not changed in the meantime.
        var late = await stuck.ReadAnswerAsync();
        Assert.Equal(Enumerable.Repeat((byte)late.Sequence, late.Picture.Length), late.Picture);
    }

    [Fact]
    public async Task Programs_that_use_the_camera_are_counted()
    {
        _server.Start();
        await using var first = await TestCamera.OpenAsync(_name);
        await using var second = await TestCamera.OpenAsync(_name);
        second.IsInUse = false;
        await first.AskAsync(0, 0);
        await second.AskAsync(0, 0);
        Assert.Equal(1, _server.Viewers);

        second.IsInUse = true;
        await first.AskAsync(0, 0);
        await second.AskAsync(0, 0);
        Assert.Equal(2, _server.Viewers);

        await first.DisposeAsync();
        while (_server.Viewers != 1)
        {
            await second.AskAsync(0, 10);
        }

        // Whoever does not ask any more does not look either.
        await ReachesAsync(() => _server.Viewers == 0);
    }

    [Fact]
    public async Task Nonsense_ends_the_conversation()
    {
        _server.Start();
        await using var camera = await TestCamera.OpenAsync(_name);

        await camera.Pipe.WriteAsync(new byte[FramePipe.RequestSize], TestContext.Current.CancellationToken);

        Assert.Equal(0, await camera.Pipe.ReadAsync(new byte[1], TestContext.Current.CancellationToken));
        await using var another = await TestCamera.OpenAsync(_name);
        Assert.Equal(Answer.NoPicture, (await another.AskAsync(0, 0)).Status);
    }

    [Fact]
    public async Task Too_many_cameras_are_turned_away()
    {
        _server.Start();
        var cameras = new List<TestCamera>();
        for (var i = 0; i < 16; i++)
        {
            cameras.Add(await TestCamera.OpenAsync(_name));
            await cameras[i].AskAsync(0, 0);
        }

        await using (var tooMany = await TestCamera.OpenAsync(_name))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => tooMany.AskAsync(0, 0));
        }

        foreach (var camera in cameras)
        {
            await camera.DisposeAsync();
        }

        await ReachesAsync(() => _server.Viewers == 0);
        await using var next = await TestCamera.OpenAsync(_name);
        Assert.Equal(Answer.NoPicture, (await next.AskAsync(0, 0)).Status);
    }

    [Fact]
    public async Task A_name_that_is_taken_is_a_problem_until_it_is_free()
    {
        await using (new NamedPipeServerStream(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances))
        {
            _server.Start();
            await ReachesAsync(() => _server.Problem is not null);
        }

        await ReachesAsync(() => _server.Problem is null);
        await using var camera = await TestCamera.OpenAsync(_name);
        Assert.Equal(Answer.NoPicture, (await camera.AskAsync(0, 0)).Status);
    }

    [Fact]
    public async Task Only_the_user_and_the_services_of_windows_have_access()
    {
        _server.Start();
        await using var camera = await TestCamera.OpenAsync(_name);

        var access = camera.Pipe.GetAccessControl();

        const int Everything = 0x1F01FF;
        const int ReadAndWrite = 0x12019B;
        using var user = WindowsIdentity.GetCurrent();
        Assert.True(access.AreAccessRulesProtected);
        Assert.Equal(
            new Dictionary<string, (AccessControlType, int)>
            {
                [user.User!.Value] = (AccessControlType.Allow, Everything),
                [new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null).Value] = (AccessControlType.Allow, ReadAndWrite),
                [new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null).Value] = (AccessControlType.Allow, ReadAndWrite),
            },
            access.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .Cast<PipeAccessRule>()
                .ToDictionary(rule => rule.IdentityReference.Value, rule => (rule.AccessControlType, (int)rule.PipeAccessRights)));
    }

    private static async Task ReachesAsync(Func<bool> condition)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!condition())
        {
            await Task.Delay(10, patience.Token);
        }
    }

    private void Publish(byte number)
    {
        var picture = _pictures.Pool.Rent(Width, Height);
        picture.Bytes.AsSpan().Fill(number);
        picture.Matrix = ColorMatrix.Bt709;
        picture.Range = ColorRange.Limited;
        picture.CaptureTime = 1_000_000;
        _pictures.Publish(picture);
    }
}
