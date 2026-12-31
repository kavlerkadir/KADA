using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Şarkı arama ve açık uygulamalar sayfaları.</summary>
public partial class AdaPenceresi
{
    bool _yaziyor, _listeMesgul;
    IntPtr _oncekiPencere;
    CancellationTokenSource? _arama;
    readonly Dictionary<IntPtr, BitmapSource?> _simgeler = [];
    List<AcikPencere> _pencereler = [];

    // ---- Klavye odağı: ada yalnızca yazı kutusu kullanılırken odak alır ----

    void YaziBasladi(object s, MouseButtonEventArgs e) => YaziyaGec((TextBox)s);

    void YaziyaGec(Control kutu) { OdakAl(); Keyboard.Focus(kutu); }

    void OdakAl()
    {
        if (_yaziyor) return;
        _yaziyor = true;
        _oncekiPencere = Native.GetForegroundWindow();
        var stil = Native.GetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE, (IntPtr)(stil & ~Native.WS_EX_NOACTIVATE));
        Activate();
    }

    void YaziyiBirak(bool oncekineDon)
    {
        if (!_yaziyor) return;
        _yaziyor = false;
        Keyboard.ClearFocus();
        var stil = Native.GetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_tutamac, Native.GWL_EXSTYLE, (IntPtr)(stil | Native.WS_EX_NOACTIVATE));
        if (oncekineDon && IsActive && _oncekiPencere != 0) PencereServisi.OneGetir(_oncekiPencere); // Tam ekran oyun odağı kaybedince küçülmüş olabilir.
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!_yaziyor) return;
        YaziyiBirak(false);
        if (_sabit || !IsMouseOver) Kapat();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _yaziyor) { e.Handled = true; Kapat(); return; }
        base.OnPreviewKeyDown(e);
    }

    void KutuDegisti(object s, TextChangedEventArgs e)
    {
        AramaIpucu.Visibility = AramaKutusu.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        AramaSil.Visibility = AramaKutusu.Text.Length > 0 || Sonuclar.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        YzIpucu.Visibility = YzKutusu.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (ReferenceEquals(s, AramaKutusu)) YazarkenAra();
    }

    // ---- Şarkı arama ----

    readonly System.Windows.Threading.DispatcherTimer _yazmaBekle = new();
    /// <summary>Sonuçları ekranda olan yazı; aynı yazı ikinci kez aranmaz.</summary>
    string _aranan = "";

    void AramaTus(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; _yazmaBekle.Stop(); _ = AraAsync(enter: true); } }

    /// <summary>Yazarken, kısa bir duraklamada sonuçlar kendiliğinden gelir.</summary>
    void YazarkenAra()
    {
        _yazmaBekle.Stop();
        if (_onizleme) return;
        var yazi = AramaKutusu.Text.Trim();
        if (yazi.Length == 0)
        {
            _arama?.Cancel(); _aranan = "";
            if (_siraAcik || Sonuclar.Children.Count == 0 && AramaNotu.Text.Length == 0) return;
            SonucYaz([]); AramaNotu.Text = ""; MuzikYaz(); Yenile();
            return;
        }
        if (yazi.Length < 2 || yazi == _aranan) return;
        _yazmaBekle.Interval = _u.Muzik?.YazmaBeklemesi ?? TimeSpan.FromMilliseconds(300);
        _yazmaBekle.Start();
    }

    void AramaSilTikla(object s, RoutedEventArgs e) { AramayiBitir(); Yenile(); }

    void AramayiBitir()
    {
        _arama?.Cancel(); _yazmaBekle.Stop(); _aranan = ""; _siraAcik = false;
        SonucYaz([]); AramaNotu.Text = "";
        AramaKutusu.Clear();
        AramaSil.Visibility = Visibility.Collapsed;
        MuzikYaz();
    }

    // ---- YouTube hesabı ----

    bool _girisSoruldu;
    bool Tarayicida => _u.Ayarlar.YtTarayici || !YtMuzikServisi.Var;
    bool GirisGerek => !Tarayicida && !_u.YtMuzik.HesapVar;

    /// <summary>Müzik sayfasındaki yazıları seçili uygulamaya göre yeniler.</summary>
    public void HesapYaz()
    {
        var m = _u.Muzik;
        AramaIpucu.Text = m is null ? "Şarkı ya da sanatçı ara" : m.Kimlik == MuzikUygulamasi.Diger ? "Aramak için ayarlardan müzik uygulamanı seç" : $"{m.Yerde} şarkı ara";
        AramaKutusu.IsEnabled = m?.Kimlik != MuzikUygulamasi.Diger;
        YtDugme.Content = m is null ? "Müzik uygulamanı seç" : m.Kimlik == MuzikUygulamasi.Diger ? "Müzik ayarları" : m.Kimlik == MuzikUygulamasi.YouTubeMusic && GirisGerek ? "YouTube hesabına bağlan" : m.AcYazisi;
    }

    async void YtGosterTikla(object s, RoutedEventArgs e)
    {
        Kapat();
        if (_u.Muzik is not { Kimlik: not MuzikUygulamasi.Diger } m) { _u.AyarlariAc(muzik: true); return; }
        if (m.Kimlik != MuzikUygulamasi.YouTubeMusic) { UygulamadaAc(m.Sema is { } sema ? sema + ":" : null, m.Site); return; }
        if (Tarayicida) TarayicidaAc("https://music.youtube.com/");
        else if (GirisGerek && !await _u.YtMuzik.OturumBulAsync()) await HesabaBaglanAsync();
        else await Calistir(_u.YtMuzik.GosterAsync, "YouTube Music açılamadı");
    }

    void TarayicidaAc(string adres)
    {
        try { Process.Start(new ProcessStartInfo(adres) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) { Gunluk.Yaz("Tarayıcı açılamadı", e); Bildir(new("\uE783", "Tarayıcı açılamadı", "", 4, Kirmizi)); }
    }

    /// <summary>Google'ın giriş sayfasını açar. Google bu pencerede girişe izin vermezse şarkılar kullanıcının tarayıcısına geçer.</summary>
    public async Task HesabaBaglanAsync()
    {
        _girisSoruldu = true;
        if (await _u.YtMuzik.OturumBulAsync()) return;
        Kapat();
        Bildir(new("\uE8D6", "Açılan pencerede hesabına gir", "", 5, Mavi));
        var sonuc = GirisSonucu.Vazgecti;
        if (!await Calistir(async () => sonuc = await _u.YtMuzik.GirisAsync(), "YouTube Music açılamadı")) return;
        if (sonuc == GirisSonucu.Tamam) Bildir(new("\uE73E", "YouTube hesabın bağlandı", "", 3, Yesil));
        else if (sonuc == GirisSonucu.Reddedildi)
        {
            _u.Ayarlar.YtTarayici = true; _u.AyarDegisti();
            Bildir(new("\uE783", "Google izin vermedi, tarayıcın kullanılacak", "", 5, Mavi));
        }
    }

    async Task AraAsync(bool enter = false)
    {
        var sorgu = AramaKutusu.Text.Trim();
        if (sorgu.Length == 0) return;
        _arama?.Cancel();
        var iptal = (_arama = new()).Token;
        _siraAcik = false;
        if (_u.Muzik is not { } m) { UygulamaSor(); return; }
        if (m.Kimlik == MuzikUygulamasi.Diger) return;
        var iceride = SirayaEklenir(m);
        if (enter && !iceride) { UygulamadaAra(m, sorgu); return; }
        // Yazarken eski sonuçlar yenileri gelene kadar kalır; liste her harfte yanıp sönmesin.
        if (Sonuclar.Children.Count == 0) { AramaNotu.Text = "Aranıyor…"; MuzikYaz(); Yenile(); }
        try
        {
            var sonuc = m.Kimlik switch
            {
                MuzikUygulamasi.YouTubeMusic => await _u.YtMuzik.AraAsync(sorgu, iptal),
                MuzikUygulamasi.Spotify when iceride => await _u.Spotify.AraAsync(sorgu, iptal),
                _ => await MuzikArama.AraAsync(iceride ? m.Kimlik : MuzikUygulamasi.Deezer, sorgu, iptal)
            };
            if (iptal.IsCancellationRequested) return;
            _aranan = sorgu;
            SonucYaz(sonuc);
            AramaNotu.Text = sonuc.Count == 0 ? "Sonuç bulunamadı" : "";
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { return; }
        catch (SpotifyHatasi e) { Gunluk.Yaz($"Spotify arama: {e.Message}"); SonucYaz([]); AramaNotu.Text = e.Yazi; }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException)
        {
            Gunluk.Yaz($"Şarkı arama: {e.GetType().Name}"); // Hata iletisi arananı içerebilir.
            SonucYaz([]);
            AramaNotu.Text = "Arama yapılamadı";
        }
        MuzikYaz(); Yenile();
    }

    void UygulamadaAra(MuzikBilgisi m, string yazi)
    {
        var (uygulama, web) = m.AramaSayfasi(yazi);
        AramayiBitir(); Kapat();
        UygulamadaAc(uygulama, web);
    }

    void SonucYaz(IReadOnlyList<SarkiSonucu> liste)
    {
        Sonuclar.Children.Clear();
        if (liste.Count == 0 || _u.Muzik is not { } m && !_onizleme) return;
        m = _u.Muzik ?? MuzikBilgisi.Al(MuzikUygulamasi.YouTubeMusic);
        var eklenir = SirayaEklenir(m);
        foreach (var s in liste)
        {
            var satir = SarkiSatiri(s, eklenir ? () => CalAsync(s) : () => { UygulamadaAra(m, MuzikBilgisi.AramaYazisi(s)); return Task.CompletedTask; });
            if (eklenir) satir.Children.Add(SatirDugmesi("\uE710", $"Sıraya ekle: {s.Baslik}", async d =>
            {
                d.IsEnabled = false;
                if (await SirayaEkleAsync(s)) ((Simge)d.Content).Text = "\uE73E"; else d.IsEnabled = true;
            }));
            Sonuclar.Children.Add(satir);
        }
        if (eklenir) return;
        var not = new TextBlock { Text = $"Seçtiğin şarkı {m.Yerde} aranır." + (m.Kimlik == MuzikUygulamasi.Spotify ? " Buradan çalmak ve sıra için ayarlardan bağlan." : $" {m.Ad} sıraya eklemeye izin vermiyor."), Height = 24, Margin = new(12, 6, 12, 0), FontSize = 11 };
        not.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
        Sonuclar.Children.Add(not);
    }

    /// <summary>Kapak, ad ve ayrıntıdan oluşan satır; sağına düğme eklenebilir.</summary>
    Grid SarkiSatiri(SarkiSonucu s, Func<Task>? tik)
    {
        var izgara = new Grid { Width = 420, Height = 40 };
        izgara.Children.Add(new Border
        {
            Width = 34, Height = 34, CornerRadius = new(7), HorizontalAlignment = HorizontalAlignment.Left,
            Background = s.Kapak is null ? (Brush)Resources["Cerceve"] : new ImageBrush(new BitmapImage(new Uri(s.Kapak))) { Stretch = Stretch.UniformToFill }
        });
        var yazi = new StackPanel { Margin = new(46, 0, 40, 0), VerticalAlignment = VerticalAlignment.Center };
        yazi.Children.Add(new TextBlock { Text = s.Baslik, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var alt = new TextBlock { Text = s.Ayrinti, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        alt.SetResourceReference(TextBlock.ForegroundProperty, "Soluk");
        yazi.Children.Add(alt);
        izgara.Children.Add(yazi);
        var d = new Button { Content = izgara, Height = 44, Tag = "10" };
        System.Windows.Automation.AutomationProperties.SetName(d, $"{s.Baslik}, {s.Ayrinti}");
        if (tik is not null) d.Click += (_, _) => _ = tik();
        return new Grid { Height = 44, Children = { d } };
    }

    async Task CalAsync(SarkiSonucu s)
    {
        if (_u.Muzik is not { } m) return;
        _arama?.Cancel(); _yazmaBekle.Stop(); _siraAcik = false;
        SonucYaz([]);
        AramaNotu.Text = $"Açılıyor: {s.Baslik}";
        Yenile();
        if (m.Kimlik == MuzikUygulamasi.Spotify) { await SpotifydaCalAsync(m, s); return; }
        if (m.Kimlik != MuzikUygulamasi.YouTubeMusic)
        {
            var adres = m.SarkiSayfasi(s.Kimlik);
            AramayiBitir(); Kapat();
            if (adres is { } a) UygulamadaAc(a.Uygulama, a.Web);
            return;
        }
        // Eski şarkı yenisinin altında çalmaya devam etmesin. Yanıt vermeyen oynatıcı beklenmez.
        await Task.WhenAny(_medya.Duraklat(), Task.Delay(800));
        // Hesapsız çalınca reklam çıkar; giriş bir kez istenir, pencereyi kapatan hesapsız devam eder.
        if (GirisGerek && !_girisSoruldu) await HesabaBaglanAsync();
        if (Tarayicida) { AramayiBitir(); Kapat(); TarayicidaAc(YtArama.CalmaAdresi(s.Kimlik)); return; }
        var caldi = true;
        if (!await Calistir(async () => caldi = await _u.YtMuzik.CalAsync(s.Kimlik), "YouTube Music açılamadı")) return;
        AramayiBitir(); Yenile();
        if (caldi && _u.YtMuzik is { HesapVar: true, ReklamGoruldu: true }) Bildir(new("\uE783", "Bu hesapta reklam çıkıyor, Premium hesabın bu mu?", "", 6, Mavi));
        if (!caldi) { Kapat(); Bildir(new("\uE783", "Açılan sayfada oynat'a bas", "", 5, Mavi)); }
    }

    async Task SpotifydaCalAsync(MuzikBilgisi m, SarkiSonucu s)
    {
        try
        {
            using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await _u.Spotify.CalAsync(s, () => UygulamadaAc("spotify:", m.Site), sure.Token);
            AramayiBitir(); Yenile();
        }
        catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or JsonException)
        {
            // Başlatılamayan şarkı en azından Spotify'da açılır.
            Gunluk.Yaz($"Spotify çalma: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}");
            AramayiBitir(); Kapat();
            if (m.SarkiSayfasi(s.Kimlik) is { } a) UygulamadaAc(a.Uygulama, a.Web);
            Bildir(new("\uE783", e is SpotifyHatasi { Tur: SpotifyHata.Premium } ? "Spotify Premium gerekiyor, şarkı açıldı" : "Açılan şarkıda oynat'a bas", "", 5, Mavi));
        }
    }

    /// <summary>Uygulama kuruluysa orada, değilse tarayıcıda açar.</summary>
    void UygulamadaAc(string? uygulama, string web)
    {
        if (uygulama is not null && AdresTuru.Kurulu(uygulama[..uygulama.IndexOf(':')]) && HizliAyarServisi.Ac(uygulama)) return;
        TarayicidaAc(web);
    }

    /// <summary>Müzik uygulaması seçilmemişse ilk aramada sorulur; seçince arama sürer.</summary>
    void UygulamaSor()
    {
        AramaNotu.Text = "";
        Sonuclar.Children.Clear();
        Sonuclar.Children.Add(new TextBlock { Text = "Hangi uygulamayı kullanıyorsun?", Height = 34, Margin = new(12, 10, 0, 0), FontWeight = FontWeights.SemiBold });
        foreach (var satir in MuzikBilgisi.Hepsi.Chunk(4))
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Height = 44, Margin = new(6, 0, 0, 0) };
            foreach (var b in satir)
            {
                var d = new Button { Content = b.Ad, Style = (Style)Resources["Hap"], Height = 32, Margin = new(0, 0, 8, 0) };
                d.Click += (_, _) =>
                {
                    _u.Ayarlar.MuzikUygulamasi = b.Kimlik.ToString(); _u.AyarDegisti();
                    if (b.Kimlik == MuzikUygulamasi.Diger) { AramayiBitir(); Yenile(); } else { Sonuclar.Children.Clear(); _ = AraAsync(); }
                };
                p.Children.Add(d);
            }
            Sonuclar.Children.Add(p);
        }
        MuzikYaz(); Yenile();
    }

    async Task<bool> Calistir(Func<Task> is_, string hata)
    {
        try { await is_(); return true; }
        catch (Exception e)
        {
            Gunluk.Yaz(hata, e);
            AramaNotu.Text = hata;
            Bildir(new("\uE783", hata, "", 4, Kirmizi));
            return false;
        }
    }

    // ---- Açık uygulamalar ----

    async Task PencereleriOkuAsync()
    {
        if (_listeMesgul) return;
        _listeMesgul = true;
        try
        {
            var bilinen = new Dictionary<IntPtr, BitmapSource?>(_simgeler);
            var liste = await Task.Run(() => PencereServisi.Listele(bilinen));
            // Sıra pencere öne geldikçe değişir; simgeler yer değiştirmesin diye sabit sıralanır.
            liste = [.. liste.OrderBy(p => p.Tutamac)];
            if (liste.SequenceEqual(_pencereler)) return;
            _pencereler = liste;
            _simgeler.Clear();
            foreach (var p in liste) _simgeler[p.Tutamac] = p.Simge;
            PencereleriYaz();
        }
        catch (Exception e) { Gunluk.Yaz("Açık uygulamalar", e); }
        finally { _listeMesgul = false; }
    }

    void PencereleriYaz()
    {
        PencereListesi.Children.Clear();
        var cizildi = Environment.TickCount64;
        if (_pencereler.All(p => p.Tutamac != _zorlaSorulan)) _zorlaSorulan = 0;
        PencereAdiYaz();
        foreach (var p in _pencereler)
        {
            object icerik = p.Simge is null
                ? new Simge { Text = "\uE774", FontSize = 22 }
                : new Image { Source = p.Simge, Width = 28, Height = 28 };
            var d = new Button { Content = icerik, Width = 48, Height = 42, Tag = "12" };
            System.Windows.Automation.AutomationProperties.SetName(d, p.Baslik);
            d.Click += (_, _) => { PencereServisi.OneGetir(p.Tutamac); Kapat(); };
            var x = new Button { Content = new Border { Width = 20, Height = 20, CornerRadius = new(10), Background = new SolidColorBrush(Kirmizi), Child = new Simge { Text = "\uE711", FontSize = 9 } }, Width = 20, Height = 20, Tag = "10", Margin = new(0, -3, -3, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = _zorlaSorulan == p.Tutamac ? Visibility.Visible : Visibility.Collapsed };
            System.Windows.Automation.AutomationProperties.SetName(x, "Görevi sonlandır: " + p.Baslik);
            var g = new Grid { Margin = new(0, 3, 8, 3), Children = { d, x } };
            g.MouseEnter += (_, _) => { x.Visibility = Visibility.Visible; if (_zorlaSorulan != p.Tutamac) PencereAdi.Text = p.Baslik; };
            g.MouseLeave += (_, _) => { if (_zorlaSorulan == p.Tutamac) return; x.Visibility = Visibility.Collapsed; PencereAdiYaz(); };
            x.MouseEnter += (_, _) => { if (_zorlaSorulan != p.Tutamac) PencereAdi.Text = "Görevi sonlandır: " + p.Baslik; };
            x.MouseLeave += (_, _) => { if (_zorlaSorulan != p.Tutamac) PencereAdi.Text = p.Baslik; };
            x.Click += (_, _) => { if (Environment.TickCount64 - cizildi > 700) _ = SonlandirAsync(p); }; // Liste kayınca çift tıklama yandaki uygulamayı kapatmasın.
            PencereListesi.Children.Add(g);
        }
    }

    /// <summary>Kapatma isteğine rağmen açık kalan pencere; çarpısına bir daha basılırsa zorla kapatılır.</summary>
    IntPtr _zorlaSorulan;
    readonly HashSet<IntPtr> _kapanan = [];

    void PencereAdiYaz() => PencereAdi.Text = _pencereler.Count == 0 ? "Açık uygulama yok"
        : _zorlaSorulan != 0 ? "Kaydedilmemiş iş olabilir. Zorla kapatmak için tekrar bas." : "Geçmek için tıkla";

    async Task SonlandirAsync(AcikPencere p)
    {
        var zorla = _zorlaSorulan == p.Tutamac;
        if (!_kapanan.Add(p.Tutamac)) return;
        _zorlaSorulan = 0;
        PencereAdi.Text = "Kapatılıyor: " + p.Baslik;
        var sonuc = KapatmaSonucu.Kapandi;
        try
        {
            var hepsi = _pencereler.Select(x => x.Tutamac).ToList();
            sonuc = await Task.Run(() => GorevServisi.KapatAsync(p.Tutamac, GorevServisi.Pencereleri(p.Tutamac, hepsi), zorla));
        }
        catch (Exception e) { Gunluk.Yaz("Görev sonlandırma", e); }
        _kapanan.Remove(p.Tutamac);
        await PencereleriOkuAsync();
        if (sonuc == KapatmaSonucu.IzinYok) Bildir(new("\uE783", "Yönetici izniyle açılmış, buradan kapanmıyor", "", 4, Kirmizi));
        if (sonuc != KapatmaSonucu.PencereAcik || !_acik || _pencereler.All(x => x.Tutamac != p.Tutamac)) return;
        _zorlaSorulan = p.Tutamac;
        PencereleriYaz();
    }
}
