using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// Shows an element depending on a value: <c>Visibility="{Binding Page, Converter={c:When Phones}}"</c>.
/// Without a name to compare with, any value but false, null and an empty text counts.
/// </summary>
[MarkupExtensionReturnType(typeof(IValueConverter))]
public sealed class When : MarkupExtension, IValueConverter
{
    private readonly string? _expected;

    public When()
    {
    }

    public When(string expected) => _expected = expected;

    public bool Not { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider) => this;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var matches = _expected is null
            ? value is not (null or false or "")
            : value?.ToString() == _expected;
        var result = matches != Not;
        return targetType == typeof(Visibility) ? result ? Visibility.Visible : Visibility.Collapsed : result;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
