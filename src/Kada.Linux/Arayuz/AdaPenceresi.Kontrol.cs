using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kada.Core;
using Kada.Linux;

namespace Kada.Arayuz;

/// <summary>Hızlı ayarlar: Wi-Fi, Bluetooth, ses, parlaklık ve düğmeler.</summary>
public sealed partial class AdaPenceresi
{
    readonly StackPanel _kontrolAna = new() { Spacing = 8 }, _sesCikislari = new() { IsVisible = false };
    readonly Grid _kontrolListe = new() { IsVisible = false, RowDefinitions = new("28,Auto,Auto,28"), RowSpacing = 8 };
    readonly StackPanel _listeSatirlari = new();
    readonly TextBlock _listeBaslik = Kur.Yazi(kalin: true), _listeNotu = Kur.Yazi(renk: Renkler.Soluk), _wifiAlt = Kur.Yazi(boy: 11), _btAlt = Kur.Yazi(boy: 11), _sesDeger = Kur.Yazi(), _parlaklikDeger = Kur.Yazi(), _kontrolNotu = Kur.Yazi(boy: 12, renk: Renkler.Soluk);
    readonly Cubuk _sesCubuk = new("Ses düzeyi"), _parlaklikCubuk = new("Ekran parlaklığı");
    Dugme _wifiKaro = null!, _btKaro = null!, _sesDugme = null!, _mikDugme = null!, _sesOk = null!, _geceDugme = null!, _sessizDugme = null!, _ucakDugme = null!, _listeAnahtar = null!, _listeAra = null!;
    Grid _parlaklikSatiri = null!;
    bool? _liste; // true: Wi-Fi, false: Bluetooth
    bool _baglaniyor, _kontrolYenileniyor;
    string? _acikAg;
    DateTime _parlaklikDokunma;

    Control KontrolSayfasi()
    {
        Dugme Karo(char k, string ad, TextBlock alt, Action tik, Action liste)
        {
            var ok = Kur.Ikon('\uE76C', liste, ad + " listesi", 12, 28).Yer(HorizontalAlignment.Right, kenar: new(0, 0, 6, 0));
            return new Dugme(Kur.Ust(new Simge(k, 18).Yer(HorizontalAlignment.Left, kenar: new(13, 0, 0, 0)), Kur.Dizi(Orientation.Vertical, 0, Kur.Yazi(ad, kalin: true), alt).Yer(kenar: new(46, 0, 38, 0)), ok), tik) { Height = 50 };
        }
        _wifiKaro = Karo('\uE701', "Wi-Fi", _wifiAlt, WifiTikla, () => ListeAc(true));
        _btKaro = Karo('\uE702', "Bluetooth", _btAlt, BluetoothTikla, () => ListeAc(false));
        _sesDugme = Kur.Ikon('\uE995', () => _ = _u.Ses.SesKapatAsync(), "Sesi kapat ya da aç", 16);
        _sesOk = Kur.Ikon('\uE76C', () => _ = CikislariAcAsync(), "Ses çıkışını seç", 12, 28);
        _sesCubuk.Degisti += o => { _sesDeger.Text = $"%{o * 100:0}"; _u.Ses.Ayarla(o); };
        _parlaklikCubuk.Degisti += o => { _parlaklikDokunma = DateTime.UtcNow; _parlaklikDeger.Text = $"%{o * 100:0}"; _ = _u.Donanim.ParlaklikYazAsync(o); };
        Grid Satir(Control sol, Cubuk c, TextBlock d, Control? sag)
        {
            var g = new Grid { Height = 30 };
            g.Children.AddRange([sol.Yer(HorizontalAlignment.Left), c.Yer(kenar: new(40, 0, 86, 0)), d.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 34, 0))]);
            if (sag is not null) g.Children.Add(sag.Yer(HorizontalAlignment.Right));
            return g;
        }
        _parlaklikSatiri = Satir(new Simge('\uE706', 16) { Width = 30 }, _parlaklikCubuk, _parlaklikDeger, null);
        Dugme Yuvarlak(char k, string ad, Action tik) => new(new Simge(k, 17), tik, ad, 19) { Width = 38, Height = 38, Zemin = Renkler.Hap };
        StackPanel Adli(Dugme d, string ad) => Kur.Dizi(Orientation.Vertical, 5, d, Kur.Yazi(ad, 11).Yer(HorizontalAlignment.Center));
        _mikDugme = Yuvarlak('\uE720', "Mikrofonu kapat ya da aç", MikrofonTikla);
        _ucakDugme = Yuvarlak('\uE709', "Wi-Fi ve Bluetooth'u birlikte kapat", UcakTikla);
        _geceDugme = Yuvarlak('\uE708', "Gece ışığı", () => GnomeTikla(_geceDugme, "org.gnome.settings-daemon.plugins.color", "night-light-enabled"));
        _sessizDugme = Yuvarlak('\uE7ED', "Rahatsız etme", () => GnomeTikla(_sessizDugme, "org.gnome.desktop.notifications", "show-banners"));
        var satir = Kur.Esit(Adli(_mikDugme, "Mikrofon"), Adli(Yuvarlak('\uF407', "Ekranın bir bölümünü al", () => _ = GoruntuAsync(true)), "Alan al"), Adli(Yuvarlak('\uE7F4', "Tüm ekranı al", () => _ = GoruntuAsync(false)), "Tüm ekran"), Adli(_ucakDugme, "Uçak modu"));
        if (Gnome)
        {
            foreach (var x in new[] { Adli(_geceDugme, "Gece ışığı"), Adli(_sessizDugme, "Rahatsız etme") }) { satir.ColumnDefinitions.Add(new(1, GridUnitType.Star)); Grid.SetColumn(x, satir.Children.Count); satir.Children.Add(x); }
            satir.ColumnSpacing = 0;
        }
        satir.Margin = new(0, 4, 0, 0);
        _kontrolNotu.HorizontalAlignment = HorizontalAlignment.Center; _kontrolNotu.IsVisible = false;
        _kontrolAna.Children.AddRange([Kur.Esit(_wifiKaro, _btKaro), Satir(_sesDugme, _sesCubuk, _sesDeger, _sesOk), _sesCikislari, _parlaklikSatiri, satir, _kontrolNotu]);

        var geri = new Dugme(Kur.Dizi(Orientation.Horizontal, 5, new Simge('\uE76B', 11), _listeBaslik).Yer(kenar: new(8, 0, 12, 0)), () => { ListeyiKapat(); BoyAyarla(); }, null, 14) { Height = 28, Zemin = Renkler.Hap };
        _listeAnahtar = Kur.Hap("", () => { if (_liste == true) WifiTikla(); else BluetoothTikla(); });
        _listeAra = Kur.Hap("Yenile", () => _ = ListeyiYenileAsync(true));
        var kaydir = Kur.Kaydir(_listeSatirlari); kaydir.MaxHeight = 210;
        Control[] p = [geri.Yer(HorizontalAlignment.Left), _listeAnahtar.Yer(HorizontalAlignment.Right), _listeNotu, kaydir, _listeAra.Yer(HorizontalAlignment.Left), Kur.Hap("Sistem ayarları", SistemAyarlari).Yer(HorizontalAlignment.Right)];
        int[] s = [0, 0, 1, 2, 3, 3];
        for (var i = 0; i < p.Length; i++) { Grid.SetRow(p[i], s[i]); _kontrolListe.Children.Add(p[i]); }
        SesYaz();
        return Kur.Ust(_kontrolAna, _kontrolListe);
    }

    static bool Gnome => (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Contains("GNOME", StringComparison.OrdinalIgnoreCase) && Komut.Var("gsettings");

    void SesYaz()
    {
        if (_sesDugme is not null)
        {
            ((Simge)_sesDugme.Child!).Kod = SesSimgesi(_ses);
            if (!_sesCubuk.Suruyor) { _sesCubuk.Oran = _ses is { Kapali: false } ? _ses.Yuzde / 100.0 : 0; _sesDeger.Text = _ses is null ? "Yok" : _ses.Kapali ? "Kapalı" : $"%{_ses.Yuzde}"; }
            _sesCubuk.IsEnabled = _sesDugme.IsEnabled = _ses is not null;
            _sesOk.IsVisible = _u.Ses.CikisSecilebilir && _ses is not null;
            ((Simge)_mikDugme.Child!).Kod = _ses is { MikrofonKapali: true } ? '\uF781' : '\uE720';
            _mikDugme.Zemin = _ses is { MikrofonKapali: true } ? Renkler.Kirmizi : Renkler.Hap;
            _mikDugme.IsEnabled = _ses is { MikrofonVar: true };
        }
    }

    async Task KontrolYenileAsync()
    {
        if (_kontrolYenileniyor) return;
        _kontrolYenileniyor = true;
        try
        {
            await Task.WhenAll(_u.Wifi.YenileAsync(), _u.Bluetooth.YenileAsync());
            RadyoYaz();
            var p = _u.Donanim.Parlaklik;
            if (_parlaklikSatiri.IsVisible != p is not null) { _parlaklikSatiri.IsVisible = p is not null; BoyAyarla(); }
            if (p is { } o && !_parlaklikCubuk.Suruyor && DateTime.UtcNow - _parlaklikDokunma > TimeSpan.FromSeconds(1)) { _parlaklikCubuk.Oran = o; _parlaklikDeger.Text = $"%{o * 100:0}"; }
            if (Gnome)
            {
                GnomeYaz(_geceDugme, await Komut.OkuAsync("gsettings", "get", "org.gnome.settings-daemon.plugins.color", "night-light-enabled"), "true");
                GnomeYaz(_sessizDugme, await Komut.OkuAsync("gsettings", "get", "org.gnome.desktop.notifications", "show-banners"), "false");
            }
        }
        finally { _kontrolYenileniyor = false; }
    }

    void RadyoYaz()
    {
        var (w, b) = (_u.Wifi, _u.Bluetooth);
        (_wifiKaro.IsEnabled, _btKaro.IsEnabled) = (w.Var, b.Var);
        (_wifiKaro.Zemin, _btKaro.Zemin) = (w.Acik ? Renkler.Vurgu : Renkler.Hap, b.Acik ? Renkler.Vurgu : Renkler.Hap);
        _wifiAlt.Text = !w.Var ? "Yok" : !w.Acik ? "Kapalı" : w.BagliAg ?? "Bağlı değil";
        var bagli = b.Cihazlar.Where(c => c.Bagli).ToList();
        _btAlt.Text = !b.Var ? "Yok" : !b.Acik ? "Kapalı" : bagli.Count switch { 0 => "Açık", 1 => bagli[0].Pil is { } p ? $"{bagli[0].Ad} · %{p}" : bagli[0].Ad, var n => $"{n} cihaz bağlı" };
        _ucakDugme.IsEnabled = w.Var || b.Var;
        _ucakDugme.Zemin = _ucakDugme.IsEnabled && !w.Acik && !b.Acik ? Renkler.Vurgu : Renkler.Hap;
        if (_liste is { } l) _listeAnahtar.Yaz((l ? w.Acik : b.Acik) ? "Kapat" : "Aç");
    }

    async void WifiTikla()
    {
        await _u.Wifi.AcKapaAsync(!_u.Wifi.Acik);
        await Task.Delay(400);
        await KontrolYenileAsync();
        if (_liste == true) await ListeyiYenileAsync(true);
    }

    async void BluetoothTikla()
    {
        var ac = !_u.Bluetooth.Acik;
        if (!await _u.Bluetooth.AcKapaAsync(ac) && ac) Not("Bluetooth açılamadı. Uçak modu açık olabilir.");
        await KontrolYenileAsync();
        if (_liste == false) await ListeyiYenileAsync(true);
    }

    async void UcakTikla()
    {
        var ac = !_u.Wifi.Acik && !_u.Bluetooth.Acik;
        await Task.WhenAll(_u.Wifi.Var ? _u.Wifi.AcKapaAsync(ac) : Task.CompletedTask, _u.Bluetooth.Var ? _u.Bluetooth.AcKapaAsync(ac) : Task.CompletedTask);
        await Task.Delay(400);
        await KontrolYenileAsync();
    }

    static void GnomeYaz(Dugme d, string? deger, string acik) { d.IsEnabled = deger is not null; d.Zemin = deger?.Trim() == acik ? Renkler.Vurgu : Renkler.Hap; }
    async void GnomeTikla(Dugme d, string sema, string anahtar)
    {
        var yeni = (await Komut.OkuAsync("gsettings", "get", sema, anahtar))?.Trim() == "true" ? "false" : "true";
        await Komut.OkuAsync("gsettings", "set", sema, anahtar, yeni);
        await KontrolYenileAsync();
    }

    async void Not(string s)
    {
        _kontrolNotu.Text = s; _kontrolNotu.IsVisible = true; BoyAyarla();
        await Task.Delay(4000);
        if (_kontrolNotu.Text != s) return;
        _kontrolNotu.IsVisible = false; BoyAyarla();
    }

    async Task GoruntuAsync(bool alan)
    {
        Kapat();
        await Task.Delay(450); // Kada görüntüye girmesin.
        var yol = await EkranServisi.AlAsync(alan);
        if (yol is null) { Bildir('\uE783', "Ekran görüntüsü aracı bulunamadı", saniye: 4, renk: Renkler.Kirmizi); return; }
        if (yol.Length == 0) return;
        try { if (Clipboard is { } p) await Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(p, new(yol)); }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException) { Gunluk.Yaz("Görüntü panoya konamadı", e); }
        RafaEkle([yol], false);
        Bildir('\uE722', "Kaydedildi ve kopyalandı", saniye: 3, renk: Renkler.Yesil);
    }

    async Task CikislariAcAsync()
    {
        if (_sesCikislari.IsVisible) { _sesCikislari.IsVisible = false; BoyAyarla(); return; }
        _sesCikislari.Children.Clear();
        foreach (var c in await _u.Ses.CikislarAsync())
            _sesCikislari.Children.Add(ListeSatiri(c.Secili ? '\uE73E' : '\uE995', c.Baslik, "", async () => { await _u.Ses.CikisSecAsync(c.Ad); _sesCikislari.IsVisible = false; BoyAyarla(); }));
        _sesCikislari.IsVisible = true; BoyAyarla();
    }

    static Dugme ListeSatiri(char k, string ad, string sag, Action tik, double soluk = 1) =>
        new(Kur.Ust(new Simge(k, 15) { Opacity = soluk }.Yer(HorizontalAlignment.Left, kenar: new(10, 0, 0, 0)), Kur.Yazi(ad).Yer(kenar: new(40, 0, sag.Length > 0 ? 130 : 12, 0)), Kur.Yazi(sag, 12, renk: Renkler.Soluk).Yer(HorizontalAlignment.Right, kenar: new(0, 0, 12, 0))), tik, null, 12) { Height = 34 };

    void ListeAc(bool wifi)
    {
        _liste = wifi; _acikAg = null;
        _listeBaslik.Text = wifi ? "Wi-Fi" : "Bluetooth";
        _listeSatirlari.Children.Clear();
        (_kontrolAna.IsVisible, _kontrolListe.IsVisible) = (false, true);
        RadyoYaz();
        _ = ListeyiYenileAsync(true);
    }

    void ListeyiKapat()
    {
        if (_liste == false) _ = _u.Bluetooth.AraAsync(false);
        _liste = null;
        (_kontrolAna.IsVisible, _kontrolListe.IsVisible, _sesCikislari.IsVisible) = (true, false, false);
    }

    void ListeNotu(string s) { _listeNotu.Text = s; _listeNotu.IsVisible = s.Length > 0; BoyAyarla(); }

    async Task ListeyiYenileAsync(bool ara)
    {
        var wifi = _liste == true;
        if (wifi)
        {
            if (_u.Wifi.Acik && ara) { if (_listeSatirlari.Children.Count == 0) { await WifiYaz(); } ListeNotu("Ağlar aranıyor…"); await _u.Wifi.AraAsync(); await Task.Delay(2500); }
            if (_liste == true && !_baglaniyor && _acikAg is null) await WifiYaz();
        }
        else
        {
            if (_u.Bluetooth.Acik && ara) { BtYaz(); ListeNotu("Cihazlar aranıyor…"); await _u.Bluetooth.AraAsync(true); }
            for (var i = 0; i < (ara ? 5 : 1) && _liste == false; i++)
            {
                if (ara) await Task.Delay(2000);
                if (_baglaniyor) return;
                await _u.Bluetooth.YenileAsync(); RadyoYaz();
                if (_liste == false) BtYaz();
            }
            await _u.Bluetooth.AraAsync(false);
        }
    }

    async Task WifiYaz()
    {
        await _u.Wifi.YenileAsync(); RadyoYaz();
        var aglar = _u.Wifi.Acik ? await _u.Wifi.AglarAsync() : [];
        if (_liste != true) return;
        _listeSatirlari.Children.Clear();
        foreach (var a in aglar)
        {
            var k = a.Sinyal switch { >= 70 => '\uE701', >= 45 => '\uE874', >= 20 => '\uE873', _ => '\uE872' };
            _listeSatirlari.Children.Add(ListeSatiri(k, a.Ad, a.Bagli ? "Bağlı" : a.Profil is not null ? "Kayıtlı" : a.Guvenlik == AgGuvenligi.Acik ? "Parolasız" : "", () => WifiSec(a)));
        }
        ListeNotu(!_u.Wifi.Acik ? "Wi-Fi kapalı" : aglar.Count == 0 ? "Ağ bulunamadı" : "");
    }

    void WifiSec(WifiAgi a)
    {
        if (_baglaniyor) return;
        if (a.Bagli) { _ = KesAsync(); return; }
        if (a.Guvenlik == AgGuvenligi.Kurumsal && a.Profil is null) { ListeNotu("Bu ağa sistem ayarlarından bağlanılır."); return; }
        if (a.Guvenlik == AgGuvenligi.Parola && a.Profil is null) ParolaSor(a, "Parola");
        else _ = WifiBaglanAsync(a, null);

        async Task KesAsync() { ListeNotu("Bağlantı kesiliyor…"); await _u.Wifi.KesAsync(); await Task.Delay(600); await WifiYaz(); }
    }

    void ParolaSor(WifiAgi a, string ipucu)
    {
        var sira = _listeSatirlari.Children.OfType<Dugme>().ToList().FindIndex(d => (d.Child as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text == a.Ad);
        foreach (var e in _listeSatirlari.Children.OfType<Border>().Where(b => b.Name == "parola").ToList()) _listeSatirlari.Children.Remove(e);
        var kutu = Kur.Kutu(ipucu, 90, '•');
        void Gonder()
        {
            if (!Kablosuz.ParolaUygun(kutu.Text ?? "")) { ListeNotu("Parola en az 8 karakter olmalı."); return; }
            _ = WifiBaglanAsync(a, kutu.Text);
        }
        kutu.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Gonder(); } };
        var satir = new Border { Name = "parola", Height = 34, CornerRadius = new(17), Background = Renkler.Hap, Margin = new(0, 2, 0, 4), Child = Kur.Ust(kutu, Kur.Hap("Bağlan", Gonder).Yer(HorizontalAlignment.Right, kenar: new(0, 0, 3, 0))) };
        _listeSatirlari.Children.Insert(Math.Min(sira + 1, _listeSatirlari.Children.Count), satir);
        _acikAg = a.Ad;
        BoyAyarla(); Activate(); kutu.Focus();
    }

    async Task WifiBaglanAsync(WifiAgi a, string? parola)
    {
        (_baglaniyor, _acikAg) = (true, null);
        ListeNotu($"{a.Ad} ağına bağlanılıyor…");
        WifiSonuc s;
        try { s = await _u.Wifi.BaglanAsync(a, parola); }
        finally { _baglaniyor = false; }
        if (_liste != true) { Bildir(s == WifiSonuc.Tamam ? '\uE701' : '\uEB5E', s == WifiSonuc.Tamam ? $"{a.Ad} ağına bağlandı" : $"{a.Ad} ağına bağlanılamadı", renk: s == WifiSonuc.Tamam ? Renkler.Yesil : Renkler.Kirmizi); return; }
        await WifiYaz();
        if (s == WifiSonuc.ParolaYanlis) { ParolaSor(a, "Parolayı yeniden yaz"); ListeNotu("Bağlanılamadı. Parola yanlış olabilir."); }
        else if (s == WifiSonuc.Olmadi) ListeNotu("Bağlanılamadı.");
    }

    void BtYaz()
    {
        _listeSatirlari.Children.Clear();
        foreach (var c in _u.Bluetooth.Cihazlar)
        {
            var k = c.Tur switch { BtTuru.Ses => '\uE7F6', BtTuru.Telefon => '\uE8EA', BtTuru.Bilgisayar => '\uE7F8', BtTuru.Klavye => '\uE765', BtTuru.Fare => '\uE962', BtTuru.OyunKolu => '\uE7FC', _ => '\uE702' };
            var sag = c.Bagli ? c.Pil is { } p ? $"Bağlı · %{p}" : "Bağlı" : c.Esli ? "Eşli" : "Yeni";
            _listeSatirlari.Children.Add(ListeSatiri(k, c.Ad, sag, () => _ = BtSecAsync(c)));
        }
        ListeNotu(!_u.Bluetooth.Acik ? "Bluetooth kapalı" : _u.Bluetooth.Cihazlar.Count == 0 ? "Cihaz bulunamadı" : "");
    }

    async Task BtSecAsync(BtCihazi c)
    {
        if (_baglaniyor) return;
        _baglaniyor = true;
        ListeNotu(c.Bagli ? $"{c.Ad} bağlantısı kesiliyor…" : $"{c.Ad} cihazına bağlanılıyor…");
        bool oldu;
        try { oldu = c.Bagli ? await _u.Bluetooth.KesAsync(c) : await _u.Bluetooth.BaglanAsync(c); }
        finally { _baglaniyor = false; }
        await _u.Bluetooth.YenileAsync(); RadyoYaz();
        if (_liste != false) return;
        BtYaz();
        if (!oldu) ListeNotu(c.Esli ? "Bağlanılamadı. Cihaz açık ve yakında mı?" : "Eşleşmedi. Kod isteyen cihazı sistem ayarlarından eşle.");
    }

    void SistemAyarlari()
    {
        var wifi = _liste == true;
        Kapat();
        (string, string[])[] araclar = [("gnome-control-center", [wifi ? "wifi" : "bluetooth"]), ("systemsettings", [wifi ? "kcm_networkmanagement" : "kcm_bluetooth"]), ("cinnamon-settings", [wifi ? "network" : "blueberry"]), ("nm-connection-editor", []), ("blueman-manager", [])];
        foreach (var (ad, a) in araclar) if (Komut.Var(ad) && Komut.Baslat(ad, a)) return;
        Bildir('\uE783', "Ayarlar uygulaması bulunamadı", renk: Renkler.Kirmizi);
    }
}
