using System.Windows;
using System.Windows.Media;

namespace Kada.Views;

/// <summary>
/// Vektör simge. Microsoft Fluent System Icons (MIT, https://github.com/microsoft/fluentui-system-icons) çizimleri kullanılır;
/// Windows sürümüne göre değişen simge yazı tipine bağlı kalınmaz. Anahtarlar yazı tipindeki kodlarla aynıdır.
/// </summary>
public sealed class Simge : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(Simge),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FontSizeProperty = System.Windows.Documents.TextElement.FontSizeProperty.AddOwner(typeof(Simge),
        new FrameworkPropertyMetadata(13.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty ForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty.AddOwner(typeof(Simge),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    static readonly Dictionary<char, Geometry> Hazir = [];

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>Çizimlerin 24 birimlik karesinde kenar payı vardır; yazı boyutuyla aynı görünmesi için biraz büyütülür.</summary>
    double Boy => Math.Round(FontSize * 1.2);

    protected override Size MeasureOverride(Size s) => new(Boy, Boy);

    protected override void OnRender(DrawingContext dc)
    {
        if (string.IsNullOrEmpty(Text) || !Services.SimgeCizimleri.Yollar.TryGetValue(Text[0], out var yol)) return;
        if (!Hazir.TryGetValue(Text[0], out var g)) { g = Geometry.Parse(yol); g.Freeze(); Hazir[Text[0]] = g; }
        dc.PushTransform(new MatrixTransform(Boy / 24, 0, 0, Boy / 24, (ActualWidth - Boy) / 2, (ActualHeight - Boy) / 2));
        dc.DrawGeometry(Foreground, null, g);
        dc.Pop();
    }
}
