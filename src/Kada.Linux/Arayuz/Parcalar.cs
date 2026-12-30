using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Kada.Services;

namespace Kada.Arayuz;

/// <summary>Vektör simge; çizimler Windows sürümüyle ortaktır.</summary>
public sealed class Simge : Control
{
    static readonly Dictionary<char, Geometry> Hazir = [];
    char _kod; double _boy; IBrush _renk = Brushes.White;
    public Simge(char kod, double boy = 15) { (_kod, _boy) = (kod, boy); HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center; IsHitTestVisible = false; }
    public char Kod { get => _kod; set { if (_kod != value) { _kod = value; InvalidateVisual(); } } }
    public IBrush Renk { get => _renk; set { _renk = value; InvalidateVisual(); } }
    double Boy => Math.Round(_boy * 1.2);
    protected override Size MeasureOverride(Size s) => new(Boy, Boy);
    public override void Render(DrawingContext c)
    {
        if (!SimgeCizimleri.Yollar.TryGetValue(_kod, out var yol)) return;
        if (!Hazir.TryGetValue(_kod, out var g)) Hazir[_kod] = g = Geometry.Parse(yol);
        using (c.PushTransform(Matrix.CreateScale(Boy / 24, Boy / 24) * Matrix.CreateTranslation((Bounds.Width - Boy) / 2, (Bounds.Height - Boy) / 2))) c.DrawGeometry(_renk, null, g);
    }
}

/// <summary>Sürüklenebilir çubuk (ses, parlaklık, şarkı konumu). Tekerlek de çalışır.</summary>
public sealed class Cubuk : Control
{
    double _oran; bool _suruyor;
    public IBrush Dolgu { get; set; } = Brushes.White;
    public double Kalinlik { get; init; } = 7;
    public bool BirakincaBildir { get; init; }
    public bool Salt { get; init; }
    public event Action<double>? Degisti;
    public bool Suruyor => _suruyor;
    public double Oran { get => _oran; set { value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1); if (_suruyor || value == _oran) return; _oran = value; InvalidateVisual(); } }

    public Cubuk(string? ad = null) { Height = 22; Cursor = new Cursor(StandardCursorType.Hand); if (ad is not null) AutomationProperties.SetName(this, ad); }

    public override void Render(DrawingContext c)
    {
        var (w, h, k) = (Bounds.Width, Bounds.Height, Kalinlik);
        c.FillRectangle(Brushes.Transparent, new(0, 0, w, h));
        var r = new RoundedRect(new Rect(0, (h - k) / 2, w, k), k / 2);
        c.DrawRectangle(Renkler.Beyaz(0x33), null, r);
        if (_oran > 0) using (c.PushClip(r)) c.FillRectangle(Dolgu, new(0, (h - k) / 2, w * _oran, k));
    }

    void Yaz(PointerEventArgs e, bool bildir)
    {
        _oran = Math.Clamp(e.GetPosition(this).X / Math.Max(1, Bounds.Width), 0, 1);
        InvalidateVisual();
        if (bildir) Degisti?.Invoke(_oran);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) { if (Salt || !IsEffectivelyEnabled) return; _suruyor = true; e.Pointer.Capture(this); Yaz(e, !BirakincaBildir); e.Handled = true; }
    protected override void OnPointerMoved(PointerEventArgs e) { if (_suruyor) Yaz(e, !BirakincaBildir); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { if (!_suruyor) return; _suruyor = false; e.Pointer.Capture(null); Yaz(e, true); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { if (Salt || BirakincaBildir || !IsEffectivelyEnabled) return; _oran = Math.Clamp(_oran + (e.Delta.Y > 0 ? 0.04 : -0.04), 0, 1); InvalidateVisual(); Degisti?.Invoke(_oran); e.Handled = true; }
}

public static class Renkler
{
    public static readonly IBrush Soluk = Beyaz(0xA6), Hap = Beyaz(0x1F), Uzerinde = Beyaz(0x30), Vurgu = Duz("#0A84FF"), Yesil = Duz("#30D158"), Kirmizi = Duz("#FF453A"), Turuncu = Duz("#FF9F0A"), Gece = Beyaz(0x17);
    public static IBrush Beyaz(byte a) => new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)).ToImmutable();
    public static IBrush Duz(string r) => new SolidColorBrush(Color.Parse(r)).ToImmutable();
    public static IBrush Gecis(string a, string b) => new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse(a), 0), new(Color.Parse(b), 1) } }.ToImmutable();
}

/// <summary>Kenarlık üzerine kurulu sade düğme.</summary>
public sealed class Dugme : Border
{
    IBrush _zemin = Brushes.Transparent; bool _uzerinde, _basili;
    public event Action? Tik;
    /// <summary>Tıklama yerine sürükleme başlarsa çağrılır.</summary>
    public Func<PointerPressedEventArgs, Task>? Surukle;
    PointerPressedEventArgs? _bas; Point _basYer;

    public Dugme(Control icerik, Action? tik = null, string? ad = null, double yuvarlak = 16)
    {
        Child = icerik; CornerRadius = new(yuvarlak); Background = _zemin; Cursor = new Cursor(StandardCursorType.Hand);
        if (tik is not null) Tik += tik;
        if (ad is not null) { AutomationProperties.SetName(this, ad); ToolTip.SetTip(this, ad); ToolTip.SetShowDelay(this, 700); }
        PropertyChanged += (_, e) => { if (e.Property == IsEnabledProperty) Opacity = IsEnabled ? 1 : 0.35; };
    }

    public IBrush Zemin { get => _zemin; set { _zemin = value; Boya(); } }
    void Boya() => Background = _uzerinde && _zemin is Avalonia.Media.Immutable.ImmutableSolidColorBrush { Color.A: < 0x40 } ? Renkler.Uzerinde : _zemin;
    protected override void OnPointerEntered(PointerEventArgs e) { _uzerinde = true; Boya(); }
    protected override void OnPointerExited(PointerEventArgs e) { _uzerinde = false; Boya(); }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; (_basili, _bas, _basYer) = (true, e, e.GetPosition(this)); e.Handled = true; }
    protected override async void OnPointerMoved(PointerEventArgs e)
    {
        if (!_basili || Surukle is null || _bas is not { } b) return;
        var f = e.GetPosition(this) - _basYer;
        if (Math.Abs(f.X) + Math.Abs(f.Y) < 8) return;
        (_basili, _bas) = (false, null);
        try { await Surukle(b); } catch (Exception h) when (h is InvalidOperationException or IOException) { Gunluk.Yaz("Sürükleme", h); }
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var tik = _basili && new Rect(Bounds.Size).Contains(e.GetPosition(this));
        (_basili, _bas) = (false, null);
        if (!tik) return;
        e.Handled = true;
        Tik?.Invoke();
    }
}

public static class Kur
{
    public static TextBlock Yazi(string s = "", double boy = 13, bool kalin = false, IBrush? renk = null) => new()
    {
        Text = s, FontSize = boy, FontWeight = kalin ? FontWeight.SemiBold : FontWeight.Normal, Foreground = renk ?? Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };
    public static T Yer<T>(this T c, HorizontalAlignment x = HorizontalAlignment.Stretch, VerticalAlignment y = VerticalAlignment.Center, Thickness kenar = default) where T : Control { c.HorizontalAlignment = x; c.VerticalAlignment = y; c.Margin = kenar; return c; }
    public static Dugme Ikon(char k, Action tik, string ad, double boy = 15, double en = 30) => new(new Simge(k, boy), tik, ad, en / 2) { Width = en, Height = 30 };
    public static Dugme Hap(string yazi, Action tik, double yukseklik = 28) => new(Yazi(yazi).Yer(HorizontalAlignment.Center, kenar: new(12, 0)), tik, null, yukseklik / 2) { Height = yukseklik, Zemin = Renkler.Hap };
    public static void Yaz(this Dugme d, string s) { if (d.Child is TextBlock t) t.Text = s; }
    public static Panel Ust(params Control[] c) { var p = new Panel(); p.Children.AddRange(c); return p; }
    public static StackPanel Dizi(Orientation o, double ara, params Control[] c) { var p = new StackPanel { Orientation = o, Spacing = ara }; p.Children.AddRange(c); return p; }
    public static Grid Esit(params Control[] c)
    {
        var g = new Grid { ColumnSpacing = 8 };
        foreach (var x in c) { g.ColumnDefinitions.Add(new(1, GridUnitType.Star)); Grid.SetColumn(x, g.Children.Count); g.Children.Add(x); }
        return g;
    }
    public static ScrollViewer Kaydir(Control c) => new() { Content = c, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

    public static TextBox Kutu(string ipucu, double sag = 14, char parola = default)
    {
        var k = new TextBox
        {
            PlaceholderText = ipucu, Background = Brushes.Transparent, BorderThickness = default, Foreground = Brushes.White, CaretBrush = Brushes.White, FontSize = 13, MinHeight = 0, Padding = new(14, 0, sag, 0),
            VerticalContentAlignment = VerticalAlignment.Center, Height = 34, PasswordChar = parola
        };
        // Temanın üzerine gelince ve odaklanınca değişen zeminleri kapsülün üstünde istenmez.
        foreach (var a in new[] { "TextControlBackgroundPointerOver", "TextControlBackgroundFocused", "TextControlBorderBrushFocused", "TextControlBorderBrushPointerOver" }) k.Resources[a] = Brushes.Transparent;
        k.Resources["TextControlPlaceholderForeground"] = k.Resources["TextControlPlaceholderForegroundPointerOver"] = k.Resources["TextControlPlaceholderForegroundFocused"] = Renkler.Soluk;
        AutomationProperties.SetName(k, ipucu);
        return k;
    }
}

public static class Resimler
{
    static readonly Dictionary<string, Bitmap?> Onbellek = [];

    /// <summary>PNG doğrudan, SVG çizilerek okunur. Arka planda çağrılır.</summary>
    public static Bitmap? Oku(string? yol, int boy)
    {
        if (yol is null) return null;
        lock (Onbellek) if (Onbellek.TryGetValue(yol, out var h)) return h;
        Bitmap? b = null;
        try
        {
            if (yol.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                using var s = new Svg.Skia.SKSvg();
                if (s.Load(yol) is { CullRect: { Width: > 0, Height: > 0 } r })
                {
                    using var bellek = new MemoryStream();
                    var k = boy / Math.Max(r.Width, r.Height);
                    s.Save(bellek, SkiaSharp.SKColors.Transparent, SkiaSharp.SKEncodedImageFormat.Png, 100, k, k);
                    bellek.Position = 0;
                    b = new Bitmap(bellek);
                }
            }
            else { using var f = File.OpenRead(yol); b = Bitmap.DecodeToWidth(f, boy); }
        }
        catch (Exception e) { Gunluk.Yaz($"Simge okunamadı: {Path.GetFileName(yol)} {e.GetType().Name}"); } // Bozuk bir simge dosyası çeşitli hatalar verebilir.
        lock (Onbellek) return Onbellek[yol] = b;
    }

    public static unsafe Bitmap? Argb(uint[]? v)
    {
        if (v is null || v.Length < 2) return null;
        var (en, boy) = ((int)v[0], (int)v[1]);
        fixed (uint* p = &v[2]) return new Bitmap(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Unpremul, (nint)p, new(en, boy), new(96, 96), en * 4);
    }
}

/// <summary>İçeriğini yükseklik sınırı olmadan ölçer; ada kabı buna göre büyür ve küçülür.</summary>
public sealed class SerbestPanel : Panel
{
    public double Boy { get; private set; }
    public event Action? BoyDegisti;

    protected override Size MeasureOverride(Size a)
    {
        var (en, boy) = (0.0, 0.0);
        foreach (var c in Children) { c.Measure(new(a.Width, double.PositiveInfinity)); (en, boy) = (Math.Max(en, c.DesiredSize.Width), Math.Max(boy, c.DesiredSize.Height)); }
        if (Math.Abs(boy - Boy) > 0.5) { Boy = boy; Avalonia.Threading.Dispatcher.UIThread.Post(() => BoyDegisti?.Invoke()); }
        return new(en, 0);
    }

    protected override Size ArrangeOverride(Size son)
    {
        foreach (var c in Children) c.Arrange(new(0, 0, son.Width, c.DesiredSize.Height));
        return son;
    }
}
