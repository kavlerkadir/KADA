using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Kada.Core;
using Kada.Linux;
using Kada.Services;

namespace Kada.Arayuz;

/// <summary>
/// Şarkı sırası. Bağlı Spotify kendi sırasını tutar. YouTube Music, Deezer ve Apple Music'te sırayı KADA tutar, şarkı bitince sonrakini açar.
/// </summary>
public sealed partial class AdaPenceresi
{
    sealed record SiraSatir(SarkiSonucu Sarki, Func<Task> Cal, Action? Sil);

    readonly SarkiSirasi _bekleyenler = new();
    readonly DispatcherTimer _siraTik = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly TextBlock _siraYazisi = Kur.Yazi();
    List<SiraSatir> _siradakiler = [];
    MuzikUygulamasi? _siraUygulamasi;
    bool _siraAcik, _siraBekliyor, _siraOkunuyor;
    string? _siraParcasi;

    string? ParcaKimligi => _u.Medya.Durum is { } d ? d.Baslik + "\n" + d.Sanatci : null;

    /// <summary>Çalan bir şey yoksa eklenen şarkı doğrudan başlar.</summary>
    async Task<bool> SirayaEkleAsync(SarkiSonucu s)
    {
        if (_u.Muzik is not { } m) return false;
        if (_u.Medya.Durum is null && _bekleyenler.Bos) { await SarkiAcAsync(m, s); return true; }
        if (m.Kimlik == MuzikUygulamasi.Spotify)
            try
            {
                using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await _u.Spotify.SirayaEkleAsync(s.Kimlik, sure.Token);
            }
            catch (SpotifyHatasi e) when (e.Tur == SpotifyHata.CihazYok) { await SarkiAcAsync(m, s); return true; } // Spotify'da çalan yok.
            catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or System.Text.Json.JsonException)
            {
                Gunluk.Yaz($"Spotify sırası: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}");
                Bildir('\uE783', e is SpotifyHatasi h ? h.Yazi : "Spotify yanıt vermedi", saniye: 5);
                return false;
            }
        else
        {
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
        if (_bekleyenler.Bos) { _siraTik.Stop(); _siraBekliyor = false; _ = SirayiOkuAsync(); return; }
        var d = _u.Medya.Durum;
        if (_bekleyenler.Bitti(ParcaKimligi, d?.Caliyor ?? false, d?.SimdikiKonum ?? default, d?.Sure ?? default)) _siraBekliyor = true;
        // Tarayıcı açmak oyunun önüne geçerdi; oyundan çıkınca açılır.
        if (_siraBekliyor && !_tamEkran) _ = KadaSirasindanCalAsync(_bekleyenler.Sonraki());
    }

    async Task KadaSirasindanCalAsync(SarkiSonucu? s)
    {
        _siraBekliyor = false;
        if (s is null || _u.Muzik is not { } m) return;
        await SarkiAcAsync(m, s);
        await SirayiOkuAsync();
    }

    Task SiradakineGecAsync() => _bekleyenler.Bos ? _u.Medya.SonrakiAsync() : KadaSirasindanCalAsync(_bekleyenler.Sonraki());

    async Task SirayiOkuAsync()
    {
        if (_siraOkunuyor || _u.Muzik is not { } m) return;
        _siraOkunuyor = true;
        try
        {
            _siraParcasi = ParcaKimligi;
            List<SiraSatir> liste = [.. _bekleyenler.Liste.Select(s => new SiraSatir(s, () => KadaSirasindanCalAsync(_bekleyenler.Atla(s)), () => _bekleyenler.Sil(s)))];
            if (m.Kimlik == MuzikUygulamasi.Spotify && _u.Spotify.Bagli && _u.Medya.Durum is not null)
                try
                {
                    using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    liste.AddRange((await _u.Spotify.SiraAsync(sure.Token)).Select(s => new SiraSatir(s, () => SarkiAcAsync(m, s), null))); // Spotify sıradan silmeye izin vermiyor.
                }
                catch (Exception e) when (e is SpotifyHatasi or OperationCanceledException or System.Text.Json.JsonException) { Gunluk.Yaz($"Spotify sırası: {(e is SpotifyHatasi ? e.Message : e.GetType().Name)}"); }
            _siradakiler = liste;
        }
        finally { _siraOkunuyor = false; }
        if (_siraAcik) SirayiYaz(); else MuzikYaz();
    }

    void SirayiYaz()
    {
        _sonuclar.Children.Clear();
        _sonuclar.Children.Add(new Grid { Height = 34, Children = { Kur.Yazi(_siradakiler.Count == 0 ? "Sırada şarkı yok" : "Sırada", kalin: true).Yer(HorizontalAlignment.Left, kenar: new(6, 0, 0, 0)), Kur.Hap("Geri", () => { _siraAcik = false; _sonuclar.Children.Clear(); AramaNotu(""); }).Yer(HorizontalAlignment.Right) } });
        foreach (var x in _siradakiler.Take(SarkiSirasi.EnFazlaGoster))
            _sonuclar.Children.Add(SarkiSatiri(x.Sarki, () => { _siraAcik = false; _sonuclar.Children.Clear(); AramaNotu(""); _ = x.Cal(); },
                x.Sil is null ? null : ('\uE711', $"Sıradan çıkar: {x.Sarki.Baslik}", async d => { d.IsEnabled = false; x.Sil(); await SirayiOkuAsync(); })));
        AramaNotu("");
    }
}
