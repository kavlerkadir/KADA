using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kada.Core;
using Kada.Linux;

namespace Kada.Arayuz;

public enum Sayfa { Kontrol, Muzik, Uygulama, Pano, Pc, YapayZeka }

public sealed partial class AdaPenceresi : Window
{
    const double En = 480, Kenar = 10;
    readonly Uygulama _u;
    readonly CikintiPenceresi _cikinti = new();
    readonly Border _hap;
    readonly Panel _acik = new(), _govde = new() { Margin = new(22, 6, 22, 14) };
    readonly SerbestPanel _alt = new() { Margin = new(0, 46, 0, 0) };
    readonly Grid _bildirim = new() { Width = 270, Height = 42 };
    readonly TextBlock _saat = Kur.Yazi(renk: Renkler.Soluk);
    readonly Dictionary<Sayfa, (Dugme Dugme, IBrush Renk, Func<Control> Kur)> _sekmeler = [];
    readonly Dictionary<Sayfa, Control> _sayfalar = [];
    readonly DispatcherTimer _kapanma = new() { Interval = TimeSpan.FromMilliseconds(450) }, _bildirimSuresi = new(), _tik = new() { Interval = TimeSpan.FromSeconds(1) }, _daralt = new() { Interval = TimeSpan.FromMilliseconds(260) };
    Dugme _igne = null!;
    bool _sabit, _tamEkran, _uzerinde, _surukleniyor;
    int _tikSayisi;

    public bool Acik { get; private set; }
    Sayfa _sayfa = Sayfa.Kontrol;

    public static void Cercevesiz(Window w)
    {
        w.WindowDecorations = WindowDecorations.None; w.CanResize = false; w.ShowInTaskbar = false; w.ShowActivated = false; w.Topmost = true; w.Title = "KADA"; w.Icon = Uygulama.Simge();
        w.TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; w.Background = Brushes.Transparent; w.WindowStartupLocation = WindowStartupLocation.Manual; w.FontFamily = "Inter"; w.FontSize = 13;
        // Alt+F4 ya da pencere yöneticisi adayı yok etmesin; uygulama yalnızca "çık" ile kapanır.
        w.Closing += (_, e) => { if (e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return; e.Cancel = true; (w as AdaPenceresi)?.Kapat(); };
    }

    public AdaPenceresi(Uygulama u)
    {
        _u = u;
        Cercevesiz(this);
        Width = En + 2 * Kenar;
        _hap = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Width = En, CornerRadius = new(34), BorderThickness = new(1), BorderBrush = Renkler.Beyaz(0x26), ClipToBounds = true,
            Transitions = [new DoubleTransition { Property = HeightProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() }, new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() }, new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }],
            Child = new Panel { Children = { _acik, _bildirim } }
        };
        Content = _hap;
        SekmeleriKur();
        BildirimKur();
        _siraTik.Tick += (_, _) => SirayaBak();
        _yazmaBekle.Tick += (_, _) => { _yazmaBekle.Stop(); _ = AraAsync(); };
        RenkUygula();
        // İmlecin altındaki öğe silinince de "çıktı" gelir; imleç hâlâ adanın üstündeyse kapanmaz, ayrılması beklenir.
        _kapanma.Tick += (_, _) => { if (Acik && !_uzerinde && ImlecUstunde) return; _kapanma.Stop(); if (!_uzerinde && !_sabit && !_surukleniyor && !Yaziyor) Kapat(); };
        _daralt.Tick += (_, _) => { _daralt.Stop(); if (Acik) Height = _hap.Height + 4; else if (!_bildirim.IsVisible) Hide(); };
        _bildirimSuresi.Tick += (_, _) => { _bildirimSuresi.Stop(); if (Acik || !_bildirim.IsVisible) return; _bildirim.IsVisible = false; _hap.Opacity = 0; _daralt.Start(); };
        _tik.Tick += (_, _) => Tikla();
        PointerEntered += (_, _) => { _uzerinde = true; _kapanma.Stop(); if (!Acik && _bildirim.IsVisible) Ac(); };
        PointerExited += (_, _) => { _uzerinde = false; if (Acik) { _kapanma.Stop(); _kapanma.Start(); } };
        Deactivated += (_, _) => { if (Acik && !_uzerinde && !_sabit) _kapanma.Start(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Kapat(); } };
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, (_, e) => { _kapanma.Stop(); e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None; if (e.DragEffects != DragDropEffects.None && (_sayfa != Sayfa.Pano || !_rafSecili)) RafGoster(); });
        DragDrop.AddDragEnterHandler(this, (_, _) => _kapanma.Stop()); // İçerideki öğeler arasında geçerken önce "çıktı", sonra "girdi" gelir.
        DragDrop.AddDragLeaveHandler(this, (_, _) => _kapanma.Start());
        DragDrop.AddDropHandler(this, (_, e) => { RafaEkle(e.DataTransfer.TryGetFiles()?.Select(f => f.Path.LocalPath) ?? []); _kapanma.Start(); });
    }

    bool ImlecUstunde => _u.X11.Imlec() is { } i && new Rect(_hap.Bounds.Size).Contains(_hap.PointToClient(new(i.X, i.Y)));
    bool Yaziyor => IsActive && FocusManager?.GetFocusedElement() is TextBox { Text.Length: > 0 };

    public void Basla()
    {
        _cikinti.Degildi += () => { if (!_tamEkran) Ac(); };
        _cikinti.Opened += (_, _) => Yerlestir();
        CikintiYenile();
        Screens.Changed += (_, _) => Yerlestir();
        ServisleriBagla();
    }

    /// <summary>GNOME'un üst çubuğu pencerelerin önünde durur; ada çalışma alanının en üstüne yerleşir.</summary>
    void Yerlestir()
    {
        var ekran = Screens.All.FirstOrDefault(s => s.DisplayName == _u.Ayarlar.Monitor) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
        if (ekran is null) return;
        var (a, o) = (ekran.WorkingArea, ekran.Scaling);
        var orta = a.X + a.Width * _u.Ayarlar.YatayKonum;
        int X(double en) => (int)Math.Clamp(orta - en * o / 2, a.X, Math.Max(a.X, a.Right - en * o));
        Position = new(X(Width), a.Y + (int)(_u.Ayarlar.UstBosluk * o));
        _cikinti.Position = new(X(_cikinti.Width), a.Y);
    }

    public void CikintiYenile()
    {
        _cikinti.Gorunsun = _u.Ayarlar.Cikinti;
        if (_tamEkran || Acik) _cikinti.Hide(); else { _cikinti.Show(); Yerlestir(); }
    }

    public void AyarlarDegisti() { RenkUygula(); CikintiYenile(); TuslariKur(); _u.Medya.Tercih = _u.Muzik?.Kaynak; MuzikAdiYaz(); }

    void RenkUygula()
    {
        if (!Color.TryParse(_u.Ayarlar.AdaRengi, out var r)) r = Colors.Black;
        _hap.Background = new SolidColorBrush(Color.FromArgb(_u.Ayarlar.Cam ? (byte)0xF0 : (byte)0xFF, r.R, r.G, r.B));
    }

    public void AcKapa() { if (Acik) Kapat(); else { Ac(); Activate(); } }

    public void Ac()
    {
        if (Acik) return;
        Acik = true;
        _bildirim.IsVisible = false; _acik.IsVisible = true;
        _kapanma.Stop(); _daralt.Stop();
        _hap.CornerRadius = new(34);
        if (!IsVisible) (_hap.Width, _hap.Height, _hap.Opacity) = (300, 40, 0);
        SayfaAc(_yzOkunmadi ? Sayfa.YapayZeka : _sayfa);
        Show(); Yerlestir();
        _cikinti.Hide();
        (_hap.Width, _hap.Opacity) = (En, 1);
        _tikSayisi = 0; Tikla(); _tik.Start();
    }

    public void Kapat()
    {
        if (!Acik) return;
        Acik = false; _sabit = false; IgneYaz();
        _tik.Stop(); _kapanma.Stop();
        SayfaKapandi();
        (_hap.Width, _hap.Height, _hap.Opacity) = (300, 40, 0);
        _daralt.Stop(); _daralt.Start();
        CikintiYenile();
    }

    void SekmeleriKur()
    {
        var sekme = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(20, 11, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        void Ekle(Sayfa s, char k, string ad, string r1, string r2, Func<Control> kur)
        {
            var d = new Dugme(new Simge(k, 16), () => SayfaAc(s), ad, 10) { Width = 30, Height = 30 };
            _sekmeler[s] = (d, Renkler.Gecis(r1, r2), kur);
            sekme.Children.Add(d);
        }
        Ekle(Sayfa.Kontrol, '\uE9E9', "Hızlı ayarlar", "#4DA3FF", "#0A6CF0", KontrolSayfasi);
        Ekle(Sayfa.Muzik, '\uE8D6', "Müzik", "#FF5C7A", "#E0284F", MuzikSayfasi);
        Ekle(Sayfa.Uygulama, '\uE71D', "Uygulamalar", "#FF8A4D", "#E3541A", UygulamaSayfasi);
        Ekle(Sayfa.Pano, '\uE77F', "Pano ve dosya rafı", "#FFB340", "#E08600", PanoSayfasi);
        Ekle(Sayfa.Pc, '\uE7F8', "Bilgisayar", "#4CD471", "#1D9E43", PcSayfasi);
        Ekle(Sayfa.YapayZeka, '\uE8BD', "Yapay zekâ", "#B388FF", "#7A4DE0", YzSayfasi);
        _igne = Kur.Ikon('\uE718', () => { _sabit = !_sabit; IgneYaz(); }, "Adayı açık tut", en: 28);
        var sag = Kur.Dizi(Orientation.Horizontal, 2, _saat, _igne, Kur.Ikon('\uE713', () => { Kapat(); _u.AyarlariAc(); }, "Ayarlar", en: 28)).Yer(HorizontalAlignment.Right, VerticalAlignment.Top, new(0, 11, 16, 0));
        _saat.Margin = new(0, 0, 6, 0);
        _govde.VerticalAlignment = VerticalAlignment.Top;
        _alt.Children.Add(_govde);
        _alt.BoyDegisti += BoyAyarla;
        _acik.Width = En - 2;
        _acik.Children.AddRange([sekme, sag, _alt]);
        IgneYaz();
    }

    void IgneYaz() => ((Simge)_igne.Child!).Kod = _sabit ? '\uE77A' : '\uE718';

    void SayfaAc(Sayfa s)
    {
        if (!_sayfalar.TryGetValue(s, out var c)) { c = _sayfalar[s] = _sekmeler[s].Kur(); c.VerticalAlignment = VerticalAlignment.Top; _govde.Children.Add(c); }
        _sayfa = s;
        foreach (var (k, v) in _sekmeler) { v.Dugme.Zemin = k == s ? v.Renk : Brushes.Transparent; v.Dugme.Child!.Opacity = k == s ? 1 : 0.72; }
        foreach (var (k, v) in _sayfalar) v.IsVisible = k == s;
        SayfaYenile();
        BoyAyarla();
    }

    /// <summary>Her sayfa kendi içeriği kadar yer kaplar.</summary>
    void BoyAyarla()
    {
        if (!Acik) return;
        if (_alt.Boy <= 0) return;
        var boy = Math.Round(46 + _alt.Boy + 2);
        _daralt.Stop();
        if (boy + 4 > Height || !double.IsFinite(Height)) Height = boy + 4;
        _hap.Height = boy;
        _daralt.Start();
    }

    void Tikla()
    {
        _saat.Text = DateTime.Now.ToString("HH:mm");
        if (_sayfa == Sayfa.Muzik) { MuzikKonumYaz(); if (ParcaKimligi != _siraParcasi) _ = SirayiOkuAsync(); _ = SarkiSesiOkuAsync(); }
        if (_sayfa == Sayfa.Pc) _ = PcOlcAsync();
        if (_tikSayisi++ % 4 == 3 && _sayfa is Sayfa.Kontrol) _ = KontrolYenileAsync();
        if (_tikSayisi % 2 == 0 && _sayfa == Sayfa.Uygulama) _ = PencereleriYenileAsync();
    }

    void SayfaYenile()
    {
        switch (_sayfa)
        {
            case Sayfa.Kontrol: ListeyiKapat(); _ = KontrolYenileAsync(); break;
            case Sayfa.Muzik: MuzikYaz(); _ = SirayiOkuAsync(); break;
            case Sayfa.Uygulama: _ = UygulamaYenileAsync(); break;
            case Sayfa.Pano: PanoYaz(); break;
            case Sayfa.Pc: PcAcildi(); break;
            case Sayfa.YapayZeka: YzAcildi(); break;
        }
    }

    void SayfaKapandi() => ListeyiKapat();

    // Bildirim: ada kapalıyken kısa süre görünen küçük kapsül.
    readonly Simge _bIkon = new('\uE8D6', 17);
    readonly TextBlock _bYazi = Kur.Yazi(), _bSag = Kur.Yazi(kalin: true);
    readonly Cubuk _bCubuk = new() { Salt = true, Height = 16 };

    void BildirimKur()
    {
        _bildirim.IsVisible = false; _bildirim.HorizontalAlignment = HorizontalAlignment.Center; _bildirim.VerticalAlignment = VerticalAlignment.Top;
        _bildirim.Children.AddRange([_bIkon.Yer(HorizontalAlignment.Left, kenar: new(16, 0, 0, 0)), _bYazi.Yer(kenar: new(46, 0, 62, 0)), _bCubuk.Yer(kenar: new(46, 0, 64, 0)), _bSag.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 18, 0))]);
    }

    public void Bildir(char ikon, string yazi, string sag = "", double saniye = 2.5, IBrush? renk = null, double? oran = null)
    {
        if (Acik || _tamEkran) return;
        (_bIkon.Kod, _bIkon.Renk, _bYazi.Text, _bSag.Text) = (ikon, renk ?? Brushes.White, oran is null ? yazi : "", sag);
        _bCubuk.IsVisible = oran is not null; _bCubuk.Oran = oran ?? 0;
        _bYazi.Margin = new(46, 0, sag.Length == 0 ? 18 : 62, 0);
        _daralt.Stop();
        _acik.IsVisible = false; _bildirim.IsVisible = true;
        _hap.CornerRadius = new(21);
        (_hap.Width, _hap.Height) = (272, 44);
        Height = 48;
        if (!IsVisible) { _hap.Opacity = 0; Show(); Yerlestir(); }
        _hap.Opacity = 1;
        _bildirimSuresi.Stop(); _bildirimSuresi.Interval = TimeSpan.FromSeconds(saniye); _bildirimSuresi.Start();
    }

    // Servis olayları arka planda gelir; arayüz iş parçacığına alınır.
    SesDurumu? _ses; string? _sonParca; bool _servisHazir;
    readonly PilTakip _pil = new();

    void ServisleriBagla()
    {
        void Ui(Action a) => Dispatcher.UIThread.Post(a);
        _u.Ses.Degisti += () => Ui(SesDegisti);
        _u.Medya.Degisti += () => Ui(MuzikDegisti);
        _u.X11.KisayolBasildi += k => Ui(() => TusaBasildi(k));
        _u.X11.PanoDegisti += () => Ui(() => _ = PanoOkuAsync());
        var bekliyor = 0;
        _u.X11.PencereDegisti += () => { if (Interlocked.Exchange(ref bekliyor, 1) == 0) _ = Task.Run(async () => { await Task.Delay(150); Interlocked.Exchange(ref bekliyor, 0); PencereDegisti(); }); };
        _u.X11.Basla(Tuslar());
        _u.Medya.Tercih = _u.Muzik?.Kaynak;
        _u.Ses.Basla();
        _ = _u.Medya.BaslaAsync();
        var pil = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        void PilBak()
        {
            if (DonanimServisi.Pil() is not { } p) { pil.Stop(); return; }
            var o = _pil.Guncelle(p.Prizde, p.Yuzde);
            if (o == PilOlay.Yok || !_u.Ayarlar.PilGoster) return;
            var (k, s, r) = o switch { PilOlay.SarjBasladi => ('\uEA93', "Şarj oluyor", Renkler.Yesil), PilOlay.SarjKesildi => ('\uE83F', "Pilde çalışıyor", Brushes.White), _ => ('\uE851', "Pil azaldı", Renkler.Kirmizi) };
            Bildir(k, s, $"%{p.Yuzde}", 3, r);
        }
        pil.Tick += (_, _) => PilBak();
        pil.Start(); PilBak();
        DispatcherTimer.RunOnce(() => _servisHazir = true, TimeSpan.FromSeconds(2)); // Açılıştaki ilk okumalar bildirim sayılmaz.
    }

    string? _sonSinif;
    void PencereDegisti()
    {
        var (tam, sinif) = (_u.X11.TamEkran(), _u.X11.EtkinSinif());
        if (sinif is not null && sinif != _sonSinif) { _sonSinif = sinif; if (_u.Uygulamalar.PencereninUygulamasi(sinif) is { } u) _u.Uygulamalar.Say(u.Kimlik); }
        Dispatcher.UIThread.Post(() =>
        {
            tam &= _u.Ayarlar.TamEkrandaGizle;
            if (tam != _tamEkran) { _tamEkran = tam; CikintiYenile(); }
            if (Acik && _sayfa == Sayfa.Uygulama) _ = PencereleriYenileAsync();
        });
    }

    void SesDegisti()
    {
        var (eski, yeni) = (_ses, _u.Ses.Durum);
        _ses = yeni;
        SesYaz();
        if (!_servisHazir || eski is null || yeni is null) return;
        if (_u.Ayarlar.SesGoster && (eski.Yuzde != yeni.Yuzde || eski.Kapali != yeni.Kapali)) Bildir(SesSimgesi(yeni), "", yeni.Kapali ? "Kapalı" : $"%{yeni.Yuzde}", 1.6, oran: yeni.Kapali ? 0 : yeni.Yuzde / 100.0);
        if (eski.MikrofonKapali != yeni.MikrofonKapali) Bildir(yeni.MikrofonKapali ? '\uF781' : '\uE720', yeni.MikrofonKapali ? "Mikrofon kapalı" : "Mikrofon açık", saniye: 2, renk: yeni.MikrofonKapali ? Renkler.Kirmizi : Renkler.Yesil);
        else if (_u.Ayarlar.GizlilikGoster && yeni.MikrofonuKullanan.Except(eski.MikrofonuKullanan).FirstOrDefault() is { } ad) Bildir('\uE720', $"{ad} mikrofonu kullanıyor", saniye: 3, renk: Renkler.Turuncu);
    }

    void MuzikDegisti()
    {
        if (_sayfa == Sayfa.Muzik) MuzikYaz();
        var d = _u.Medya.Durum;
        var parca = d is { Caliyor: true } ? d.Baslik + "\n" + d.Sanatci : null;
        if (parca is not null && parca != _sonParca && _servisHazir && _u.Ayarlar.MuzikGoster) Bildir('\uE8D6', d!.Sanatci.Length > 0 ? $"{d.Baslik} · {d.Sanatci}" : d.Baslik, saniye: 3.5);
        _sonParca = parca ?? _sonParca;
    }

    static char SesSimgesi(SesDurumu? s) => s is null or { Kapali: true } ? '\uE74F' : s.Yuzde == 0 ? '\uE993' : s.Yuzde < 50 ? '\uE994' : '\uE995';
    public async void MikrofonTikla() => await _u.Ses.MikrofonKapatAsync();
}
