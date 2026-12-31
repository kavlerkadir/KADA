using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

public enum Kip { Bos, Muzik, Uyari, Acik }
public enum Sekme { Kontrol, Muzik, Uygulama, Sik, Pano, Raf, Sistem, Mod, Klavye, YapayZeka }
public sealed record Uyari(string Ikon, string Yazi, string Sag, double Saniye, Color Renk, double? Oran = null);

public partial class AdaPenceresi : Window
{
    const double SahneEn = 560, SahneBoy = 388, AcikEn = 480;
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    static readonly Color Yesil = Color.FromRgb(48, 209, 88), Kirmizi = Color.FromRgb(255, 69, 58), Mavi = Color.FromRgb(10, 132, 255);

    readonly Uygulama _u;
    readonly MedyaServisi _medya;
    readonly SesServisi _ses;
    readonly SistemOlcer _olcer = new();
    readonly SistemBilgisi _sistem;
    readonly FrameworkElement[] _katlar;
    readonly Spring _en = new(84), _boy = new(32), _kose = new(16);
    readonly Spring[] _saydam;
    readonly DispatcherTimer _saat = new(), _acma = new(), _kapama = new(), _uyariSuresi = new(), _dalgaTik = new(), _saniye = new(), _muzikBekle = new();
    readonly Queue<Uyari> _sira = new();

    Uyari? _uyari;
    Sekme _sekme = Sekme.Kontrol;
    TimeSpan _sonKare;
    IntPtr _tutamac;
    bool _acik, _ciziliyor, _muzikGorunur, _basili, _suruklendi, _onizleme;
    double _olcek = 1, _piksel = 1;
    CamPenceresi? _cam;
    bool _camAcik, _modMesgul;
    GucModu? _mod;
    int _modTik;
    Native.POINT _basilan;

    public Kip Kip { get; private set; } = Kip.Bos;
    public Dikdortgen MonitorAlani { get; private set; }

    public AdaPenceresi(Uygulama u)
    {
        _u = u; _medya = u.Medya; _ses = u.Ses; _sistem = new(u.Guc);
        InitializeComponent();
        _katlar = [KatBos, KatMuzik, KatUyari, KatAcik];
        _saydam = _katlar.Select((_, i) => new Spring(i == 0 ? 1 : 0, 420, 40)).ToArray();

        Kur(_saat, 60, SaatYaz);
        Kur(_acma, 0.16, () => { _acma.Stop(); Ac(); });
        Kur(_kapama, 0.35, KapamaKontrol);
        Kur(_tetik, 0.1, TetikKontrol);
        Kur(_uyariSuresi, 2, UyariBitti);
        Kur(_dalgaTik, 0.07, () => { var t = _ses.Tepe(); var s = Environment.TickCount64 / 1000.0; (Kip == Kip.Acik ? DalgaBuyuk : DalgaKucuk).Besle(t, s); });
        Kur(_saniye, 1, SaniyeTik);
        Kur(_muzikBekle, 20, () => { _muzikBekle.Stop(); _muzikGorunur = false; Yenile(); });

        KonumCubuk.Secildi += o => _ = _medya.Git(o);
        SesCubuk.Secildi += _ses.Ayarla;
        MuzikSesCubuk.Secildi += SarkiSesiSuruklendi;
        _yazmaBekle.Tick += (_, _) => { _yazmaBekle.Stop(); _ = AraAsync(); };
        SiraKur();
        _medya.Degisti += MuzikDegisti;
        _ses.Degisti += SesDegisti;
        MouseEnter += (_, _) => { _dosyaSurukleniyor = false; _kapama.Stop(); if (!_acik && _u.Ayarlar.UzerineGelinceAc) _acma.Start(); };
        MouseLeave += (_, _) => { _acma.Stop(); if (_acik && !_basili && !_yaziyor && _kodSoru is null) { _kapama.Stop(); _kapama.Start(); } };
        Hap.MouseLeftButtonDown += Basildi;
        Hap.MouseMove += Tasindi;
        Hap.MouseLeftButtonUp += Birakildi;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Yerlestir);

        Microsoft.Win32.SystemEvents.UserPreferenceChanged += TercihDegisti;
        _cam = CamPenceresi.Olustur();
        // Sahip olunan pencere her zaman sahibinin üstünde kalır; cam bu yüzden hep adanın arkasındadır.
        if (_cam is not null) new WindowInteropHelper(this).Owner = _cam.Tutamac;

        AraclariKur();
        SaatYaz(); MuzikYaz();
        Yenile(); AnindaOtur();
    }

    static void Kur(DispatcherTimer t, double sn, Action a) { t.Interval = TimeSpan.FromSeconds(sn); t.Tick += (_, _) => a(); }

    // ---- Pencere ----

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _tutamac = new WindowInteropHelper(this).Handle;
        var stil = Native.GetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE, (IntPtr)(stil | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW));
        HwndSource.FromHwnd(_tutamac).AddHook(Mesaj);
        AyarlariUygula();
    }

    IntPtr Mesaj(IntPtr h, int m, IntPtr w, IntPtr l, ref bool islendi)
    {
        switch (m)
        {
            case Native.WM_MOUSEACTIVATE when !_yaziyor: islendi = true; return Native.MA_NOACTIVATE;
            case Native.WM_HOTKEY: if (w >= SarkiTusu) _ = SarkiIsiYapAsync((SarkiIsi)((int)w - SarkiTusu)); else if (w == 2) MikrofonDegistir(); else Kisayol(); islendi = true; break;
            case Native.WM_CLIPBOARDUPDATE: _ = _u.Pano.OkuAsync(); break;
            case Native.WM_DISPLAYCHANGE: Dispatcher.BeginInvoke(Yerlestir, DispatcherPriority.Background); break;
        }
        return 0;
    }

    public void AyarlariUygula()
    {
        var a = _u.Ayarlar;
        _olcek = a.Olcek;
        Width = SahneEn * _olcek; Height = SahneBoy * _olcek;
        Kok.LayoutTransform = new ScaleTransform(_olcek, _olcek);
        CamUygula();
        RenkUygula();
        Yerlestir();
        KisayolCalisiyor = KisayolKur(1, a.Kisayol);
        MikrofonKisayoluCalisiyor = KisayolKur(2, a.MikrofonKisayolu);
        SarkiTuslariniKur();
        _medya.Tercih = _u.Muzik?.Kaynak;
        if (_tutamac != 0) _u.Pano.Ayarla(_tutamac, a.PanoTut);
        MikrofonYaz();
        if (!a.PilGoster && !a.CihazGoster && !a.SesGoster) _sira.Clear();
        IgneYaz();
        HesapYaz();
        MuzikDegisti();
    }

    /// <summary>Windows'ta saydamlık efektleri kapalıyken bulanıklık da gösterilmez.</summary>
    public bool BulaniklikVar => _cam is not null &&
        Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) is not 0;

    void TercihDegisti(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_camAcik != (_u.Ayarlar.Cam && BulaniklikVar)) { CamUygula(); CamCiz(); }
    });

    void CamUygula()
    {
        _camAcik = _u.Ayarlar.Cam && BulaniklikVar;
        // Bulanıklık yokken arkadaki yazılar karışmasın diye ada opak kalır.
        var koyuluk = _camAcik || (_onizleme && _u.Ayarlar.Cam) ? _u.Ayarlar.CamKoyulugu : 1;
        Color z;
        try { z = (Color)ColorConverter.ConvertFromString(_u.Ayarlar.AdaRengi); } catch (FormatException) { z = Colors.Black; }
        var (r, g, b) = Kada.Core.Vurgu.Koyult(z.R, z.G, z.B);
        Firca("Zemin", Color.FromArgb((byte)(koyuluk * 255), r, g, b));
        Firca("Cerceve", Color.FromArgb((byte)(koyuluk < 1 ? 0x4D : 0x26), 255, 255, 255));
        Firca("Soluk", Color.FromArgb((byte)(koyuluk < 1 ? 0xD0 : 0xA6), 255, 255, 255));
        _cam?.Goster(_camAcik && IsVisible);
        CikintiRenk();
    }

    void Firca(string ad, Color c) { var f = new SolidColorBrush(c); f.Freeze(); Resources[ad] = f; }

    public bool KisayolCalisiyor { get; private set; }
    public bool MikrofonKisayoluCalisiyor { get; private set; }

    /// <param name="tekrar">Tuş basılı tutulunca art arda gelsin.</param>
    bool KisayolKur(int no, string? k, bool tekrar = false)
    {
        if (_tutamac == 0) return true;
        Native.UnregisterHotKey(_tutamac, no);
        if (_tuslarBekliyor || Core.Kisayol.Coz(k) is not { } t) return true;
        var oldu = Native.RegisterHotKey(_tutamac, no, t.WindowsMod | (tekrar ? 0 : 0x4000u), t.Vk);
        if (!oldu) Gunluk.Yaz($"Kısayol alınamadı: {k}");
        return oldu;
    }

    Native.Monitor? MonitorSec()
    {
        var hepsi = Native.Monitorler();
        return hepsi.FirstOrDefault(m => m.Ad == _u.Ayarlar.Monitor) ?? hepsi.FirstOrDefault(m => m.Birincil) ?? hepsi.FirstOrDefault();
    }

    public void Yerlestir()
    {
        if (_tutamac == 0 || MonitorSec() is not { } m) return;
        MonitorAlani = m.Alan;
        var en = m.Alan.Sag - m.Alan.Sol;
        // Kada açıkken de ekrandan taşmasın.
        var pay = Math.Min(en / 2.0, (AcikEn / 2 + 8) * _olcek * m.Olcek);
        var orta = Math.Clamp(en * _u.Ayarlar.YatayKonum, pay, en - pay);
        var x = m.Alan.Sol + orta - SahneEn * _olcek * m.Olcek / 2;
        var y = m.Alan.Ust + _u.Ayarlar.UstBosluk * m.Olcek;
        _piksel = _olcek * m.Olcek;
        _cam?.Yerlestir((int)Math.Round(x), (int)Math.Round(y), (int)Math.Ceiling(SahneEn * _piksel), (int)Math.Ceiling(SahneBoy * _piksel));
        Native.SetWindowPos(_tutamac, Native.HWND_TOPMOST, (int)Math.Round(x), (int)Math.Round(y), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        CamCiz();
        CikintiYerlestir();
    }

    public void EnUsteAl()
    {
        if (!_gizli) Native.SetWindowPos(_tutamac, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
        _cikinti?.EnUsteAl();
    }

    // ---- Fare ----

    void Basildi(object s, MouseButtonEventArgs e)
    {
        _basili = true; _suruklendi = false;
        Native.GetCursorPos(out _basilan);
        Hap.CaptureMouse();
    }

    void Tasindi(object s, MouseEventArgs e)
    {
        if (!_basili) return;
        Native.GetCursorPos(out var p);
        if (!_suruklendi && Math.Abs(p.X - _basilan.X) < 8) return;
        _suruklendi = true;
        double en = MonitorAlani.Sag - MonitorAlani.Sol;
        if (en <= 0) return;
        var oran = (p.X - MonitorAlani.Sol) / en;
        _u.Ayarlar.YatayKonum = Math.Abs(oran - 0.5) < 0.02 ? 0.5 : Math.Clamp(oran, 0, 1);
        Yerlestir();
    }

    void Birakildi(object s, MouseButtonEventArgs e)
    {
        if (!_basili) return;
        _basili = false;
        Hap.ReleaseMouseCapture();
        if (_suruklendi) _u.Kaydet(); else if (!_acik) Ac();
        if (_acik && !IsMouseOver) _kapama.Start();
    }

    // ---- Kip ----

    public void Ac(Sekme? sekme = null)
    {
        if (_acik || _gizli) return;
        _acik = true;
        _sekme = sekme ?? (_yzOkunmadi ? Sekme.YapayZeka : _muzikGorunur || _medya.Caliyor ? Sekme.Muzik : _medya.Parca is not null ? Sekme.Muzik : Sekme.Kontrol);
        SayfaHazirla();
        Yenile();
    }

    public void Kapat()
    {
        if (!_acik) return;
        _kapama.Stop();
        _sabit = false;
        YaziyiBirak(true);
        _acik = false;
        ListeKapat();
        if (_oyunUstunde) { _oyunUstunde = false; Sakla(); } else Yenile();
    }

    double AcikBoy => (SeciciVar ? 34 : 0) + _sekme switch
    {
        Sekme.Muzik => Sonuclar.Children.Count > 0 ? Math.Max(_siraAcik ? 284 : 0, 100 + Sonuclar.Children.Cast<FrameworkElement>().Sum(c => c.Height + (c is TextBlock ? c.Margin.Top : 0))) : AramaNotu.Text.Length > 0 ? 142 : _medya.Parca is null ? 142 : SiraDugme.Visibility == Visibility.Visible ? 284 : 250,
        Sekme.Mod => EsitleSatiri.Visibility == Visibility.Visible ? 224 : 188,
        Sekme.YapayZeka => YzSohbeti.Children.Count > 0 ? 296 : 142,
        Sekme.Sik => 236,
        Sekme.Sistem => _bolum == SistemBolumu.Genel ? PilSatiri.Height.Value > 0 ? 224 : 194 : Math.Min(352, 100 + Math.Max(3, SistemListesi.Children.Count) * 26),
        Sekme.Pano or Sekme.Raf => 230,
        Sekme.Kontrol => KontrolBoy,
        Sekme.Klavye when KlavyeBasit.Visibility == Visibility.Visible => IsikBoy,
        Sekme.Klavye => KlavyeBolgeleri.Visibility == Visibility.Visible ? 286 : 248,
        _ => 188
    };

    void Yenile()
    {
        Kip = _acik ? Kip.Acik
            : _uyari is not null ? Kip.Uyari
            : _muzikGorunur ? Kip.Muzik
            : Kip.Bos;
        (_en.Target, _boy.Target) = Kip switch
        {
            Kip.Muzik => (250, 36),
            Kip.Uyari => (UyariEn, 42),
            Kip.Acik => (AcikEn, AcikBoy),
            _ => (84.0, 32.0)
        };
        if (Kip == Kip.Uyari) KatUyari.Width = _en.Target;
        _kose.Target = Kip == Kip.Acik ? 34 : _boy.Target / 2;
        for (var i = 0; i < _saydam.Length; i++) _saydam[i].Target = i == (int)Kip ? 1 : 0;

        if (Kip == Kip.Acik) SekmeYaz();
        GorunurluguHazirla();
        ZamanlayicilariAyarla();
        if (SystemParameters.ClientAreaAnimation && !_gizli) CizimiBaslat(); else AnindaOtur();
    }

    /// <summary>Yalnızca ekranda işe yarayan zamanlayıcılar çalışır; boşta dakikada bir saat yazılır.</summary>
    void ZamanlayicilariAyarla()
    {
        var muzikAcik = Kip == Kip.Acik && _sekme == Sekme.Muzik;
        _dalgaTik.IsEnabled = Gorunmeli && !_onizleme && _medya.Caliyor && (Kip == Kip.Muzik || muzikAcik);
        var saniye = !_gizli && !_onizleme && Kip == Kip.Acik && (_sekme is Sekme.Sistem or Sekme.Mod or Sekme.Uygulama or Sekme.Kontrol || (muzikAcik && _medya.Caliyor));
        if (!saniye || _sekme != Sekme.Sistem) SistemBirak();
        if (saniye != _saniye.IsEnabled) { _saniye.IsEnabled = saniye; if (saniye) SaniyeTik(); }
        if (Gorunmeli) SaatKur(); else _saat.Stop();
        _tetik.IsEnabled = !Gorunmeli && _tutamac != 0;
        CikintiYaz();
    }

    void CizimiBaslat()
    {
        if (_ciziliyor) return;
        _ciziliyor = true; _sonKare = TimeSpan.Zero;
        CompositionTarget.Rendering += Kare;
    }

    void CizimiDurdur() { if (_ciziliyor) { _ciziliyor = false; CompositionTarget.Rendering -= Kare; } }

    void Kare(object? s, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime;
        var dt = _sonKare == TimeSpan.Zero ? 1 / 60.0 : (t - _sonKare).TotalSeconds;
        if (dt <= 0) return;
        _sonKare = t;
        var bitti = true;
        foreach (var y in Yaylar()) { y.Step(dt); bitti &= y.Settled; }
        Uygula();
        if (bitti) CizimiDurdur();
    }

    IEnumerable<Spring> Yaylar() => [_en, _boy, _kose, _gorunur, .. _saydam];

    void AnindaOtur()
    {
        CizimiDurdur();
        foreach (var y in Yaylar()) y.Snap(y.Target);
        Uygula();
    }

    void Uygula()
    {
        double en = Math.Clamp(_en.Value, 40, SahneEn), boy = Math.Clamp(_boy.Value, 20, SahneBoy);
        var kose = Math.Clamp(_kose.Value, 8, boy / 2);
        Hap.Width = en; Hap.Height = boy; Hap.CornerRadius = new(kose);
        var sol = (SahneEn - en) / 2;
        Canvas.SetLeft(Hap, sol);
        Icerik.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, en - 2), Math.Max(0, boy - 2)), Math.Max(0, kose - 1), Math.Max(0, kose - 1));
        for (var i = 0; i < _katlar.Length; i++)
        {
            var k = _katlar[i];
            var o = Math.Clamp(_saydam[i].Value, 0, 1);
            // Giden içerik gelenin üstüne binmesin diye erken söner.
            k.Opacity = _saydam[i].Target == 0 ? Math.Max(0, o * 2 - 1) : o;
            k.Visibility = o < 0.01 ? Visibility.Collapsed : Visibility.Visible;
            k.IsHitTestVisible = i == (int)Kip;
            Canvas.SetLeft(k, (en - 2 - k.Width) / 2);
            Canvas.SetTop(k, i == (int)Kip.Acik ? -1 : (boy - 2 - k.Height) / 2);
        }
        Canvas.SetLeft(Noktalar, en - 12);
        Canvas.SetTop(Noktalar, (boy - 2 - Noktalar.Height) / 2);
        Noktalar.Opacity = Math.Clamp(1 - _saydam[(int)Kip.Acik].Value, 0, 1);
        Sahne.Opacity = Math.Clamp(_gorunur.Value, 0, 1);
        CamCiz();
        if (_gorunur.Target == 0 && _gorunur.Value < 0.01 && IsVisible) { Hide(); _cam?.Goster(false); }
    }

    void CamCiz()
    {
        if (_cam is null || !_camAcik) return;
        var p = _piksel;
        double en = Hap.Width, boy = Hap.Height, sol = Canvas.GetLeft(Hap);
        _cam.Ciz((float)Math.Clamp(_gorunur.Value, 0, 1), (float)(sol * p), (float)(en * p), (float)(boy * p), (float)(Hap.CornerRadius.TopLeft * p));
        _cam.Bolge((int)Math.Floor(sol * p), 0, (int)Math.Ceiling((sol + en) * p), (int)Math.Ceiling(boy * p));
    }

    // ---- Saat ----

    void SaatYaz()
    {
        var s = DateTime.Now;
        BosSaat.Text = s.ToString("HH:mm", Tr);
        AcikSaat.Text = s.ToString("HH:mm", Tr);
        if (_saat.IsEnabled) SaatKur();
    }

    void SaatKur()
    {
        var s = DateTime.Now;
        _saat.Interval = TimeSpan.FromMilliseconds(60_000 - (s.Second * 1000 + s.Millisecond) + 20);
        _saat.Start();
    }

    // ---- Müzik ----

    void MuzikDegisti()
    {
        var izinli = _u.Ayarlar.MuzikGoster && _medya.Parca is not null;
        if (izinli && _medya.Caliyor) { _muzikBekle.Stop(); _muzikGorunur = true; }
        else if (!izinli) { _muzikBekle.Stop(); _muzikGorunur = false; }
        else if (_muzikGorunur && !_muzikBekle.IsEnabled) _muzikBekle.Start(); // Duraklatınca 20 sn daha kalır.
        if (!_bekleyenler.Bos) SirayaBak();
        MuzikYaz();
        Yenile();
        if (ParcaKimligi != _siraParcasi) SirayiYenile();
    }

    void MuzikYaz()
    {
        var p = _medya.Parca;
        var aramada = Sonuclar.Children.Count > 0 || AramaNotu.Text.Length > 0;
        MuzikVar.Visibility = p is null || aramada ? Visibility.Collapsed : Visibility.Visible;
        MuzikYok.Visibility = p is null && !aramada ? Visibility.Visible : Visibility.Collapsed;
        MuzikSes.Visibility = aramada || p is null ? Visibility.Collapsed : Visibility.Visible;
        MuzikSes.Margin = new(0, 158, 0, 0);
        SiraSatiriYaz(aramada);
        RenkUygula();
        if (p is null) return;
        MuzikKisa.Text = MuzikBaslik.Text = p.Baslik;
        MuzikSanatci.Text = p.Sanatci;
        if (!ReferenceEquals((KapakBuyuk.Background as ImageBrush)?.ImageSource, p.Kapak))
            KapakKucuk.Background = KapakBuyuk.Background = p.Kapak is null ? null : new ImageBrush(p.Kapak) { Stretch = Stretch.UniformToFill };
        DugmeOynat.Content = _medya.Caliyor ? "\uE769" : "\uE768";
        DugmeOnceki.IsEnabled = _medya.OncekiVar;
        DugmeSonraki.IsEnabled = _medya.SonrakiVar || !_bekleyenler.Bos;
        DalgaKucuk.Opacity = DalgaBuyuk.Opacity = _medya.Caliyor ? 1 : 0.4;
        KonumYaz();
    }

    void KonumYaz()
    {
        var sure = _medya.Sure;
        KonumSatiri.Visibility = sure > TimeSpan.Zero ? Visibility.Visible : Visibility.Hidden;
        KonumCubuk.IsHitTestVisible = _medya.KonumDegisir;
        if (sure <= TimeSpan.Zero) return;
        KonumYazi.Text = Bicim.Sure(_medya.Konum);
        SureYazi.Text = Bicim.Sure(sure);
        if (!KonumCubuk.Surukleniyor) KonumCubuk.Deger = _medya.Konum / sure;
    }

    void RenkUygula()
    {
        Color c;
        if (_u.Ayarlar.Renk == Ayarlar.Otomatik)
            c = _medya.Parca is { } p && _u.Ayarlar.MuzikGoster ? Color.FromRgb(p.Renk.R, p.Renk.G, p.Renk.B) : Mavi;
        else
            try { c = (Color)ColorConverter.ConvertFromString(_u.Ayarlar.Renk); } catch (FormatException) { c = Mavi; }
        if (Resources["Vurgu"] is SolidColorBrush f && f.Color == c) return;
        var yeni = new SolidColorBrush(c); yeni.Freeze();
        Resources["Vurgu"] = yeni;
    }

    void OynatTikla(object s, RoutedEventArgs e) => _ = _medya.OynatDuraklat();
    void SonrakiTikla(object s, RoutedEventArgs e) => _ = SiradakineGecAsync();
    void OncekiTikla(object s, RoutedEventArgs e) => _ = _medya.Onceki();

    // ---- Uyarılar ----

    void SesDegisti()
    {
        if (Kip == Kip.Acik) { SesYaz(); return; }
        // Süren bir mesajın üstüne yazılmaz; ses göstergesi yalnızca kendini yeniler.
        if (!_u.Ayarlar.SesGoster || _gizli || _u.Ayarlar.Saklan || _uyari is { Oran: null }) return;
        var ikon = _ses.Sessiz || _ses.Seviye < 0.005 ? "\uE74F" : _ses.Seviye < 0.34 ? "\uE993" : _ses.Seviye < 0.67 ? "\uE994" : "\uE995";
        Goster(new(ikon, "", _ses.Sessiz ? "Kapalı" : $"%{_ses.Seviye * 100:0}", 1.5, Colors.White, _ses.Sessiz ? 0 : _ses.Seviye));
    }

    public void PilUyarisi(PilOlay o, int yuzde)
    {
        if (!_u.Ayarlar.PilGoster || (_u.Ayarlar.Saklan && o != PilOlay.Dusuk)) return;
        Bildir(o switch
        {
            PilOlay.SarjBasladi => new("\uEA93", "Şarj oluyor", $"%{yuzde}", 3, Yesil),
            PilOlay.SarjKesildi => new("\uE83F", "Şarj kesildi", $"%{yuzde}", 3, Colors.White),
            _ => new("\uE851", "Pil azaldı", $"%{yuzde}", 5, Kirmizi)
        });
    }

    public void CihazUyarisi(string ad, bool baglandi)
    {
        if (_u.Ayarlar.CihazGoster && !_u.Ayarlar.Saklan) Bildir(new("\uE702", ad, baglandi ? "Bağlı" : "Koptu", 3, baglandi ? Mavi : Colors.White));
    }

    public void Bildir(Uyari u)
    {
        if (_uyari is { Oran: null }) { if (_sira.Count < 5) _sira.Enqueue(u); return; }
        Goster(u);
    }

    void Goster(Uyari u)
    {
        _uyari = u;
        UyariIkon.Text = u.Ikon;
        UyariIkon.Foreground = new SolidColorBrush(u.Renk);
        UyariYazi.Text = u.Yazi;
        UyariSag.Text = u.Sag;
        UyariCubuk.Visibility = u.Oran is null ? Visibility.Collapsed : Visibility.Visible;
        UyariCubuk.Deger = u.Oran ?? 0;
        _uyariSuresi.Stop();
        _uyariSuresi.Interval = TimeSpan.FromSeconds(u.Saniye);
        _uyariSuresi.Start();
        if (Kip != Kip.Uyari) Yenile();
    }

    void UyariBitti()
    {
        _uyariSuresi.Stop();
        _uyari = null;
        if (_sira.TryDequeue(out var u)) Goster(u); else Yenile();
    }

    // ---- Açık sayfa ----

    void AyarTikla(object s, RoutedEventArgs e) { Kapat(); _u.AyarlariAc(); }
    void SesTikla(object s, RoutedEventArgs e) => _ses.SessizDegistir();

    void SaniyeTik()
    {
        if (_sekme == Sekme.Muzik) { KonumYaz(); _ = SarkiSesiOkuAsync(); return; }
        if (_sekme == Sekme.Kontrol) { KontrolTik(); return; }
        if (_sekme == Sekme.Uygulama) { _ = PencereleriOkuAsync(); return; }
        if (_sekme == Sekme.Mod) { if (_modTik++ % 3 == 0) _ = ModOkuAsync(); return; }
        _ = SistemOkuAsync();
    }

    void SesYaz()
    {
        SesDugme.Content = _ses.Sessiz || _ses.Seviye < 0.005 ? "\uE74F" : _ses.Seviye < 0.34 ? "\uE993" : _ses.Seviye < 0.67 ? "\uE994" : "\uE995";
        SesDeger.Text = !_ses.Var ? "Yok" : _ses.Sessiz ? "Kapalı" : $"%{_ses.Seviye * 100:0}";
        if (!SesCubuk.Surukleniyor) SesCubuk.Deger = _ses.Sessiz ? 0 : _ses.Seviye;
    }

    // ---- Bilgisayar modu ----

    public async Task GucHazirlaAsync()
    {
        await _u.Guc.HazirlaAsync();
        if (_u.Guc.Genel) (ModOfisAd.Text, ModOfisSimge.Text, ModOyunAd.Text, ModOyunSimge.Text) = ("Tasarruf", "\uE83E", "Dengeli", "\uE9E9");
        EsitleYaz();
        if (_u.Guc.Isik) KlavyeHazirla(_u.Guc.Klavye); else await IsikHazirlaAsync();
        _hazir = true;
        _yazilanAna = null; // Sayfa seçici yeni sayfalarla yeniden kurulur.
        if (_acik) Yenile();
        if (!_u.Guc.Genel) return;
        await _u.Guc.MarkaHazirlaAsync(); // Yardımcının yanıtı birkaç saniye sürebilir.
        EsitleYaz();
        IsikKur();
        await IsikGeriYukleAsync();
        if (_acik) Yenile();
    }

    async Task ModOkuAsync()
    {
        if (_modMesgul) return;
        _modMesgul = true;
        try
        {
            var mod = await _u.Guc.OkuAsync();
            var isi = await _u.Guc.IsiAsync();
            ModYaz(mod, isi is { } i ? IsiYazisi(i) : _u.Guc.Donanim ? ModBilgi.Text : FanModuVar ? "Windows güç modu ve fan profili" : _u.Guc.Genel ? "Windows güç modu" : "Sıcaklık bu bilgisayarda okunamıyor");
        }
        finally { _modMesgul = false; }
    }

    static string IsiYazisi(Sicaklik i) =>
        $"İşlemci {i.IslemciDerece}°, {i.IslemciFan} dev/dk" + (i.EkranDerece > 0 ? $"   ·   Ekran kartı {i.EkranDerece}°, {i.EkranFan} dev/dk" : "");

    void ModYaz(GucModu? mod, string bilgi)
    {
        _mod = mod;
        ModBilgi.Text = bilgi;
        foreach (var (d, m) in new[] { (ModOfis, GucModu.Ofis), (ModOyun, GucModu.Oyun), (ModPerformans, GucModu.Performans) })
        {
            var secili = m == mod;
            d.Background = new SolidColorBrush(Color.FromArgb((byte)(secili ? 0xE6 : 0x1F), 255, 255, 255));
            d.FontWeight = secili ? FontWeights.SemiBold : FontWeights.Normal;
            d.Foreground = secili ? Brushes.Black : Brushes.White;
        }
    }

    async void ModTikla(object s, RoutedEventArgs e)
    {
        if (_modMesgul) return;
        _modMesgul = true;
        try
        {
            var hedef = ReferenceEquals(s, ModOfis) ? GucModu.Ofis : ReferenceEquals(s, ModOyun) ? GucModu.Oyun : GucModu.Performans;
            var onceki = _mod;
            ModYaz(hedef, "Değiştiriliyor…");
            // Yardımcı kuruluysa değişiklik onun üstünden gider; böylece Excalibur'un ekranı da aynı modu gösterir.
            var sonuc = !_u.Guc.Genel && await ExcaliburKoprusu.AyarlaAsync(hedef) ? GucSonuc.Tamam : await _u.Guc.AyarlaAsync(hedef);
            ModYaz(sonuc == GucSonuc.Basarisiz ? onceki : hedef, sonuc switch
            {
                GucSonuc.Tamam => "Mod değişti",
                GucSonuc.YalnizWindows => "Windows güç modu değişti, fan profili değişmedi",
                _ => "Mod değiştirilemedi"
            });
            _modTik = 1; // Sonuç yazısı birkaç saniye kalsın.
        }
        catch (Exception ex) { Gunluk.Yaz("Mod değiştirme", ex); }
        finally { _modMesgul = false; }
    }

    bool FanModuVar => _u.Guc.Asus.Mod || _u.Guc.Marka is { Mod: true };

    void EsitleYaz()
    {
        var excalibur = ExcaliburKoprusu.ControlCenterVar && !_u.Guc.Genel;
        EsitleYazisi.Text = excalibur ? "Excalibur ekranı da değişsin (bir kez izin ister)" : "Fan profili de değişsin (bir kez izin ister)";
        EsitleSatiri.Visibility = excalibur ? ExcaliburKoprusu.Kurulu ? Visibility.Collapsed : Visibility.Visible : _u.Guc.FanIzni ? Visibility.Visible : Visibility.Collapsed;
    }

    async void EsitleTikla(object s, RoutedEventArgs e)
    {
        var mod = _mod;
        Kapat(); // Windows'un izin penceresinin önünde durmasın.
        var oldu = await MarkaKoprusu.KurAsync();
        if (oldu && _u.Guc.Genel)
        {
            await _u.Guc.MarkaHazirlaAsync();
            IsikKur();
            EsitleYaz();
            var (fan, isik) = (_u.Guc.Marka is { Mod: true }, _u.Guc.Marka is { EnParlak: > 0 });
            Bildir(fan || isik ? new("\uE73E", fan && isik ? "Fan profili ve klavye ışığı hazır" : fan ? "Fan profili hazır" : "Klavye ışığı hazır", "", 3, Yesil)
                : new("\uE783", "Bu model tanınmadı, donanıma dokunulmadı", "", 4, Kirmizi));
            return;
        }
        if (oldu && mod is { } m) await ExcaliburKoprusu.AyarlaAsync(m);
        EsitleYaz();
        Bildir(oldu ? new("\uE73E", "Excalibur ile eşitlendi", "", 3, Yesil) : new("\uE783", "İzin verilmedi", "", 3, Kirmizi));
    }

    protected override void OnClosed(EventArgs e) { base.OnClosed(e); _u.Sohbet.Durdur(); _sistem.Dispose(); Microsoft.Win32.SystemEvents.UserPreferenceChanged -= TercihDegisti; Microsoft.Win32.SystemEvents.PowerModeChanged -= UykudanDondu; _cam?.Dispose(); _cam = null; _cikinti?.Close(); }

    // ---- Önizleme ----

    /// <summary>Her hali sabit örnek veriyle çizip PNG olarak kaydeder (Kada.exe --onizleme klasör).</summary>
    internal void Onizle(string klasor)
    {
        _onizleme = true;
        CamUygula();
        _hazir = true;
        IgneYaz();
        Directory.CreateDirectory(klasor);
        void Cek(string ad)
        {
            Yenile(); AnindaOtur(); UpdateLayout();
            var zemin = new DrawingVisual();
            using (var dc = zemin.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(120, 150, 190)), null, new(0, 0, SahneEn, SahneBoy));
                dc.DrawRectangle(new VisualBrush(Sahne) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, SahneEn, SahneBoy) }, null, new(0, 0, SahneEn, SahneBoy));
            }
            GoruntuKaydet(zemin, SahneEn, SahneBoy, Path.Combine(klasor, ad + ".png"));
        }
        Cek("1-bos");
        var kapak = new DrawingVisual();
        using (var dc = kapak.RenderOpen()) dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(255, 94, 58), Color.FromRgb(120, 40, 160), 45), null, new(0, 0, 192, 192));
        var resim = new System.Windows.Media.Imaging.RenderTargetBitmap(192, 192, 96, 96, PixelFormats.Pbgra32);
        resim.Render(kapak); resim.Freeze();
        _medya.Ornek(new("Örnek şarkı adı", "Örnek sanatçı", resim, MedyaServisi.RenkBul(resim)), true, TimeSpan.FromSeconds(83), TimeSpan.FromSeconds(214));
        for (var i = 0; i < 6; i++) { DalgaKucuk.Besle(0.5, 1.3); DalgaBuyuk.Besle(0.5, 1.3); }
        Cek("2-muzik");
        _acik = true; _sekme = Sekme.Muzik; Cek("4-acik-muzik");
        _sekme = Sekme.Sistem; SistemYaz(0.23, 0.58, 9.3, 16, new(true, true, 82), new(68, 59, 3420, 3180), 0.41); Cek("7-acik-sistem");
        BolumSec(SistemBolumu.Islemci);
        SatirlariYaz([new("Model", "13th Gen Intel(R) Core(TM) i7-13620H"), new("Kullanım", "%23", 0.23), new("Hız", "4,21 GHz, temel 2,40 GHz"), new("Sıcaklık ve fan", "68°C, 3420 dev/dk"), new("Çekirdek", "10 çekirdek, 16 iş parçacığı"), new("Önbellek", "L2 9,5 MB, L3 24 MB"), new("Çalışan", "284 işlem, 4.120 iş parçacığı"), new("Açık kalma süresi", "3 sa 12 dk")]); Cek("7-sistem-islemci");
        BolumSec(SistemBolumu.Disk);
        SatirlariYaz([new("C: Windows", "118 GB boş / 476 GB", 0.75), new("D: Oyunlar", "1,21 TB boş / 1,82 TB", 0.34), new("Okuma", "12,4 MB/sn"), new("Yazma", "0 B/sn"), new("Çok uzun adı olan bir disk modeli 1TB", "954 GB, NVMe SSD, sağlıklı")]); Cek("7-sistem-disk");
        BolumSec(SistemBolumu.Genel);
        EsitleSatiri.Visibility = Visibility.Visible;
        _sekme = Sekme.Mod; ModYaz(GucModu.Oyun, IsiYazisi(new(68, 59, 3420, 3180))); Cek("7b-acik-mod");
        _sekme = Sekme.Muzik;
        SonucYaz([new("aaaaaaaaaaa", "Örnek şarkı", "Örnek sanatçı • Albüm • 3:54", null), new("bbbbbbbbbbb", "Çok uzun adı olan ve satıra sığmayan bir örnek şarkı daha", "Başka sanatçı • Çok uzun bir albüm adı daha • 4:38", null), new("ccccccccccc", "Üçüncü şarkı", "Sanatçı • 3:56", null), new("ddddddddddd", "Dördüncü şarkı", "Sanatçı • 3:40", null)]);
        AramaKutusu.Text = "örnek"; Cek("7d-arama-sonuc"); SonucYaz([]); AramaKutusu.Clear();
        _siradakiler = [.. Enumerable.Range(1, 5).Select(i => new SiraSatir(new("aaaaaaaaaaa", $"Sıradaki örnek şarkı {i}", "Örnek sanatçı • 3:54", null), () => Task.CompletedTask, () => Task.CompletedTask))];
        MuzikYaz(); Cek("7d-sira-satiri"); _siraAcik = true; SirayiYaz(); MuzikYaz(); Cek("7d-sira"); SirayiKapat(); MuzikYaz();
        _pencereler = [.. Enumerable.Range(1, 10).Select(i => new AcikPencere(i, $"{(char)(64 + i)} uygulaması", null))];
        PencereleriYaz(); _sekme = Sekme.Uygulama; Cek("7e-uygulamalar");
        SikYaz([.. Enumerable.Range(1, 12).Select(i => new SikUygulama(i % 3 == 0 ? "Uzun adlı bir uygulama" : $"{(char)(64 + i)} uygulaması", "k" + i, "", null))]); _sekme = Sekme.Sik; Cek("7e-sik");
        _sekme = Sekme.YapayZeka; YzDurumYaz(); Cek("7f-yz");
        YzBalon("Kahve makinesi kireci en kolay nasıl temizlenir?", true); YzBalon("Yarı yarıya su ve beyaz sirke karışımını hazneye doldur, makineyi kahvesiz çalıştır. 15 dakika beklet, sonra iki kez temiz suyla çalıştırıp durula.\n\nKireç çoksa işlemi bir kez daha tekrarla. Kullanım kılavuzunda sirke yasaksa özel kireç çözücü kullan.", false);
        YzDugmeleriYaz(); Cek("7f-yz-cevap");
        foreach (var m in new[] { "Kopyalanmış uzunca bir metin örneği, satıra sığmayınca üç noktayla kesilir ve taşmaz", "https://ornek.com", "Üçüncü" }) _u.Pano.Gecmis.Ekle(PanoGecmisi.Metin(m)!);
        _u.Pano.Gecmis.Ekle(PanoGecmisi.Dosyalar([@"C:\Belgeler\rapor.docx", "b"])!);
        _u.Pano.Gecmis.Ekle(new(PanoTuru.Resim, "r", "Resim, 1920 × 1080", resim, resim));
        PanoYaz(); _sekme = Sekme.Pano; Cek("7g-pano");
        RafYaz(); _sekme = Sekme.Raf; Cek("7h-raf-bos");
        _u.Ayarlar.Raf = [.. Enumerable.Range(1, 7).Select(i => $@"C:\Belgeler\uzun adlı ödev dosyası {i}.pdf")]; RafYaz(); Cek("7i-raf");
        KlavyeHazirla(new(50)); _sekme = Sekme.Klavye; Cek("7l-klavye");
        KlavyeHazirla(new(61)); Cek("7m-klavye-tek");
        IsikKur(); Cek("7n-klavye-yok"); _onizlemeIsik = true; IsikKur(); Cek("7n-klavye-ite"); _onizlemeIsik = false;
        _mikrofonSessiz = false; MikrofonYaz();
        _durum = new(true, "Ev internetim 5G", true, 0.7, false); _sekme = Sekme.Kontrol; KontrolYaz(); Cek("5-kontrol");
        _durum = _durum with { Bluetooth = false, EtkinNokta = true }; _mikrofonSessiz = true; _mikrofonKullanan = ["Discord"]; _kameraKullanan = ["Zoom"]; MikrofonYaz(); _diger = true; KontrolYaz(); Cek("5-kontrol-diger");
        CikislariYaz([new("a", "Hoparlör (Realtek(R) Audio)", true), new("b", "Kulaklık (Kablosuz)", false), new("c", "HDMI (NVIDIA High Definition Audio)", false)]); Cek("5-kontrol-cikis"); CikislariKapat(); _diger = false; KontrolYaz();
        ListeAc(ListeTuru.Wifi); _listeOkundu = true;
        _aglar = [new("Ev internetim 5G", 92, AgGuvenligi.Parola, true, "a", 7, 4), new("Ev internetim", 70, AgGuvenligi.Parola, false, "b", 7, 4), new("Komşu ağının çok uzun adı var burada", 45, AgGuvenligi.Parola, false, null, 9, 4), new("Kafe", 30, AgGuvenligi.Acik, false, null, 1, 0), new("Okul", 12, AgGuvenligi.Kurumsal, false, null, 6, 4), new("Sonuncu", 8, AgGuvenligi.Parola, false, null, 7, 4)];
        ListeYaz(true); Cek("5-wifi"); _parolaAgi = _aglar[2]; (_notAd, _not) = ("Ev internetim", "Bağlanamadı"); ListeYaz(true); Cek("5-wifi-parola");
        _parolaAgi = null; _wifiSonuc = WifiSonuc.KonumIzni; ListeYaz(true); Cek("5-wifi-izin");
        _durum = _durum with { Bluetooth = true }; ListeAc(ListeTuru.Bluetooth); _listeOkundu = true;
        _cihazlar = [new("WH-1000XM4", BtTuru.Ses, true, true, Guid.NewGuid(), "1"), new("Telefonum", BtTuru.Telefon, false, true, Guid.NewGuid(), "2"), new("Xbox kolu", BtTuru.OyunKolu, false, true, Guid.NewGuid(), "3"), new("Fare", BtTuru.Fare, true, true, Guid.NewGuid(), "4")];
        ListeYaz(true); Cek("5-bluetooth"); ListeKapat(); KontrolYaz();
        _acik = false; Cek("7k-muzik-noktali"); _acik = true;
        _acik = false; Goster(new("\uE994", "", "%45", 60, Colors.White, 0.45)); Cek("8-ses");
        _uyari = null; Goster(new("\uE702", "Kablosuz kulaklık", "Bağlı", 60, Mavi)); Cek("9-cihaz");
        _uyari = null;
        _u.Ayarlar.AdaRengi = "#1E3A8A"; CamUygula(); _acik = true; _sekme = Sekme.Kontrol; Cek("9b-renk");
    }

    internal static void GoruntuKaydet(Visual v, double en, double boy, string yol)
    {
        var r = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(en * 2), (int)(boy * 2), 192, 192, PixelFormats.Pbgra32);
        r.Render(v);
        var k = new System.Windows.Media.Imaging.PngBitmapEncoder();
        k.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r));
        using var f = File.Create(yol);
        k.Save(f);
    }
}
