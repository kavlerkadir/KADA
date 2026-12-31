using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kada.Core;

namespace Kada.Services;

public enum SpotifyHata { Baglanti, Giris, Premium, CihazYok, Diger }
public sealed class SpotifyHatasi(SpotifyHata tur, string aciklama) : Exception(aciklama)
{
    public SpotifyHata Tur => tur;
    public string Yazi => tur switch
    {
        SpotifyHata.Giris => "Spotify bağlantısı sona ermiş. KADA ayarlarından yeniden bağlan.",
        SpotifyHata.Premium => "Spotify buna yalnızca Premium hesapta izin veriyor.",
        SpotifyHata.CihazYok => "Bu bilgisayarda açık Spotify bulunamadı.",
        SpotifyHata.Baglanti => "Spotify'a ulaşılamadı. İnternetini kontrol et.",
        _ => "Spotify isteği kabul etmedi."
    };
}

public sealed record SpotifyCihazi(string Kimlik, string Ad, string Tur, bool Kisitli);

public static class SpotifyCevap
{
    public static bool KimlikGecerli(string? k) => k is { Length: 22 } && k.All(char.IsAsciiLetterOrDigit);
    /// <summary>Spotify'ın geliştirici sayfasındaki "Client ID".</summary>
    public static bool UygulamaKimligi(string? k) => k is { Length: 32 } && k.All(char.IsAsciiHexDigit);

    public static bool AlbumGecerli(string? a) => a is not null && a.StartsWith("spotify:album:", StringComparison.Ordinal) && KimlikGecerli(a[14..]);

    public static List<SarkiSonucu> Sarkilar(string json)
    {
        using var b = JsonDocument.Parse(json);
        return b.RootElement.TryGetProperty("tracks", out var t) ? Coz(MuzikArama.Dizi(t, "items"), 4) : [];
    }

    /// <summary>Çalan şarkıdan sonra gelecekler. Podcast bölümleri atlanır.</summary>
    public static List<SarkiSonucu> Sira(string json)
    {
        using var b = JsonDocument.Parse(json);
        return Coz(MuzikArama.Dizi(b.RootElement, "queue"), SarkiSirasi.EnFazlaGoster);
    }

    static List<SarkiSonucu> Coz(IEnumerable<JsonElement> sarkilar, int enFazla) =>
        [.. sarkilar.Select(x =>
        {
            var album = x.TryGetProperty("album", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
            var kapak = album.ValueKind == JsonValueKind.Object ? MuzikArama.Dizi(album, "images").Select(k => MuzikArama.Yazi(k, "url")).LastOrDefault() : null; // En küçüğü sondadır.
            return new SarkiSonucu(MuzikArama.Yazi(x, "id"), MuzikArama.Yazi(x, "name"),
                MuzikArama.Birlestir(string.Join(", ", MuzikArama.Dizi(x, "artists").Select(s => MuzikArama.Yazi(s, "name"))), album.ValueKind == JsonValueKind.Object ? MuzikArama.Yazi(album, "name") : null, MuzikArama.Sure(x, "duration_ms", 1000)), MuzikArama.Https(kapak ?? ""), album.ValueKind == JsonValueKind.Object && MuzikArama.Yazi(album, "uri") is var u && AlbumGecerli(u) ? u : null);
        }).Where(s => s.Baslik.Length > 0 && KimlikGecerli(s.Kimlik)).Take(enFazla)];

    public static List<SpotifyCihazi> Cihazlar(string json)
    {
        using var b = JsonDocument.Parse(json);
        return [.. MuzikArama.Dizi(b.RootElement, "devices").Select(x => new SpotifyCihazi(MuzikArama.Yazi(x, "id"), MuzikArama.Yazi(x, "name"), MuzikArama.Yazi(x, "type"), x.TryGetProperty("is_restricted", out var k) && k.ValueKind == JsonValueKind.True)).Where(c => c.Kimlik.Length > 0)];
    }

    /// <summary>Şarkı yalnızca bu bilgisayarda başlatılır; aynı hesabın telefonu ya da başka bilgisayarı seçilmez.</summary>
    public static SpotifyCihazi? BuBilgisayar(IEnumerable<SpotifyCihazi> hepsi, string makine)
    {
        var pc = hepsi.Where(c => !c.Kisitli && c.Tur.Equals("Computer", StringComparison.OrdinalIgnoreCase)).ToList();
        return pc.FirstOrDefault(c => c.Ad.Equals(makine, StringComparison.OrdinalIgnoreCase)) ?? (pc.Count == 1 ? pc[0] : null);
    }
}

/// <summary>
/// Kullanıcının kendi Spotify uygulamasıyla (Client ID) arama ve çalma. Şifre ve gizli anahtar istenmez:
/// giriş tarayıcıda, Spotify'ın sayfasında yapılır (PKCE).
/// </summary>
public sealed class SpotifyServisi(Func<string?> uygulama, Func<string?> jetonOku, Action<string?> jetonYaz, Action<string> tarayicidaAc)
{
    public const int Kapi = 43217;
    public static readonly string Donus = $"http://127.0.0.1:{Kapi}/callback";
    public const string UygulamaSayfasi = "https://developer.spotify.com/dashboard";
    const string Izinler = "user-read-playback-state user-modify-playback-state";
    public static string HesapKok = "https://accounts.spotify.com", ApiKok = "https://api.spotify.com/v1";

    string? _erisim;
    DateTime _bitis;

    public bool Bagli => SpotifyCevap.UygulamaKimligi(uygulama()) && !string.IsNullOrEmpty(jetonOku());
    public void Cik() { jetonYaz(null); _erisim = null; }

    public static string GirisAdresi(string kimlik, string dogrulayici, string durum) =>
        $"{HesapKok}/authorize?client_id={kimlik}&response_type=code&redirect_uri={Uri.EscapeDataString(Donus)}&scope={Uri.EscapeDataString(Izinler)}&state={durum}&code_challenge_method=S256&code_challenge={Url64(SHA256.HashData(Encoding.ASCII.GetBytes(dogrulayici)))}";

    static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Tarayıcıda Spotify'ın giriş sayfasını açar ve dönüşünü bekler. Kullanıcı izin vermezse false.</summary>
    public async Task<bool> BaglanAsync(CancellationToken iptal)
    {
        var kimlik = uygulama();
        if (!SpotifyCevap.UygulamaKimligi(kimlik)) throw new SpotifyHatasi(SpotifyHata.Diger, "Client ID yok");
        var (dogrulayici, durum) = (Url64(RandomNumberGenerator.GetBytes(48)), Url64(RandomNumberGenerator.GetBytes(16)));
        using var dinleyen = new TcpListener(IPAddress.Loopback, Kapi);
        try { dinleyen.Start(); }
        catch (SocketException e) { throw new SpotifyHatasi(SpotifyHata.Diger, $"{Kapi} kapısı dolu: {e.SocketErrorCode}"); }
        tarayicidaAc(GirisAdresi(kimlik!, dogrulayici, durum));
        if (await DonusBekleAsync(dinleyen, durum, iptal) is not { } kod) return false;
        await JetonAlAsync(new() { ["grant_type"] = "authorization_code", ["code"] = kod, ["redirect_uri"] = Donus, ["client_id"] = kimlik!, ["code_verifier"] = dogrulayici }, iptal);
        return Bagli;
    }

    static async Task<string?> DonusBekleAsync(TcpListener d, string durum, CancellationToken iptal)
    {
        while (true)
        {
            using var c = await d.AcceptTcpClientAsync(iptal);
            using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal);
            sure.CancelAfter(TimeSpan.FromSeconds(5)); // Tarayıcı boş bağlantı da açabilir.
            try
            {
                var akis = c.GetStream();
                using var o = new StreamReader(akis, Encoding.ASCII, false, 4096, true);
                var yol = (await o.ReadLineAsync(sure.Token))?.Split(' ') is [_, var y, ..] ? y : "";
                while (await o.ReadLineAsync(sure.Token) is { Length: > 0 }) { }
                var s = Sorgu(yol);
                // Başka bir sayfanın gönderdiği istek kabul edilmez.
                var bizim = yol.StartsWith("/callback?", StringComparison.Ordinal) && s.GetValueOrDefault("state") == durum;
                var kod = s.GetValueOrDefault("code");
                var yazi = !bizim ? "Bu adres yalnızca Spotify girişi için." : kod is null ? "Spotify bağlanmadı. Bu sayfayı kapatabilirsin." : "Giriş tamam. Bu sayfayı kapatıp KADA'ya dönebilirsin.";
                var govde = Encoding.UTF8.GetBytes($"<!doctype html><meta charset=utf-8><title>KADA</title><body style=\"font:18px sans-serif;margin:15vh auto;max-width:28em;text-align:center\">{yazi}");
                await akis.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(bizim ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {govde.Length}\r\nConnection: close\r\n\r\n"), sure.Token);
                await akis.WriteAsync(govde, sure.Token);
                if (bizim) return kod;
            }
            catch (Exception e) when (e is IOException or OperationCanceledException && !iptal.IsCancellationRequested) { }
        }
    }

    static Dictionary<string, string> Sorgu(string yol)
    {
        var s = new Dictionary<string, string>();
        var i = yol.IndexOf('?');
        if (i >= 0) foreach (var p in yol[(i + 1)..].Split('&')) if (p.Split('=', 2) is [var a, var b]) s[a] = Uri.UnescapeDataString(b.Replace('+', ' '));
        return s;
    }

    async Task JetonAlAsync(Dictionary<string, string> alanlar, CancellationToken iptal)
    {
        try
        {
            using var y = await SarkiArama.Ag.PostAsync(HesapKok + "/api/token", new FormUrlEncodedContent(alanlar), iptal);
            if (y.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) { Cik(); throw new SpotifyHatasi(SpotifyHata.Giris, $"jeton {(int)y.StatusCode}"); }
            if (!y.IsSuccessStatusCode) throw new SpotifyHatasi(SpotifyHata.Diger, $"jeton {(int)y.StatusCode}");
            using var b = JsonDocument.Parse(await y.Content.ReadAsStringAsync(iptal));
            _erisim = MuzikArama.Yazi(b.RootElement, "access_token");
            _bitis = DateTime.UtcNow.AddSeconds((b.RootElement.TryGetProperty("expires_in", out var s) && s.TryGetInt32(out var n) ? n : 3600) - 60);
            // Spotify yenileme jetonunu değiştirebilir; vermezse eskisi geçerlidir.
            if (MuzikArama.Yazi(b.RootElement, "refresh_token") is { Length: > 0 } yeni) jetonYaz(yeni);
        }
        catch (HttpRequestException e) { throw new SpotifyHatasi(SpotifyHata.Baglanti, e.HttpRequestError.ToString()); }
    }

    async Task<string> IsteAsync(HttpMethod yontem, string yol, string? govde, CancellationToken iptal)
    {
        for (var deneme = 0; ; deneme++)
        {
            if (_erisim is null || DateTime.UtcNow >= _bitis)
            {
                if (!Bagli) throw new SpotifyHatasi(SpotifyHata.Giris, "bağlı değil");
                await JetonAlAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = jetonOku()!, ["client_id"] = uygulama()! }, iptal);
            }
            try
            {
                using var i = new HttpRequestMessage(yontem, ApiKok + yol) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", _erisim) } };
                if (govde is not null) i.Content = new StringContent(govde, Encoding.UTF8, "application/json");
                using var y = await SarkiArama.Ag.SendAsync(i, iptal);
                if (y.IsSuccessStatusCode) return await y.Content.ReadAsStringAsync(iptal);
                if (y.StatusCode == HttpStatusCode.Unauthorized && deneme == 0) { _erisim = null; continue; }
                throw new SpotifyHatasi(y.StatusCode switch { HttpStatusCode.Unauthorized => SpotifyHata.Giris, HttpStatusCode.Forbidden => SpotifyHata.Premium, HttpStatusCode.NotFound => SpotifyHata.CihazYok, _ => SpotifyHata.Diger }, $"{yol.Split('?')[0]} {(int)y.StatusCode}");
            }
            catch (HttpRequestException e) { throw new SpotifyHatasi(SpotifyHata.Baglanti, e.HttpRequestError.ToString()); }
        }
    }

    public async Task<List<SarkiSonucu>> AraAsync(string sorgu, CancellationToken iptal) =>
        SpotifyCevap.Sarkilar(await IsteAsync(HttpMethod.Get, $"/search?type=track&limit=4&q={Uri.EscapeDataString(sorgu)}", null, iptal));

    /// <summary>Şarkıyı bu bilgisayardaki Spotify'da başlatır. Tek başına başlatılan şarkıdan sonra Spotify durur; bu yüzden albümünün içinden başlatılır.</summary>
    public async Task CalAsync(SarkiSonucu sarki, Action spotifyAc, CancellationToken iptal, int bekleme = 1000)
    {
        if (!SpotifyCevap.KimlikGecerli(sarki.Kimlik)) throw new SpotifyHatasi(SpotifyHata.Diger, "şarkı kimliği");
        var c = await CihazAsync(spotifyAc, iptal, bekleme);
        var uri = "spotify:track:" + sarki.Kimlik;
        var govde = SpotifyCevap.AlbumGecerli(sarki.Baglam) ? JsonSerializer.Serialize(new { context_uri = sarki.Baglam, offset = new { uri } }) : JsonSerializer.Serialize(new { uris = new[] { uri } });
        await IsteAsync(HttpMethod.Put, "/me/player/play?device_id=" + Uri.EscapeDataString(c.Kimlik), govde, iptal);
    }

    /// <summary>Şarkıyı Spotify'ın kendi sırasına ekler.</summary>
    public async Task SirayaEkleAsync(string sarki, CancellationToken iptal)
    {
        if (!SpotifyCevap.KimlikGecerli(sarki)) throw new SpotifyHatasi(SpotifyHata.Diger, "şarkı kimliği");
        await IsteAsync(HttpMethod.Post, "/me/player/queue?uri=" + Uri.EscapeDataString("spotify:track:" + sarki), null, iptal);
    }

    public async Task<List<SarkiSonucu>> SiraAsync(CancellationToken iptal) => SpotifyCevap.Sira(await IsteAsync(HttpMethod.Get, "/me/player/queue", null, iptal) is { Length: > 0 } j ? j : "{}");

    /// <summary>Spotify kapalıysa açtırır ve hazır olmasını bekler.</summary>
    async Task<SpotifyCihazi> CihazAsync(Action spotifyAc, CancellationToken iptal, int bekleme)
    {
        for (var i = 0; ; i++)
        {
            if (SpotifyCevap.BuBilgisayar(SpotifyCevap.Cihazlar(await IsteAsync(HttpMethod.Get, "/me/player/devices", null, iptal)), Environment.MachineName) is { } c) return c;
            if (i == 0) spotifyAc();
            if (i == 10) throw new SpotifyHatasi(SpotifyHata.CihazYok, "cihaz yok");
            await Task.Delay(bekleme, iptal);
        }
    }
}
