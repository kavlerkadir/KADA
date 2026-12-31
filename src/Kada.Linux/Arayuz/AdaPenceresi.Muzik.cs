using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Kada.Core;
using Kada.Linux;
using Kada.Services;

namespace Kada.Arayuz;

public sealed partial class AdaPenceresi
{
    readonly TextBox _arama = Kur.Kutu("Şarkı ya da sanatçı ara", 36);
    readonly TextBlock _aramaNotu = Kur.Yazi(renk: Renkler.Soluk), _baslik = Kur.Yazi(boy: 15, kalin: true), _sanatci = Kur.Yazi(renk: Renkler.Soluk), _konum = Kur.Yazi(boy: 11, renk: Renkler.Soluk), _sure = Kur.Yazi(boy: 11, renk: Renkler.Soluk), _muzikSesDeger = Kur.Yazi();
    readonly StackPanel _sonuclar = new() { IsVisible = false };
    readonly Border _kapak = new() { Width = 104, Height = 104, CornerRadius = new(14), Background = Renkler.Hap, ClipToBounds = true };
    readonly Cubuk _konumCubuk = new("Şarkı konumu") { BirakincaBildir = true, Kalinlik = 5, Height = 16, Dolgu = Renkler.Vurgu }, _muzikSes = new("Şarkının sesi") { Kalinlik = 6 };
    Dugme _siraDugme = null!, _oynat = null!, _aramaSil = null!, _muzikSesDugme = null!, _muzikAc = null!;
    Grid _calanSatir = null!, _konumSatiri = null!, _muzikYok = null!, _muzikSesSatiri = null!;
    CancellationTokenSource? _aramaIptal;
    string? _kapakYolu;

    Control MuzikSayfasi()
    {
        _aramaSil = Kur.Ikon('\uE711', () => { _arama.Text = ""; }, "Aramayı temizle", 12); _aramaSil.IsVisible = false;
        _arama.Padding = new(37, 0, 36, 0);
        _arama.TextChanged += (_, _) => { _aramaSil.IsVisible = _arama.Text?.Length > 0; YazarkenAra(); };
        _arama.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _yazmaBekle.Stop(); _ = AraAsync(enter: true); } };
        _arama.PointerPressed += (_, _) => Activate();
        var arama = new Border { Height = 34, CornerRadius = new(17), Background = Renkler.Hap, Child = Kur.Ust(_arama, new Simge('\uE721', 13) { Renk = Renkler.Soluk }.Yer(HorizontalAlignment.Left, kenar: new(12, 0, 0, 0)), _aramaSil.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 3, 0))) };

        _oynat = Kur.Ikon('\uE768', () => _ = _u.Medya.OynatAsync(), "Oynat ya da duraklat", 20, 40);
        _konumCubuk.Degisti += o => { if (_u.Medya.Durum is { } d) _ = _u.Medya.SarAsync(d.Sure * o); };
        _konumSatiri = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        foreach (var (c, i) in new (Control, int)[] { (_konum, 0), (_konumCubuk, 1), (_sure, 2) }) { Grid.SetColumn(c, i); _konumSatiri.Children.Add(c); }
        var sag = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), Margin = new(120, 0, 0, 0) };
        foreach (var (c, i) in new (Control, int)[] { (_baslik, 0), (_sanatci, 1), (_konumSatiri, 2), (Kur.Dizi(Orientation.Horizontal, 14, Kur.Ikon('\uE892', () => _ = _u.Medya.OncekiAsync(), "Önceki", 16), _oynat, Kur.Ikon('\uE893', () => _ = SiradakineGecAsync(), "Sonraki", 16)).Yer(HorizontalAlignment.Center), 3) }) { Grid.SetRow(c, i); sag.Children.Add(c); }
        _calanSatir = new Grid { Height = 104, Children = { _kapak.Yer(HorizontalAlignment.Left), sag } };

        _muzikAc = Kur.Hap("", MuzikUygulamasiAc);
        _muzikYok = new Grid { Height = 28, Children = { Kur.Yazi("Şu an çalan bir şey yok", renk: Renkler.Soluk).Yer(kenar: new(16, 0, 0, 0)), _muzikAc.Yer(HorizontalAlignment.Right) } };
        _muzikSesDugme = Kur.Ikon('\uE995', SarkiSesiKapatAc, "Şarkının sesini kapat ya da aç", 16);
        _muzikSes.Degisti += o => { _muzikSesDeger.Text = $"%{o * 100:0}"; SarkiSesiSuruklendi(o); };
        _muzikSesSatiri = new Grid { Height = 28, Children = { _muzikSesDugme.Yer(HorizontalAlignment.Left), _muzikSes.Yer(kenar: new(40, 0, 60, 0)), _muzikSesDeger.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 4, 0)) } };
        _siraDugme = new Dugme(_siraYazisi.Yer(HorizontalAlignment.Left, kenar: new(12, 0, 12, 0)), () => { _siraAcik = true; SirayiYaz(); }, "Sıradaki şarkılar") { Height = 30, Zemin = Renkler.Hap, IsVisible = false };
        _aramaNotu.Margin = new(16, 0, 0, 0); _aramaNotu.IsVisible = false;
        SarkiSesiYaz(_sarkiSesi); MuzikAdiYaz();
        return Kur.Dizi(Orientation.Vertical, 10, arama, _aramaNotu, _sonuclar, _calanSatir, _muzikYok, _muzikSesSatiri, _siraDugme);
    }

    void MuzikYaz()
    {
        if (_oynat is null) return;
        var d = _u.Medya.Durum;
        var aramada = _sonuclar.Children.Count > 0;
        (_calanSatir.IsVisible, _muzikYok.IsVisible) = (d is not null && !aramada, d is null && !aramada);
        _muzikSesSatiri.IsVisible = d is not null && !aramada;
        _siraDugme.IsVisible = d is not null && !aramada && _siradakiler.Count > 0;
        if (_siradakiler.Count > 0) _siraYazisi.Text = $"Sırada: {_siradakiler[0].Sarki.Baslik}";
        if (d is not null)
        {
            (_baslik.Text, _sanatci.Text) = (d.Baslik, d.Sanatci);
            ((Simge)_oynat.Child!).Kod = d.Caliyor ? '\uE769' : '\uE768';
            _konumSatiri.IsVisible = d.Sure > TimeSpan.Zero;
            _konumCubuk.IsEnabled = d.Sarilir;
            if (d.Kapak != _kapakYolu) { _kapakYolu = d.Kapak; _ = KapakAsync(d.Kapak); }
            MuzikKonumYaz();
        }
        else if (_kapakYolu is not null || _kapak.Child is null) { _kapakYolu = null; _ = KapakAsync(null); }
        BoyAyarla();
    }

    void MuzikKonumYaz()
    {
        if (_u.Medya.Durum is not { } d || d.Sure <= TimeSpan.Zero || _konumCubuk.Suruyor) return;
        var k = d.SimdikiKonum;
        (_konum.Text, _sure.Text, _konumCubuk.Oran) = (Bicim.Sure(k), Bicim.Sure(d.Sure), k / d.Sure);
    }

    async Task KapakAsync(string? yol)
    {
        var b = await ResimAsync(yol, 208);
        if (yol != _kapakYolu) return;
        _kapak.Child = b is null ? new Simge('\uE8D6', 34) { Renk = Renkler.Soluk } : new Image { Source = b, Stretch = Stretch.UniformToFill };
    }

    static async Task<Bitmap?> ResimAsync(string? yol, int boy)
    {
        if (yol is null || !Uri.TryCreate(yol, UriKind.Absolute, out var u)) return null;
        try
        {
            if (u.IsFile) return await Task.Run(() => { using var f = File.OpenRead(u.LocalPath); return Bitmap.DecodeToWidth(f, boy); });
            if (u.Scheme is not ("https" or "http")) return null;
            using var s = new MemoryStream(await SarkiArama.Ag.GetByteArrayAsync(u));
            return Bitmap.DecodeToWidth(s, boy);
        }
        catch (Exception e) { Gunluk.Yaz($"Kapak okunamadı: {e.GetType().Name}"); return null; } // Bozuk resimde çizim kitaplığı farklı hatalar verebilir.
    }

    void AramaNotu(string s) { _aramaNotu.Text = s; _aramaNotu.IsVisible = s.Length > 0; _sonuclar.IsVisible = _sonuclar.Children.Count > 0; _sonuclar.MinHeight = _siraAcik ? 184 : 0; MuzikYaz(); }

    readonly DispatcherTimer _yazmaBekle = new();
    /// <summary>Sonuçları ekranda olan yazı; aynı yazı ikinci kez aranmaz.</summary>
    string _aranan = "";

    /// <summary>Yazarken, kısa bir duraklamada sonuçlar kendiliğinden gelir.</summary>
    void YazarkenAra()
    {
        _yazmaBekle.Stop();
        var yazi = _arama.Text?.Trim() ?? "";
        if (yazi.Length == 0)
        {
            _aramaIptal?.Cancel(); _aranan = "";
            if (!_siraAcik) { _sonuclar.Children.Clear(); AramaNotu(""); }
            return;
        }
        if (yazi.Length < 2 || yazi == _aranan) return;
        _yazmaBekle.Interval = _u.Muzik?.YazmaBeklemesi ?? TimeSpan.FromMilliseconds(300);
        _yazmaBekle.Start();
    }

    void AramayiBitir()
    {
        _aramaIptal?.Cancel(); _yazmaBekle.Stop(); _aranan = ""; _siraAcik = false;
        _sonuclar.Children.Clear(); _arama.Text = ""; AramaNotu("");
    }

    async Task AraAsync(bool enter = false)
    {
        var sorgu = _arama.Text?.Trim() ?? "";
        if (sorgu.Length == 0) return;
        _aramaIptal?.Cancel();
        var iptal = (_aramaIptal = new()).Token;
        _siraAcik = false;
        if (_u.Muzik is not { } m) { UygulamaSor(); return; }
        if (m.Kimlik == MuzikUygulamasi.Diger) return;
        var iceride = m.IcerideArar(_u.Spotify.Bagli);
        if (enter && !iceride) { UygulamadaAra(m, sorgu); return; }
        // Eski sonuçlar yenileri gelene kadar kalır; liste her harfte yanıp sönmesin.
        if (_sonuclar.Children.Count == 0) AramaNotu("Aranıyor…");
        try
        {
            var sonuc = m.Kimlik switch
            {
                MuzikUygulamasi.YouTubeMusic => await SarkiArama.AraAsync(sorgu, iptal),
                MuzikUygulamasi.Spotify when iceride => await _u.Spotify.AraAsync(sorgu, iptal),
                _ => await MuzikArama.AraAsync(iceride ? m.Kimlik : MuzikUygulamasi.Deezer, sorgu, iptal)
            };
            if (iptal.IsCancellationRequested) return;
            _aranan = sorgu;
            SonucYaz(m, sonuc, iceride);
            AramaNotu(sonuc.Count == 0 ? "Sonuç bulunamadı" : "");
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { }
        catch (SpotifyHatasi e) { Gunluk.Yaz($"Spotify araması: {e.Message}"); _sonuclar.Children.Clear(); AramaNotu(e.Yazi); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException) { Gunluk.Yaz($"Şarkı araması: {e.GetType().Name}"); _sonuclar.Children.Clear(); AramaNotu("Arama yapılamadı. İnternetini kontrol et."); }
    }

    void UygulamadaAra(MuzikBilgisi m, string yazi)
    {
        var (uygulama, web) = m.AramaSayfasi(yazi);
        AramayiBitir(); Kapat(); UygulamadaAc(uygulama, web);
    }

    void SonucYaz(MuzikBilgisi m, IReadOnlyList<SarkiSonucu> liste, bool eklenir)
    {
        _sonuclar.Children.Clear();
        foreach (var s in liste)
            _sonuclar.Children.Add(SarkiSatiri(s, eklenir ? () => _ = SarkiAcAsync(m, s) : () => UygulamadaAra(m, MuzikBilgisi.AramaYazisi(s)),
                eklenir ? ('\uE710', $"Sıraya ekle: {s.Baslik}", async d => { d.IsEnabled = false; if (await SirayaEkleAsync(s)) ((Simge)d.Child!).Kod = '\uE73E'; else d.IsEnabled = true; }) : null));
        if (liste.Count > 0 && !eklenir)
            _sonuclar.Children.Add(Kur.Yazi($"Seçtiğin şarkı {m.Yerde} aranır." + (m.Kimlik == MuzikUygulamasi.Spotify ? " Buradan çalmak ve sıra için ayarlardan bağlan." : $" {m.Ad} sıraya eklemeye izin vermiyor."), 11, renk: Renkler.Soluk).Yer(kenar: new(6, 6, 6, 4)));
    }

    /// <summary>Kapak, ad ve ayrıntıdan oluşan satır; sağına düğme eklenebilir.</summary>
    static Panel SarkiSatiri(SarkiSonucu s, Action tik, (char Simge, string Ad, Func<Dugme, Task> Is)? sag)
    {
        var kapak = new Border { Width = 36, Height = 36, CornerRadius = new(8), ClipToBounds = true, Background = Renkler.Hap };
        var satir = Kur.Ust(new Dugme(Kur.Ust(kapak.Yer(HorizontalAlignment.Left, kenar: new(6, 0, 0, 0)), Kur.Dizi(Orientation.Vertical, 0, Kur.Yazi(s.Baslik), Kur.Yazi(s.Ayrinti, 11, renk: Renkler.Soluk)).Yer(kenar: new(52, 0, 48, 0))), tik, null, 12) { Height = 46 });
        if (sag is { } g)
        {
            Dugme d = null!;
            d = Kur.Ikon(g.Simge, () => _ = g.Is(d), g.Ad, 13, 34);
            satir.Children.Add(d.Yer(HorizontalAlignment.Right, kenar: new(0, 0, 6, 0)));
        }
        _ = Dispatcher.UIThread.InvokeAsync(async () => { if (await ResimAsync(s.Kapak, 72) is { } b) kapak.Child = new Image { Source = b, Stretch = Stretch.UniformToFill }; });
        return satir;
    }
}
