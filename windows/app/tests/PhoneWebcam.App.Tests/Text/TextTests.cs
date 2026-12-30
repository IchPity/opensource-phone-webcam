using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using PhoneWebcam.App.Text;

namespace PhoneWebcam.App.Tests.Text;

public sealed partial class TextTests
{
    private static readonly Dictionary<string, string> English = Load(CultureInfo.InvariantCulture);
    private static readonly Dictionary<string, string> German = Load(CultureInfo.GetCultureInfo("de"));

    [Fact]
    public void Every_text_exists_in_both_languages_with_the_same_gaps_to_fill()
    {
        Assert.Equal(English.Keys.Order(), German.Keys.Order());
        Assert.All(English.Keys, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(English[key]));
            Assert.False(string.IsNullOrWhiteSpace(German[key]));
            Assert.Equal(Gaps(English[key]), Gaps(German[key]));
        });
    }

    /// <summary>A key without a text would show up on the screen.</summary>
    [Fact]
    public void Every_text_the_program_asks_for_exists_and_none_is_left_over()
    {
        var code = string.Join('\n', Sources.Read("*.cs"));
        var used = Sources.Read("*.xaml").SelectMany(xaml => KeysInXaml().Matches(xaml))
            .Concat(KeysInCode().Matches(code))
            .SelectMany(match => match.Groups.Values.Skip(1))
            .Select(group => group.Value)
            .Where(key => key != "")
            .ToHashSet();
        var patterns = PatternsInCode().Matches(code)
            .Select(match => new Regex($"^{Gap().Replace(match.Groups[1].Value, "[A-Za-z]+")}$"))
            .ToList();

        Assert.All(patterns, pattern => Assert.Contains(English.Keys, pattern.IsMatch));
        Assert.Empty(used.Except(English.Keys));
        Assert.All(English.Keys.Except(used), key => Assert.Contains(patterns, pattern => pattern.IsMatch(key)));
    }

    [Fact]
    public void Language_can_change_while_the_program_runs()
    {
        var texts = new Texts();
        texts.Choose("de");
        Assert.Equal("Handys", texts["Phones_Title"]);

        var hasChanged = false;
        texts.PropertyChanged += (_, _) => hasChanged = true;
        texts.Choose("en");

        Assert.True(hasChanged);
        Assert.Equal("Phones", texts["Phones_Title"]);
        Assert.Equal("en", texts.Culture.TwoLetterISOLanguageName);
    }

    private static Dictionary<string, string> Load(CultureInfo culture) =>
        new ResourceManager("PhoneWebcam.App.Text.Strings", typeof(Texts).Assembly)
            .GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);

    private static IEnumerable<string> Gaps(string text) => Gap().Matches(text).Select(match => match.Value).Order();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Gap();

    [GeneratedRegex(@"\{t:Text (\w+)\}|Path=""\[(\w+)\]""")]
    private static partial Regex KeysInXaml();

    /// <summary>Keys look like Phones_Title. Those of one word are only recognized in texts["Cancel"].</summary>
    [GeneratedRegex(@"""([A-Z][A-Za-z]*(?:_[A-Za-z0-9]+)+)""|exts\[""(\w+)""\]")]
    private static partial Regex KeysInCode();

    /// <summary>Keys that depend on a state, such as $"Route_{state}_Title".</summary>
    [GeneratedRegex(@"\$""([A-Z][A-Za-z]*_[\w{}.]*\{[^""]+)""")]
    private static partial Regex PatternsInCode();
}
