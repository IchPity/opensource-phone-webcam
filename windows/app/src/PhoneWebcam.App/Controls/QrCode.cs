using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using QRCoder;

namespace PhoneWebcam.App.Controls;

/// <summary>Draws a QR code, always dark on white, because many scanners cannot read inverted ones.</summary>
public sealed class QrCode : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(QrCode),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Image);

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRoundedRectangle(Brushes.White, null, new Rect(RenderSize), 8, 8);
        if (string.IsNullOrEmpty(Text))
        {
            return;
        }

        // The code includes the quiet zone it needs around it.
        using var code = QRCodeGenerator.GenerateQrCode(Text, QRCodeGenerator.ECCLevel.M);
        var rows = code.ModuleMatrix;
        var module = Math.Min(ActualWidth, ActualHeight) / rows.Count;
        var modules = new StreamGeometry();
        using (var context = modules.Open())
        {
            for (var y = 0; y < rows.Count; y++)
            {
                for (var x = 0; x < rows.Count; x++)
                {
                    if (rows[y][x])
                    {
                        AddModule(context, x, y);
                    }
                }
            }
        }

        // Without anti-aliasing there are no light seams between the modules.
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        drawingContext.PushTransform(new ScaleTransform(module, module));
        drawingContext.DrawGeometry(Brushes.Black, null, modules);
        drawingContext.Pop();
    }

    private static void AddModule(StreamGeometryContext context, int x, int y)
    {
        context.BeginFigure(new Point(x, y), isFilled: true, isClosed: true);
        context.PolyLineTo([new(x + 1, y), new(x + 1, y + 1), new(x, y + 1)], isStroked: false, isSmoothJoin: false);
    }
}
