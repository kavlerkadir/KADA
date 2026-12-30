using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Kada.Views;

/// <summary>Yuvarlak uçlu ilerleme çubuğu; Secildi dinleniyorsa tıklama ve sürükleme kabul eder.</summary>
public sealed class Cubuk : FrameworkElement
{
    public static readonly DependencyProperty DegerProperty = DependencyProperty.Register(nameof(Deger), typeof(double), typeof(Cubuk),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DolguProperty = DependencyProperty.Register(nameof(Dolgu), typeof(Brush), typeof(Cubuk),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush Zemin = Dondur(new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)));

    public double Deger { get => (double)GetValue(DegerProperty); set => SetValue(DegerProperty, value); }
    public Brush Dolgu { get => (Brush)GetValue(DolguProperty); set => SetValue(DolguProperty, value); }
    public double Kalinlik { get; set; } = 5;
    /// <summary>Değer yalnızca fare bırakılınca bildirilir (şarkı konumu için).</summary>
    public bool BirakincaBildir { get; set; }
    public bool Surukleniyor => IsMouseCaptured;
    public event Action<double>? Secildi;

    protected override void OnRender(DrawingContext dc)
    {
        // Saydam zemin, ince çubuğun çevresine de tıklanabilmesini sağlar.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var y = (ActualHeight - Kalinlik) / 2;
        var r = Kalinlik / 2;
        dc.DrawRoundedRectangle(Zemin, null, new Rect(0, y, ActualWidth, Kalinlik), r, r);
        var w = Math.Clamp(double.IsFinite(Deger) ? Deger : 0, 0, 1) * ActualWidth;
        if (w > 0.5) dc.DrawRoundedRectangle(Dolgu, null, new Rect(0, y, Math.Max(w, Kalinlik), Kalinlik), r, r);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Secildi is null) return;
        e.Handled = true;
        CaptureMouse();
        Guncelle(e);
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Guncelle(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        e.Handled = true;
        ReleaseMouseCapture();
        if (BirakincaBildir) Secildi?.Invoke(Deger);
    }
    void Guncelle(MouseEventArgs e)
    {
        if (ActualWidth <= 0) return;
        Deger = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);
        if (!BirakincaBildir) Secildi?.Invoke(Deger);
    }

    static Brush Dondur(Brush b) { b.Freeze(); return b; }
}

/// <summary>Ses düzeyine göre oynayan dört çubuk.</summary>
public sealed class Dalga : FrameworkElement
{
    public static readonly DependencyProperty DolguProperty = DependencyProperty.Register(nameof(Dolgu), typeof(Brush), typeof(Dalga),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly double[] Hiz = [7.1, 9.7, 8.3, 11.9];
    readonly double[] _seviye = [0.15, 0.15, 0.15, 0.15];

    public Brush Dolgu { get => (Brush)GetValue(DolguProperty); set => SetValue(DolguProperty, value); }

    /// <summary>Tepe düzeyini işler. Görünür bir değişiklik yoksa yeniden çizmez.</summary>
    public void Besle(double tepe, double saniye)
    {
        var degisti = false;
        for (var i = 0; i < 4; i++)
        {
            var hedef = Math.Clamp(0.15 + Math.Sqrt(tepe) * (0.55 + 0.45 * Math.Sin(saniye * Hiz[i] + i * 1.7)), 0.15, 1);
            var yeni = _seviye[i] + (hedef - _seviye[i]) * 0.55;
            if (Math.Abs(yeni - _seviye[i]) > 0.01) degisti = true;
            _seviye[i] = yeni;
        }
        if (degisti) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double en = 2.6;
        var ara = (ActualWidth - 4 * en) / 3;
        for (var i = 0; i < 4; i++)
        {
            var h = Math.Max(en, _seviye[i] * ActualHeight);
            dc.DrawRoundedRectangle(Dolgu, null, new Rect(i * (en + ara), (ActualHeight - h) / 2, en, h), en / 2, en / 2);
        }
    }
}
