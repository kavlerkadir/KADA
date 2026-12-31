using Avalonia.Media;
using Kada.Core;
using Kada.Linux;
using Kada.Services;

namespace Kada.Arayuz;

/// <summary>Şarkının kendi sesi ve şarkı kısayolları. Buradaki hiçbir şey genel sesi değiştirmez.</summary>
public sealed partial class AdaPenceresi
{
    const string AcIsi = "ac", MikrofonIsi = "mikrofon";
    bool _tuslarBekliyor, _sarkiYaziliyor;
    double? _sarkiSesi, _oncekiSes, _istenenSes;
    int _sarkiOkuma;

    List<(string, string)> Tuslar() => _tuslarBekliyor ? [] : [(_u.Ayarlar.Kisayol, AcIsi), (_u.Ayarlar.MikrofonKisayolu, MikrofonIsi), .. _u.Ayarlar.SarkiTuslari.Select(t => (t.Value, t.Key))];
    void TuslariKur() => _u.X11.KisayolDegistir(Tuslar());

    /// <summary>Ayarlarda yeni tuş beklenirken eski kısayollar çalışmaz, yoksa basılan tuş ayara ulaşmaz.</summary>
    public void TuslariBeklet(bool beklet) { _tuslarBekliyor = beklet; TuslariKur(); }

    void TusaBasildi(string is_)
    {
        if (is_ == AcIsi) AcKapa();
        else if (is_ == MikrofonIsi) MikrofonTikla();
        else if (Enum.TryParse<SarkiIsi>(is_, out var i)) _ = SarkiIsiYapAsync(i);
    }

    public Task SarkiIsiYapAsync(SarkiIsi i) => i switch
    {
        SarkiIsi.Durdur => _u.Medya.OynatAsync(),
        SarkiIsi.Sonraki => SiradakineGecAsync(),
        SarkiIsi.Onceki => _u.Medya.OncekiAsync(),
        _ => SarkiSesiAyarlaAsync(s => SarkiKisayollari.YeniSes(i, s, _u.Ayarlar.SarkiAdimi, _u.Ayarlar.SarkiSeviyeleri) ?? s)
    };

    public async Task SarkiSesiAyarlaAsync(Func<double, double> yeni)
    {
        var ses = await _u.SarkiSesi.AyarlaAsync(yeni);
        _sarkiOkuma++;
        SarkiSesiYaz(ses);
        if (ses is { } y) Bildir('\uE8D6', "", $"%{y * 100:0}", 1.6, oran: y);
        else Bildir('\uE783', _u.Medya.Durum is null ? "Şu an çalan bir şey yok" : "Şarkının sesi bulunamadı");
    }

    async Task SarkiSesiOkuAsync()
    {
        if (_sarkiYaziliyor || _u.Medya.Durum is null) return;
        var no = ++_sarkiOkuma;
        var ses = await _u.SarkiSesi.OkuAsync();
        if (no == _sarkiOkuma && !_sarkiYaziliyor) SarkiSesiYaz(ses);
    }

    void SarkiSesiYaz(double? ses)
    {
        _sarkiSesi = ses;
        if (_muzikSesDugme is null) return;
        ((Simge)_muzikSesDugme.Child!).Kod = ses is null or < 0.005 ? '\uE74F' : ses < 0.5 ? '\uE994' : '\uE995';
        _muzikSesDugme.IsEnabled = _muzikSes.IsEnabled = ses is not null;
        _muzikSes.Opacity = ses is null ? 0.4 : 1;
        if (_muzikSes.Suruyor) return;
        _muzikSes.Oran = ses ?? 0;
        _muzikSesDeger.Text = ses is { } s ? $"%{s * 100:0}" : "Yok";
    }

    /// <summary>Çubuk sürüklenirken yalnızca son istenen değer yazılır.</summary>
    async void SarkiSesiSuruklendi(double oran)
    {
        _istenenSes = oran;
        if (_sarkiYaziliyor) return;
        _sarkiYaziliyor = true;
        try { while (_istenenSes is { } i) { _istenenSes = null; SarkiSesiYaz(await _u.SarkiSesi.AyarlaAsync(_ => i)); } }
        finally { _sarkiYaziliyor = false; }
    }

    void SarkiSesiKapatAc()
    {
        if (_sarkiSesi is not { } ses) return;
        if (ses > 0.005) { _oncekiSes = ses; SarkiSesiSuruklendi(0); } else SarkiSesiSuruklendi(_oncekiSes ?? 0.5);
    }

    // ---- Seçili müzik uygulaması ----

    void MuzikAdiYaz()
    {
        if (_muzikAc is null) return;
        var m = _u.Muzik;
        var yok = m is null or { Kimlik: MuzikUygulamasi.Diger };
        _arama.PlaceholderText = m is null ? "Şarkı ya da sanatçı ara" : yok ? "Aramak için ayarlardan müzik uygulamanı seç" : $"{m.Yerde} şarkı ara";
        _arama.IsEnabled = m?.Kimlik != MuzikUygulamasi.Diger;
        ((Avalonia.Controls.TextBlock)_muzikAc.Child!).Text = m is null ? "Müzik uygulamanı seç" : yok ? "Müzik ayarları" : m.AcYazisi;
    }

    void MuzikUygulamasiAc()
    {
        Kapat();
        if (_u.Muzik is not { Kimlik: not MuzikUygulamasi.Diger } m) { _u.AyarlariAc(false, true); return; }
        UygulamadaAc(m.Sema is { } s ? s + ":" : null, m.Site);
    }

    /// <summary>Uygulama kuruluysa orada, değilse tarayıcıda açar.</summary>
    static async void UygulamadaAc(string? uygulama, string web)
    {
        var kurulu = uygulama is not null && !string.IsNullOrWhiteSpace(await Komut.OkuAsync("xdg-mime", "query", "default", "x-scheme-handler/" + uygulama[..uygulama.IndexOf(':')]));
        Komut.Ac(kurulu ? uygulama! : web);
    }

    /// <summary>Müzik uygulaması seçilmemişse ilk aramada sorulur; seçince arama sürer.</summary>
    void UygulamaSor()
    {
        _sonuclar.Children.Clear();
        _sonuclar.Children.Add(Kur.Yazi("Hangi uygulamayı kullanıyorsun?", kalin: true).Yer(kenar: new(6, 4, 0, 8)));
        foreach (var satir in MuzikBilgisi.Hepsi.Chunk(4))
            _sonuclar.Children.Add(Kur.Dizi(Avalonia.Layout.Orientation.Horizontal, 8, [.. satir.Select(b => Kur.Hap(b.Ad, () =>
            {
                _u.Ayarlar.MuzikUygulamasi = b.Kimlik.ToString(); _u.Kaydet(); AyarlarDegisti();
                _sonuclar.Children.Clear(); AramaNotu("");
                if (b.Kimlik == MuzikUygulamasi.Diger) _arama.Text = ""; else _ = AraAsync();
            }))]).Yer(kenar: new(0, 0, 0, 8)));
        AramaNotu("");
    }

    async Task SarkiAcAsync(MuzikBilgisi m, SarkiSonucu s)
    {
        if (m.SarkiSayfasi(s.Kimlik) is not { } a) return;
        _aramaIptal?.Cancel(); _yazmaBekle.Stop(); _siraAcik = false;
        if (m.Kimlik != MuzikUygulamasi.Spotify)
        {
            AramayiBitir(); Kapat();
            await Task.WhenAny(_u.Medya.DuraklatAsync(), Task.Delay(800)); // Eski sekme yenisinin altında çalmaya devam etmesin.
            UygulamadaAc(a.Uygulama, a.Web);
            return;
        }
        _sonuclar.Children.Clear(); AramaNotu($"Açılıyor: {s.Baslik}");
        try
        {
            using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await _u.Spotify.CalAsync(s, () => UygulamadaAc("spotify:", m.Site), sure.Token);
            _arama.Text = ""; AramaNotu("");
        }
        catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or System.Text.Json.JsonException)
        {
            // Başlatılamayan şarkı en azından Spotify'da açılır.
            Gunluk.Yaz($"Spotify çalma: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}");
            _arama.Text = ""; AramaNotu(""); Kapat();
            UygulamadaAc(a.Uygulama, a.Web);
            Bildir('\uE783', e is SpotifyHatasi { Tur: SpotifyHata.Premium } ? "Spotify Premium gerekiyor" : "Açılan şarkıda oynat'a bas", saniye: 5, renk: Renkler.Vurgu);
        }
    }

    // ---- Klavye ışığı ----

    readonly Avalonia.Controls.StackPanel _klavyeIsigi = new() { Spacing = 8, Margin = new(0, 4, 0, 0) };

    void KlavyeIsigiYaz()
    {
        _klavyeIsigi.Children.Clear();
        var en = DonanimServisi.KlavyeEnParlak;
        _klavyeIsigi.Children.Add(Kur.Yazi("Klavye ışığı", renk: Renkler.Soluk));
        if (en <= 0 || DonanimServisi.KlavyeKademe is not { } simdi)
        {
            _klavyeIsigi.Children.Add(Kur.Yazi("Linux çekirdeği bu klavyede ayarlanabilen bir ışık görmüyor.", 12));
            _klavyeIsigi.Children.Add(Kur.Yazi("Işığı varsa Fn ile üstünde klavye ya da ışık simgesi olan tuşa bas.", 12, renk: Renkler.Soluk));
            return;
        }
        // Az kademeli klavyede düğmeler, çok kademelide yüzde adımları.
        int[] kademeler = en <= 4 ? [.. Enumerable.Range(0, en + 1)] : [0, en / 4, en / 2, en * 3 / 4, en];
        var secili = kademeler.MinBy(k => Math.Abs(k - simdi));
        string Ad(int k) => k == 0 ? "Kapalı" : en == 1 ? "Açık" : $"%{Math.Round(100.0 * k / en):0}";
        _klavyeIsigi.Children.Add(Kur.Esit([.. kademeler.Select(k => new Dugme(Kur.Yazi(Ad(k)).Yer(Avalonia.Layout.HorizontalAlignment.Center), async () =>
        {
            if (await DonanimServisi.KlavyeYazAsync(k)) KlavyeIsigiYaz(); else _modNotu.Text = "Klavye ışığı değiştirilemedi";
        }, $"Klavye ışığı {Ad(k)}") { Height = 34, Zemin = k == secili ? Renkler.Vurgu : Renkler.Hap })]));
    }
}
