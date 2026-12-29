using System.Windows.Data;
using System.Windows.Markup;

namespace PhoneWebcam.App.Text;

/// <summary>Puts a text from the resources into XAML: <c>Text="{t:Text Settings}"</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = Texts.Current, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
