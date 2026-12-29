using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace PhoneWebcam.App.Text;

/// <summary>All texts of the user interface in the chosen language. Bindings follow when it changes.</summary>
public sealed class Texts : INotifyPropertyChanged
{
    private static readonly CultureInfo SystemLanguage = CultureInfo.CurrentUICulture;
    private static readonly CultureInfo SystemRegion = CultureInfo.CurrentCulture;

    private readonly ResourceManager _resources = new("PhoneWebcam.App.Text.Strings", typeof(Texts).Assembly);

    public Texts() => Choose(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    public static Texts Current { get; } = new();

    /// <summary>The language of the texts, with the number formats of the user's region if it fits the language.</summary>
    public CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

    public string this[string key] => _resources.GetString(key, Culture) ?? key;

    /// <param name="language">"en", "de", or null to follow Windows.</param>
    public void Choose(string? language)
    {
        language ??= SystemLanguage.TwoLetterISOLanguageName == "de" ? "de" : "en";
        Culture = SystemRegion.TwoLetterISOLanguageName == language ? SystemRegion : CultureInfo.CreateSpecificCulture(language);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    public string Format(string key, params ReadOnlySpan<object?> arguments) => string.Format(Culture, this[key], arguments);
}
