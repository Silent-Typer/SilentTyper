using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SilentTyper.App.Controls;

/// <summary>Vector keycaps for the empty editor. All sizes are logical pixels.</summary>
public sealed class PasteKeys : Control
{
    public static readonly StyledProperty<bool> DepressedProperty =
        AvaloniaProperty.Register<PasteKeys, bool>(nameof(Depressed));

    public bool Depressed
    {
        get => GetValue(DepressedProperty);
        set => SetValue(DepressedProperty, value);
    }

    public PasteKeys() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    static PasteKeys() => AffectsRender<PasteKeys>(DepressedProperty);

    private static readonly Typeface Face = new("avares://SilentTyper/Assets/Geist#Geist", FontStyle.Normal, FontWeight.Medium);
    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var middle = Bounds.Width / 2;
        var y = Depressed ? 8 : 4;
        Key(context, middle - 69, y, 74, OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl", false);
        Key(context, middle + 12, y, 57, "V", true);
    }

    private void Key(DrawingContext context, double x, double y, double width, string label, bool mint)
    {
        var body = new Rect(x, y, width, 60 - y);
        var top = new Rect(x + 1, y + 1, width - 2, 48);
        bool light = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light;
        var edge = light ? (mint ? "#9EC9B1" : "#CECBC6") : mint ? "#426B53" : "#3F4145";
        context.DrawRectangle(Brush(light ? (mint ? "#C8E2D1" : "#E0DEDA") : mint ? "#142B1E" : "#121315"), new Pen(Brush(edge)), body, 13, 13);
        var surface = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new(Color.Parse(light ? (mint ? "#F0FFF4" : "#FFFFFF") : mint ? "#294936" : "#303235"), 0),
                new(Color.Parse(light ? (mint ? "#DCF4E5" : "#F6F5F2") : mint ? "#192A20" : "#1A1B1E"), 1)
            }
        };
        context.DrawRectangle(surface, new Pen(Brush(light ? edge : mint ? "#58866B" : "#484A50")), top, 12, 12);
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Face, 19, Brush(light ? (mint ? "#247049" : "#303132") : mint ? "#96F5B9" : "#E4E5E7"));
        context.DrawText(text, new Point(Math.Round(top.Center.X - text.Width / 2), Math.Round(top.Center.Y - text.Height / 2)));
    }
}

/// <summary>Stationary waveform, independent of the paste button and its press state.</summary>
public sealed class PasteWaveform : Control
{
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var middle = Bounds.Width / 2;
        // The short bars pick up the rhythm motif from the wordmark.
        for (int i = 0; i < 23; i++)
        {
            var h = 2 + Math.Pow(Math.Sin(i * 0.61), 2) * (42 - i) * (1 + Math.Cos(i * 2.34)) / 2;
            var tint = new SolidColorBrush(Color.FromArgb((byte)(112 - 5 * i), 96, 185, 132));
            var offset = 83 + i * 4.5;
            foreach (var x in new[] { middle - offset, middle + offset })
                context.DrawRectangle(tint, null, new Rect(x - 1, Bounds.Height / 2 - h / 2, 2, h), 1, 1);
        }
    }
}
