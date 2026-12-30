using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Kada.Services;

namespace Kada.Views;

/// <summary>Kontrol sayfası: Windows'un hızlı ayarları, ekran görüntüsü ve mikrofon.</summary>
public partial class AdaPenceresi
{
    readonly HizliAyarServisi _hizli = new();
    HizliDurum _durum = new(null, null, null, null, false);
    Button _mikrofonDugme = null!, _noktaDugme = null!, _digerDugme = null!;
    int _kontrolTik;
    bool _kontrolMesgul, _radyoMesgul, _diger;

    void KontrolKur()
    {
        _mikrofonDugme = Kucuk(KontrolSatiri, "\uE720", "Mikrofon", "Bütün mikrofonları kapatır ya da açar", MikrofonDegistir);
        Kucuk(KontrolSatiri, "\uF407", "Alan al", "Ekranın seçtiğin alanının görüntüsünü alır", AlanGoruntusu);
        Kucuk(KontrolSatiri, "\uE7F4", "Tüm ekran", "Bütün ekranın görüntüsünü alır", TamEkranGoruntusu);
        Kucuk(KontrolSatiri, "\uE709", "Uçak modu", "Windows'un uçak modu sayfasını açar", () => WindowsAc("ms-settings:network-airplanemode"));
        _digerDugme = Kucuk(KontrolSatiri, "\uE712", "Diğer", "Diğer hızlı ayarlar", () => { _diger = !_diger; KontrolYaz(); Yenile(); });
        Kucuk(DigerSatiri, "\uE708", "Gece ışığı", "Windows'un gece ışığı sayfasını açar", () => WindowsAc("ms-settings:nightlight"));
        Kucuk(DigerSatiri, "\uE83E", "Pil tasarrufu", "Windows'un pil tasarrufu sayfasını açar", () => WindowsAc("ms-settings:batterysaver", "ms-settings:powersleep"));
        _noktaDugme = Kucuk(DigerSatiri, "\uE88A", "Etkin nokta", "İnternetini telefonunla paylaşır", EtkinNoktaDegistir);
        Kucuk(DigerSatiri, "\uE7ED", "Sessiz bildirim", "Windows'un rahatsız etmeyin sayfasını açar", () => WindowsAc("ms-settings:quiethours", "ms-settings:notifications"));
        Kucuk(DigerSatiri, "\uEBC6", "Yansıt", "İkinci ekran seçeneklerini açar", () => WindowsAc(Path.Combine(Environment.SystemDirectory, "DisplaySwitch.exe")));
        ParlaklikCubuk.Secildi += o => { _hizli.ParlaklikAyarla(o); ParlaklikDeger.Text = $"%{o * 100:0}"; };
        KontrolYaz();
    }

    static Button Kucuk(Panel satir, string simge, string ad, string aciklama, Action basildi)
    {
        var yuvarlak = new Border { Width = 38, Height = 38, CornerRadius = new(19), Child = new Simge { Text = simge, FontSize = 16 } };
        var p = new StackPanel { Children = { yuvarlak, new TextBlock { Text = ad, FontSize = 11, Margin = new(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center } } };
        var d = new Button { Content = p, Tag = "14", Height = 62, ToolTip = aciklama };
        AutomationProperties.SetName(d, ad);
        d.Click += (_, _) => basildi();
        satir.Children.Add(d);
        Isaretle(d, false);
        return d;
    }

    static void Isaretle(Button d, bool acik, Color? renk = null) =>
        ((Border)((StackPanel)d.Content).Children[0]).Background = new SolidColorBrush(acik ? renk ?? Mavi : Color.FromArgb(0x1F, 255, 255, 255));

    void WindowsAc(params string[] adresler)
    {
        YaziyiBirak(false);
        Kapat();
        if (!HizliAyarServisi.Ac(adresler)) Bildir(new("\uE783", "Windows ayarı açılamadı", "", 3, Kirmizi));
    }

    void KontrolTik()
    {
        MikrofonOku(); SesYaz();
        if (_liste != ListeTuru.Yok) ListeTik();
        if (_kontrolTik++ % 3 == 0) _ = KontrolOkuAsync();
    }

    async Task KontrolOkuAsync()
    {
        if (_kontrolMesgul || _radyoMesgul || _onizleme) return;
        _kontrolMesgul = true;
        try
        {
            var d = await _hizli.OkuAsync();
            if (!_radyoMesgul) { _durum = d; KontrolYaz(); ListeYaz(false); }
        }
        catch (Exception e) { Gunluk.Yaz("Hızlı ayarlar", e); }
        finally { _kontrolMesgul = false; }
    }

    void KontrolYaz()
    {
        Karo(WifiKaro, WifiIkon, WifiAlt, _durum.Wifi, "\uE701", "\uEB5E", _durum.Ag ?? "Bağlı değil");
        var bagli = _u.BagliCihazlar;
        Karo(BluetoothKaro, BluetoothIkon, BluetoothAlt, _durum.Bluetooth, "\uE702", "\uE702", bagli.Count == 0 ? "Açık" : bagli.Count == 1 ? bagli[0] : $"{bagli.Count} cihaz bağlı");
        ParlaklikSatiri.Visibility = _durum.Parlaklik is null ? Visibility.Collapsed : Visibility.Visible;
        if (_durum.Parlaklik is { } p && !ParlaklikCubuk.Surukleniyor && !_hizli.ParlaklikYaziliyor) { ParlaklikCubuk.Deger = p; ParlaklikDeger.Text = $"%{p * 100:0}"; }
        Isaretle(_noktaDugme, _durum.EtkinNokta);
        Isaretle(_digerDugme, _diger, Color.FromArgb(0x4D, 255, 255, 255));
        DigerSatiri.Visibility = _diger ? Visibility.Visible : Visibility.Collapsed;
        if (_acik && _sekme == Sekme.Kontrol && _boy.Target != AcikBoy) Yenile();
    }

    static void Karo(Border karo, Simge simge, TextBlock alt, bool? durum, string acik, string kapali, string yazi)
    {
        karo.Background = new SolidColorBrush(durum == true ? Mavi : Color.FromArgb(0x1F, 255, 255, 255));
        karo.Opacity = durum is null ? 0.5 : 1;
        simge.Text = durum == false ? kapali : acik;
        alt.Text = durum switch { true => yazi, false => "Kapalı", _ => "Yok" };
    }

    void WifiTikla(object s, RoutedEventArgs e) => RadyoDegistir(true, _durum.Wifi);
    void BluetoothTikla(object s, RoutedEventArgs e) => RadyoDegistir(false, _durum.Bluetooth);

    async void RadyoDegistir(bool wifi, bool? simdi)
    {
        if (_radyoMesgul) return;
        if (simdi is not { } acik) { if (wifi) WifiListe(this, new()); else BluetoothListe(this, new()); return; }
        _radyoMesgul = true;
        _durum = wifi ? _durum with { Wifi = !acik, Ag = null } : _durum with { Bluetooth = !acik };
        KontrolYaz();
        if (wifi && !acik) WifiAlt.Text = "Bağlanıyor…";
        var oldu = await _hizli.RadyoAyarlaAsync(wifi, !acik);
        _radyoMesgul = false;
        if (!oldu)
        {
            _durum = wifi ? _durum with { Wifi = acik } : _durum with { Bluetooth = acik };
            KontrolYaz();
            (wifi ? WifiAlt : BluetoothAlt).Text = "Windows izin vermedi";
        }
        ListeYaz(true);
        _kontrolTik = 1; // Bağlanmaya zaman kalsın.
    }

    async void EtkinNoktaDegistir()
    {
        if (_radyoMesgul) return;
        _radyoMesgul = true;
        var hedef = !_durum.EtkinNokta;
        Isaretle(_noktaDugme, hedef);
        var oldu = await _hizli.EtkinNoktaAyarlaAsync(hedef);
        _radyoMesgul = false;
        if (oldu) _durum = _durum with { EtkinNokta = hedef };
        KontrolYaz();
        if (!oldu) WindowsAc("ms-settings:network-mobilehotspot");
    }

    // ---- Ses çıkışı ----

    async void SesCikisiTikla(object s, RoutedEventArgs e)
    {
        if (SesCikislari.Visibility == Visibility.Visible) { CikislariKapat(); return; }
        var liste = await Task.Run(SesServisi.Cikislar);
        if (!_acik || _sekme != Sekme.Kontrol) return;
        CikislariYaz(liste);
    }

    void CikislariYaz(IReadOnlyList<SesCikisi> liste)
    {
        SesCikisListesi.Children.Clear();
        foreach (var c in liste)
        {
            var g = new Grid { Width = 412, Children = { new TextBlock { Text = c.Ad, Margin = new(0, 0, 30, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
            if (c.Secili) g.Children.Add(new Simge { Text = "\uE73E", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right });
            var d = new Button { Content = g, Height = 30, Tag = "10" };
            AutomationProperties.SetName(d, c.Ad);
            d.Click += async (_, _) =>
            {
                var oldu = await Task.Run(() => SesServisi.CikisSec(c.Kimlik));
                CikislariKapat();
                if (!oldu) WindowsAc("ms-settings:sound");
            };
            SesCikisListesi.Children.Add(d);
        }
        if (liste.Count == 0) SesCikisListesi.Children.Add(new TextBlock { Text = "Ses çıkışı bulunamadı", Margin = new(12, 6, 0, 0) });
        SesCikislari.Visibility = Visibility.Visible;
        KontrolAlt.Visibility = Visibility.Collapsed;
        Yenile();
    }

    void CikislariKapat()
    {
        SesCikislari.Visibility = Visibility.Collapsed;
        KontrolAlt.Visibility = Visibility.Visible;
        Yenile();
    }

    double KontrolBoy => _liste != ListeTuru.Yok ? 46 + 10 + KontrolListe.Height + 14 : 46 + 10 + 50 + 8 + 30 + (SesCikislari.Visibility == Visibility.Visible ? 6 + Math.Clamp(SesCikisListesi.Children.Count, 1, 4) * 30 + 16
        : (ParlaklikSatiri.Visibility == Visibility.Visible ? 30 : 0) + 8 + 62 + (_diger ? 66 : 0) + (AracNotu.Visibility == Visibility.Visible ? 26 : 0) + 14);
}
