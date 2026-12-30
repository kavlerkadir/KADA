using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>Hızlı ayarlardaki Wi-Fi ağları ve Bluetooth cihazları listeleri.</summary>
public partial class AdaPenceresi
{
    enum ListeTuru { Yok, Wifi, Bluetooth }

    ListeTuru _liste;
    List<WifiAgi> _aglar = [];
    WifiSonuc _wifiSonuc;
    List<BtCihaz>? _cihazlar;
    readonly List<BtCihaz> _bulunan = [];
    WifiAgi? _parolaAgi;
    /// <summary>Üzerinde işlem süren satır ve son işlemin sonucu.</summary>
    string? _mesgulAd, _notAd, _not;
    bool _listeOkunuyor, _listeOkundu;
    int _listeTik;
    string _listeImza = "";
    IDisposable? _btArama;
    TaskCompletionSource<bool>? _kodSoru;
    string? _kod;

    void WifiListe(object s, RoutedEventArgs e) => ListeAc(ListeTuru.Wifi);
    void BluetoothListe(object s, RoutedEventArgs e) => ListeAc(ListeTuru.Bluetooth);
    void ListeGeriTikla(object s, RoutedEventArgs e) { YaziyiBirak(true); ListeKapat(); KontrolYaz(); Yenile(); }
    void ListeWindowsTikla(object s, RoutedEventArgs e) => WindowsAc(_liste == ListeTuru.Wifi ? "ms-settings:network-wifi" : "ms-settings:bluetooth");
    void ListeAnahtarTikla(object s, RoutedEventArgs e)
    {
        _aglar = []; _cihazlar = null; _listeOkundu = false; AramayiDurdur();
        RadyoDegistir(_liste == ListeTuru.Wifi, _liste == ListeTuru.Wifi ? _durum.Wifi : _durum.Bluetooth);
        _listeTik = 1;
        ListeYaz(true);
    }

    void ListeAc(ListeTuru tur)
    {
        _liste = tur;
        (_mesgulAd, _notAd, _not, _parolaAgi, _listeTik, _listeOkundu) = (null, null, null, null, 0, false);
        KontrolAna.Visibility = Visibility.Collapsed;
        KontrolListe.Visibility = Visibility.Visible;
        ListeKaydir.ScrollToTop();
        ListeYaz(true);
        _ = ListeOkuAsync();
    }

    void ListeKapat()
    {
        _liste = ListeTuru.Yok;
        AramayiDurdur();
        _kodSoru?.TrySetResult(false);
        _parolaAgi = null;
        ListeSatirlari.Children.Clear(); // Yazılmış parola bellekte ve ekranda kalmasın.
        _listeImza = "";
        KontrolListe.Visibility = Visibility.Collapsed;
        KontrolAna.Visibility = Visibility.Visible;
    }

    void ListeTik() { if (++_listeTik % 3 == 0) _ = ListeOkuAsync(); }

    async Task ListeOkuAsync()
    {
        if (_listeOkunuyor || _onizleme) return;
        _listeOkunuyor = true;
        var tur = _liste;
        try
        {
            if (tur == ListeTuru.Wifi && _durum.Wifi != false)
            {
                var tara = _listeTik % 15 == 0;
                var (sonuc, aglar) = await Task.Run(() => WifiServisi.Listele(tara));
                if (_liste != tur) return;
                (_wifiSonuc, _aglar, _listeOkundu) = (sonuc, aglar, true);
            }
            else if (tur == ListeTuru.Bluetooth && _durum.Bluetooth != false)
            {
                var cihazlar = await BluetoothServisi.EslesmislerAsync();
                if (_liste != tur) return;
                (_cihazlar, _listeOkundu) = (cihazlar, true);
            }
            ListeYaz(false);
        }
        catch (Exception e) { Gunluk.Yaz("Hızlı ayar listesi", e); }
        finally { _listeOkunuyor = false; }
        if (_liste != tur && _liste != ListeTuru.Yok) _ = ListeOkuAsync();
    }

    // ---- Çizim ----

    void ListeYaz(bool zorla)
    {
        if (_liste == ListeTuru.Yok) return;
        var wifi = _liste == ListeTuru.Wifi;
        var acik = wifi ? _durum.Wifi : _durum.Bluetooth;
        var satirlar = new List<(string Imza, Func<FrameworkElement> Kur)>();
        void Yazi(string y) => satirlar.Add((y, () => new TextBlock { Text = y, Height = 32, Padding = new(10, 7, 0, 0), Opacity = 0.7 }));

        if (_kod is { } kod) satirlar.Add(("kod" + kod, () => KodSatiri(kod)));
        if (acik == false) Yazi(wifi ? "Wi-Fi kapalı" : "Bluetooth kapalı");
        else if (wifi) WifiSatirlari(satirlar, Yazi);
        else BluetoothSatirlari(satirlar, Yazi);

        ListeBaslik.Text = wifi ? "Wi-Fi" : "Bluetooth";
        ListeAnahtar.Content = acik == true ? "Kapat" : "Aç";
        ListeAnahtar.Visibility = acik is null ? Visibility.Collapsed : Visibility.Visible;
        ListeAra.Visibility = !wifi && acik == true ? Visibility.Visible : Visibility.Collapsed;
        ListeAra.Content = _btArama is null ? "Yeni cihaz ara" : "Aramayı bitir";

        var imza = string.Join("\n", satirlar.Select(x => x.Imza));
        // Parola yazılırken liste yerinden oynamaz.
        if (imza != _listeImza && (zorla || _parolaAgi is null))
        {
            _listeImza = imza;
            ListeSatirlari.Children.Clear();
            foreach (var (_, kur) in satirlar) ListeSatirlari.Children.Add(kur());
        }
        var alan = Math.Clamp(ListeSatirlari.Children.Cast<FrameworkElement>().Sum(x => x.Height), 32, 200);
        KontrolListe.Height = 28 + 8 + alan + 8 + 28;
        if (_acik && _sekme == Sekme.Kontrol && _boy.Target != AcikBoy) Yenile();
    }

    void WifiSatirlari(List<(string, Func<FrameworkElement>)> satirlar, Action<string> yazi)
    {
        if (!_listeOkundu) { yazi("Ağlar aranıyor…"); return; }
        if (_wifiSonuc == WifiSonuc.KonumIzni) { satirlar.Add(("konum", KonumSatiri_)); return; }
        if (_wifiSonuc == WifiSonuc.KartYok) { yazi("Wi-Fi kartı bulunamadı"); return; }
        if (_aglar.Count == 0) { yazi(_wifiSonuc == WifiSonuc.Hata ? "Ağlar okunamadı" : "Ağ bulunamadı"); return; }
        foreach (var a in _aglar)
        {
            var durum = _mesgulAd == a.Ad ? "Bağlanıyor…" : _notAd == a.Ad ? _not! : a.Bagli ? "Bağlı" : a.Profil is not null ? "Kayıtlı" : "";
            var simge = a.Sinyal >= 75 ? "\uE701" : a.Sinyal >= 50 ? "\uE874" : a.Sinyal >= 25 ? "\uE873" : "\uE872";
            satirlar.Add(($"{a.Ad}|{durum}|{simge}|{a.Guvenlik}|{a.Bagli}", () => Satir(simge, a.Ad, durum, a.Bagli, a.Guvenlik != AgGuvenligi.Acik, () => AgSecildi(a), a.Bagli ? AgKes : null)));
            if (_parolaAgi?.Ad == a.Ad) satirlar.Add(("parola" + a.Ad, () => ParolaSatiri(a)));
        }
    }

    void BluetoothSatirlari(List<(string, Func<FrameworkElement>)> satirlar, Action<string> yazi)
    {
        if (!_listeOkundu) { yazi("Cihazlar okunuyor…"); return; }
        if (_cihazlar is null) { yazi("Cihazlar okunamadı"); return; }
        if (_cihazlar.Count == 0 && _btArama is null) yazi("Eşleşmiş cihaz yok");
        foreach (var c in _cihazlar)
        {
            var durum = _mesgulAd == c.Kimlik ? "Bekle…" : _notAd == c.Kimlik ? _not! : c.Bagli ? "Bağlı" : "Bağlı değil";
            satirlar.Add(($"{c.Kimlik}|{c.Ad}|{durum}|{c.Tur}|{c.Bagli}", () => Satir(BtSimgesi(c.Tur), c.Ad, durum, c.Bagli, false, () => { if (!c.Bagli) CihazBagla(c, true); }, c is { Bagli: true, Tur: BtTuru.Ses } ? () => CihazBagla(c, false) : null)));
        }
        if (_btArama is null) return;
        var yeni = _bulunan.Where(b => _cihazlar.All(c => c.Kap == Guid.Empty || c.Kap != b.Kap)).ToList();
        yazi(yeni.Count == 0 ? "Aranıyor… Cihazını eşleştirme moduna al" : "Yakındaki yeni cihazlar");
        foreach (var c in yeni)
        {
            var durum = _mesgulAd == c.Kimlik ? "Eşleştiriliyor…" : _notAd == c.Kimlik ? _not! : "Eşleştir";
            satirlar.Add(($"yeni{c.Kimlik}|{c.Ad}|{durum}", () => Satir(BtSimgesi(c.Tur), c.Ad, durum, false, false, () => Eslestir(c), null)));
        }
    }

    static string BtSimgesi(BtTuru t) => t switch
    {
        BtTuru.Ses => "\uE7F6", BtTuru.Telefon => "\uE8EA", BtTuru.Bilgisayar => "\uE7F8", BtTuru.Klavye => "\uE765", BtTuru.Fare => "\uE962", BtTuru.OyunKolu => "\uE7FC", _ => "\uE702"
    };

    FrameworkElement Satir(string simge, string ad, string durum, bool vurgulu, bool kilitli, Action basildi, Action? kes)
    {
        var g = new Grid { Width = 416 };
        g.ColumnDefinitions.Add(new() { Width = new(34) });
        g.ColumnDefinitions.Add(new());
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        g.Children.Add(new Simge { Text = simge, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Left, Foreground = vurgulu ? new SolidColorBrush(Mavi) : Brushes.White });
        var adi = new TextBlock { Text = ad, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = vurgulu ? FontWeights.SemiBold : FontWeights.Normal };
        Grid.SetColumn(adi, 1); g.Children.Add(adi);
        var sag = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(10, 0, kes is null ? 0 : 56, 0) };
        sag.Children.Add(new TextBlock { Text = durum, FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
        if (kilitli) sag.Children.Add(new Simge { Text = "\uE72E", FontSize = 12, Opacity = 0.6, Margin = new(8, 0, 0, 0) });
        Grid.SetColumn(sag, 2); g.Children.Add(sag);
        var d = new Button { Content = g, Height = 38, Tag = "12" };
        AutomationProperties.SetName(d, $"{ad}, {durum}");
        d.Click += (_, _) => { if (_mesgulAd is null) basildi(); };
        var kap = new Grid { Height = 40, Children = { d } };
        if (kes is not null) kap.Children.Add(KucukHap("Kes", kes, 8));
        return kap;
    }

    Button KucukHap(string ad, Action basildi, double sag)
    {
        var b = new Button { Content = ad, Style = (Style)Resources["Hap"], Height = 26, Margin = new(0, 0, sag, 0), HorizontalAlignment = HorizontalAlignment.Right };
        b.Click += (_, _) => { if (_mesgulAd is null) basildi(); };
        return b;
    }

    FrameworkElement KonumSatiri_()
    {
        var g = new Grid { Height = 48 };
        g.Children.Add(new TextBlock { Text = "Windows, ağları göstermek için\nuygulamalara konum izni istiyor", Margin = new(10, 0, 110, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 });
        g.Children.Add(KucukHap("İzni aç", () => WindowsAc("ms-settings:privacy-location"), 8));
        return g;
    }

    FrameworkElement ParolaSatiri(WifiAgi ag)
    {
        var ipucu = new TextBlock { Text = "Ağın parolası", Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6, IsHitTestVisible = false };
        var kutu = new PasswordBox { MaxLength = 64, Margin = new(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Brushes.White, CaretBrush = Brushes.White, FocusVisualStyle = null };
        AutomationProperties.SetName(kutu, $"{ag.Ad} parolası");
        var baglan = KucukHap("Bağlan", () => Gonder(), 8);
        baglan.IsEnabled = false;
        kutu.PasswordChanged += (_, _) => { ipucu.Visibility = kutu.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed; baglan.IsEnabled = Kablosuz.ParolaUygun(kutu.Password); };
        kutu.PreviewMouseLeftButtonDown += (_, _) => YaziyaGec(kutu);
        kutu.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Gonder(); } };
        kutu.Loaded += (_, _) => { if (!_onizleme && _acik) YaziyaGec(kutu); };
        void Gonder()
        {
            var parola = kutu.Password;
            if (!Kablosuz.ParolaUygun(parola)) return;
            kutu.Clear();
            YaziyiBirak(true);
            AgBaglan(ag, parola);
        }
        return new Grid
        {
            Height = 42,
            Children =
            {
                new Border { Height = 34, CornerRadius = new(17), Margin = new(8, 0, 88, 0), Background = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255)), Child = new Grid { Children = { ipucu, kutu } } },
                baglan
            }
        };
    }

    FrameworkElement KodSatiri(string kod)
    {
        var g = new Grid { Height = 40 };
        g.Children.Add(new TextBlock { Text = _kodSoru is null ? $"Cihaza yaz: {kod}" : $"Cihazda da {kod} yazıyor mu?", Margin = new(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
        if (_kodSoru is not { } soru) return g;
        foreach (var (ad, cevap, sag) in new[] { ("Evet", true, 82.0), ("Hayır", false, 8.0) })
        {
            var b = new Button { Content = ad, Style = (Style)Resources["Hap"], Height = 26, Width = 66, Margin = new(0, 0, sag, 0), HorizontalAlignment = HorizontalAlignment.Right };
            b.Click += (_, _) => soru.TrySetResult(cevap);
            g.Children.Add(b);
        }
        return g;
    }

    // ---- Wi-Fi ----

    void AgSecildi(WifiAgi a)
    {
        if (a.Bagli) return;
        (_notAd, _not) = (null, null);
        if (a.Profil is null && a.Guvenlik == AgGuvenligi.Kurumsal) { WindowsAc("ms-availablenetworks:", "ms-settings:network-wifi"); return; } // Kullanıcı adı ya da sertifika ister.
        if (a.Profil is null && a.Guvenlik == AgGuvenligi.Parola)
        {
            if (_parolaAgi is not null) YaziyiBirak(true);
            _parolaAgi = _parolaAgi?.Ad == a.Ad ? null : a;
            ListeYaz(true);
            return;
        }
        AgBaglan(a, null);
    }

    async void AgBaglan(WifiAgi a, string? parola)
    {
        (_parolaAgi, _mesgulAd, _notAd) = (null, a.Ad, null);
        ListeYaz(true);
        var sonuc = await Task.Run(() => WifiServisi.Baglan(a, parola));
        _mesgulAd = null;
        if (sonuc == BaglantiSonucu.Tamam) (_notAd, _not) = (null, null);
        else (_notAd, _not) = (a.Ad, sonuc == BaglantiSonucu.ParolaYanlis ? "Parola yanlış olabilir" : "Bağlanamadı");
        if (_liste != ListeTuru.Wifi)
        {
            if (!_acik) Bildir(sonuc == BaglantiSonucu.Tamam ? new("\uE701", a.Ad, "bağlandı", 3, Yesil) : new("\uE783", a.Ad, _not!, 4, Kirmizi));
            return;
        }
        ListeYaz(true);
        await ListeOkuAsync();
        await KontrolOkuAsync();
    }

    async void AgKes()
    {
        await Task.Run(WifiServisi.Kes);
        await Task.Delay(600);
        await ListeOkuAsync();
        await KontrolOkuAsync();
    }

    // ---- Bluetooth ----

    async void CihazBagla(BtCihaz c, bool bagla)
    {
        (_mesgulAd, _notAd) = (c.Kimlik, null);
        ListeYaz(true);
        var istendi = await Task.Run(() => BluetoothServisi.Bagla(c.Kap, bagla));
        var oldu = false;
        // Windows isteği hemen kabul eder, bağlantı birkaç saniye sonra kurulur.
        for (var i = 0; istendi == true && !oldu && i < 10 && _liste == ListeTuru.Bluetooth; i++)
        {
            await Task.Delay(1000);
            oldu = (await BluetoothServisi.EslesmislerAsync())?.Any(x => x.Kimlik == c.Kimlik && x.Bagli == bagla) == true;
        }
        _mesgulAd = null;
        if (!oldu) (_notAd, _not) = (c.Kimlik, istendi is null ? "Cihazı açınca bağlanır" : bagla ? "Bulunamadı, açık mı?" : "Ayrılmadı");
        ListeYaz(true);
        _ = ListeOkuAsync();
    }

    async void ListeAraTikla(object s, RoutedEventArgs e)
    {
        if (_btArama is not null) { AramayiDurdur(); ListeYaz(true); return; }
        _bulunan.Clear();
        var arama = _btArama = BluetoothServisi.Ara(c => Dispatcher.BeginInvoke(() =>
        {
            if (_btArama is null || _bulunan.Any(b => b.Kimlik == c.Kimlik || (c.Kap != Guid.Empty && b.Kap == c.Kap))) return;
            _bulunan.Add(c);
            ListeYaz(false);
        }));
        ListeYaz(true);
        ListeKaydir.ScrollToBottom();
        if (arama is null) return;
        await Task.Delay(TimeSpan.FromSeconds(60)); // Arama, diğer Bluetooth cihazlarını yavaşlatır; açık unutulmaz.
        if (_btArama == arama && _mesgulAd is null) { AramayiDurdur(); ListeYaz(true); }
    }

    void AramayiDurdur()
    {
        var a = _btArama;
        _btArama = null;
        if (a is not null) _ = Task.Run(a.Dispose);
    }

    async void Eslestir(BtCihaz c)
    {
        (_mesgulAd, _notAd) = (c.Kimlik, null);
        ListeYaz(true);
        var oldu = await BluetoothServisi.EslestirAsync(c.Kimlik,
            kod => Dispatcher.InvokeAsync(() => KodSorAsync(kod)).Task.Unwrap(),
            kod => Dispatcher.BeginInvoke(() => { _kod = kod; ListeYaz(true); ListeKaydir.ScrollToTop(); }));
        (_mesgulAd, _kod) = (null, null);
        if (!oldu) (_notAd, _not) = (c.Kimlik, "Eşleşmedi");
        if (_liste != ListeTuru.Bluetooth) { if (!_acik) Bildir(oldu ? new("\uE702", c.Ad, "eşleşti", 3, Yesil) : new("\uE783", c.Ad, "eşleşmedi", 4, Kirmizi)); return; }
        if (oldu) AramayiDurdur();
        ListeYaz(true);
        await ListeOkuAsync();
    }

    async Task<bool> KodSorAsync(string kod)
    {
        if (_liste != ListeTuru.Bluetooth) return false;
        (_kod, _kodSoru) = (kod, new());
        ListeYaz(true);
        ListeKaydir.ScrollToTop();
        var bitti = await Task.WhenAny(_kodSoru.Task, Task.Delay(TimeSpan.FromSeconds(30)));
        var evet = bitti == _kodSoru.Task && _kodSoru.Task.Result;
        (_kod, _kodSoru) = (null, null);
        ListeYaz(true);
        if (_acik && !IsMouseOver) _kapama.Start();
        return evet;
    }
}
