using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;

namespace PhoneWebcam.App.Tests;

/// <summary>Shows every page in every state in a real window.</summary>
public sealed class EveryScreenTests
{
    [Fact]
    public Task Has_no_broken_bindings_and_names_everything_for_screen_readers() => Wpf.Run(async () =>
    {
        using var warnings = new Warnings();
        Texts.Current.Choose("en");
        var client = new FakeWebcamClient(DemoStates.Live, hasCamera: false);
        var model = new MainViewModel(
            client, new SettingsStore(null), new TestDesktop(), UiThread.For(Dispatcher.CurrentDispatcher), Texts.Current);
        var window = new MainWindow(model, client);
        window.Show();
        var unnamed = new SortedSet<string>();

        foreach (var state in DemoStates.All(Texts.Current).ToList())
        {
            client.Show(state.State);
            foreach (var page in Enum.GetValues<Page>())
            {
                foreach (var step in page == Page.Guide ? Enum.GetValues<GuideStep>() : [GuideStep.App])
                {
                    model.Page = page;
                    model.Guide.Step = step;
                    await Wpf.Settle();
                    Check(window, page.ToString());
                }
            }
        }

        client.Show(DemoStates.LiveInProgram);
        model.Page = Page.Camera;
        await Wpf.Settle();
        foreach (var popup in Tree.Below(window).OfType<Popup>().ToList())
        {
            popup.SetCurrentValue(Popup.IsOpenProperty, true);
            await Wpf.Settle();
            Check((FrameworkElement)popup.Child, "Flyout");
            popup.SetCurrentValue(Popup.IsOpenProperty, false);
        }

        window.Close();
        await client.DisposeAsync();
        Assert.Equal("", string.Join('\n', unnamed.Concat(warnings.Messages)));

        void Check(FrameworkElement part, string place) =>
            unnamed.UnionWith(Tree.SeenByScreenReaders(part).Where(IsUnnamed).Select(peer => $"{place}: {Describe(peer)}"));
    });

    /// <summary>Where to look for it: the element and what it is in.</summary>
    private static string Describe(AutomationPeer peer)
    {
        var path = new List<string>();
        for (var element = (peer as UIElementAutomationPeer)?.Owner as DependencyObject; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            path.Add(element is FrameworkElement { Name: not "" } named ? $"{element.GetType().Name} {named.Name}" : element.GetType().Name);
        }

        return $"\"{peer.GetName()}\" {string.Join(" in ", path.Take(5))}";
    }

    /// <summary>Users must be able to tell what it is. A text without words is only there while it has nothing to say.</summary>
    private static bool IsUnnamed(AutomationPeer peer)
    {
        var name = peer.GetName();
        return name.StartsWith(nameof(PhoneWebcam), StringComparison.Ordinal)
            || (string.IsNullOrWhiteSpace(name) && (peer.IsKeyboardFocusable() || peer.GetAutomationControlType() == AutomationControlType.Image));
    }

    /// <summary>What WPF complains about, for example a property or a resource that does not exist.</summary>
    private sealed class Warnings : TraceListener
    {
        private readonly TraceSource[] _sources =
            [PresentationTraceSources.DataBindingSource, PresentationTraceSources.ResourceDictionarySource, PresentationTraceSources.MarkupSource];

        public Warnings()
        {
            PresentationTraceSources.Refresh();
            foreach (var source in _sources)
            {
                source.Switch.Level = SourceLevels.Warning;
                source.Listeners.Add(this);
            }
        }

        public HashSet<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message) => Messages.Add(message ?? "");

        protected override void Dispose(bool disposing)
        {
            foreach (var source in _sources)
            {
                source.Listeners.Remove(this);
            }

            base.Dispose(disposing);
        }
    }
}
