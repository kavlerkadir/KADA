using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Kada.Core;
using Kada.Services;

namespace Kada.Views;

/// <summary>
/// Şarkı sırası. YouTube Music ve bağlı Spotify kendi sırasını tutar, KADA ona ekler ve gösterir. Dışarıdan eklenemeyenlerde
/// (Deezer, Apple Music, tarayıcıdaki YouTube Music) sırayı KADA tutar ve şarkı bitince sonrakini açar.
/// </summary>
public partial class AdaPenceresi
{
    sealed record SiraSatir(SarkiSonucu Sarki, Func<Task>? Cal, Func<Task>? Sil);

    readonly SarkiSirasi _bekleyenler = new();
    readonly DispatcherTimer _siraTik = new() { Interval = TimeSpan.FromSeconds(1) };
    List<SiraSatir> _siradakiler = [];
    MuzikUygulamasi? _siraUygulamasi;
    bool _siraAcik, _siraBekliyor, _siraOkunuyor;
    string? _siraParcasi;

    void SiraKur() => _siraTik.Tick += (_, _) => SirayaBak();

    bool KendiSayfasi => _u.Muzik?.Kimlik == MuzikUygulamasi.YouTubeMusic && !Tarayicida;
    string? ParcaKimligi => _medya.Parca is { } p ? p.Baslik + "\n" + p.Sanatci : null;

    /// <summary>Seçili uygulamada sıraya eklenebiliyor mu.</summary>
    bool SirayaEklenir(MuzikBilgisi m) => m.IcerideArar(_u.Spotify.Bagli);

    /// <summary>Çalan bir şey yoksa eklenen şarkı doğrudan başlar.</summary>
    async Task<bool> SirayaEkleAsync(SarkiSonucu s)
    {
        if (_u.Muzik is not { } m) return false;
        if (_medya.Parca is null && _bekleyenler.Bos) { await CalAsync(s); return true; }
        if (m.Kimlik == MuzikUygulamasi.Spotify)
        {
            try
            {
                using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await _u.Spotify.SirayaEkleAsync(s.Kimlik, sure.Token);
            }
            catch (SpotifyHatasi e) when (e.Tur == SpotifyHata.CihazYok) { await CalAsync(s); return true; } // Spotify'da çalan yok.
            catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or JsonException)
            {
                Gunluk.Yaz($"Spotify sırası: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}");
                AramaNotu.Text = ""; Bildir(new("\uE783", e is SpotifyHatasi h ? h.Yazi : "Spotify yanıt vermedi", "", 5, Kirmizi));
                return false;
            }
        }
        else if (!KendiSayfasi || !await _u.YtMuzik.SirayaEkleAsync([s.Kimlik]))
        {
            if (KendiSayfasi && !_u.YtMuzik.Acik) { await CalAsync(s); return true; }
            _siraUygulamasi = m.Kimlik;
            if (!_bekleyenler.Ekle(s)) return false;
            _siraTik.Start();
        }
        await SirayiOkuAsync();
        return true;
    }

    /// <summary>Yalnızca KADA'nın tuttuğu sıra doluyken saniyede bir çalışır.</summary>
    void SirayaBak()
    {
        if (_u.Muzik?.Kimlik != _siraUygulamasi) _bekleyenler.Bosalt(); // Başka uygulamanın şarkıları burada açılamaz.
        if (_bekleyenler.Bos) { _siraTik.Stop(); _siraBekliyor = false; SirayiYenile(); return; }
        if (_bekleyenler.Bitti(ParcaKimligi, _medya.Caliyor, _medya.Konum, _medya.Sure)) _siraBekliyor = true;
        // Tarayıcı ya da uygulama açmak oyunun önüne geçerdi; oyundan çıkınca açılır.
        if (_siraBekliyor && (KendiSayfasi || !_gizliIstek)) _ = KadaSirasindanCalAsync(_bekleyenler.Sonraki());
    }

    async Task KadaSirasindanCalAsync(SarkiSonucu? s)
    {
        _siraBekliyor = false;
        if (s is null) return;
        await CalAsync(s);
        await SirayiOkuAsync();
    }

    async Task SiradakineGecAsync()
    {
        if (_bekleyenler.Bos) await _medya.Sonraki(); else await KadaSirasindanCalAsync(_bekleyenler.Sonraki());
    }

    void SirayiYenile() { if (_acik && _sekme == Sekme.Muzik && !_onizleme) _ = SirayiOkuAsync(); }

    async Task SirayiOkuAsync()
    {
        if (_siraOkunuyor || _u.Muzik is not { } m) return;
        _siraOkunuyor = true;
        try
        {
            _siraParcasi = ParcaKimligi;
            List<SiraSatir> liste = [.. _bekleyenler.Liste.Select(s => new SiraSatir(s, () => KadaSirasindanCalAsync(_bekleyenler.Atla(s)), () => { _bekleyenler.Sil(s); return Task.CompletedTask; }))];
            if (KendiSayfasi && _u.YtMuzik.Acik)
                liste.AddRange((await _u.YtMuzik.SiraAsync()).Select(x => new SiraSatir(x.Sarki, async () => { if (!await _u.YtMuzik.SiradanCalAsync(x)) await CalAsync(x.Sarki); }, () => _u.YtMuzik.SiradanSilAsync(x))));
            else if (m.Kimlik == MuzikUygulamasi.Spotify && _u.Spotify.Bagli && _medya.Parca is not null)
                try
                {
                    using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    liste.AddRange((await _u.Spotify.SiraAsync(sure.Token)).Select(s => new SiraSatir(s, () => CalAsync(s), null))); // Spotify sıradan silmeye izin vermiyor.
                }
                catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or JsonException) { Gunluk.Yaz($"Spotify sırası: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}"); }
            _siradakiler = liste;
        }
        finally { _siraOkunuyor = false; }
        if (_siraAcik) SirayiYaz();
        MuzikYaz(); Yenile();
    }

    void SiraSatiriYaz(bool aramada)
    {
        SiraDugme.Visibility = aramada || _medya.Parca is null || _siradakiler.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_siradakiler.Count > 0) SiraYazisi.Text = $"Sırada: {_siradakiler[0].Sarki.Baslik}";
    }

    void SiraTikla(object s, RoutedEventArgs e) { _siraAcik = true; SirayiYaz(); MuzikYaz(); Yenile(); SirayiYenile(); }

    void SirayiKapat() { if (!_siraAcik) return; _siraAcik = false; Sonuclar.Children.Clear(); }

    void SirayiYaz()
    {
        Sonuclar.Children.Clear();
        AramaNotu.Text = "";
        var baslik = new Grid { Height = 34, Margin = new(12, 0, 8, 0) };
        baslik.Children.Add(new TextBlock { Text = _siradakiler.Count == 0 ? "Sırada şarkı yok" : "Sırada", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var kapat = new Button { Content = "Geri", Style = (Style)Resources["Hap"], Height = 26, Margin = new(0), HorizontalAlignment = HorizontalAlignment.Right };
        kapat.Click += (_, _) => { SirayiKapat(); MuzikYaz(); Yenile(); };
        baslik.Children.Add(kapat);
        Sonuclar.Children.Add(baslik);
        foreach (var x in _siradakiler.Take(SarkiSirasi.EnFazlaGoster))
        {
            var satir = SarkiSatiri(x.Sarki, x.Cal is null ? null : async () => { SirayiKapat(); MuzikYaz(); Yenile(); await x.Cal(); await SirayiOkuAsync(); });
            if (x.Sil is not null) satir.Children.Add(SatirDugmesi("\uE711", $"Sıradan çıkar: {x.Sarki.Baslik}", async d => { d.IsEnabled = false; await x.Sil(); await SirayiOkuAsync(); }));
            Sonuclar.Children.Add(satir);
        }
    }

    static Button SatirDugmesi(string simge, string ad, Func<Button, Task> is_)
    {
        var d = new Button { Content = new Simge { Text = simge, FontSize = 13 }, Width = 34, Height = 34, Tag = "12", HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 0, 6, 0), ToolTip = ad };
        System.Windows.Automation.AutomationProperties.SetName(d, ad);
        d.Click += (_, _) => _ = is_(d);
        return d;
    }
}
