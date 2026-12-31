using System.Net;
using System.Text;
using Kada.Core;
using Kada.Services;
using Xunit;

public class KisayolTests
{
    [Theory]
    [InlineData("Alt+V", 1u, 0x56u, "v", 8u)]
    [InlineData("Ctrl+Alt+Home", 3u, 0x24u, "Home", 12u)]
    [InlineData("Ctrl+Shift+F9", 6u, 0x78u, "F9", 5u)]
    [InlineData("Alt+Shift+Home", 5u, 0x24u, "Home", 9u)]
    [InlineData("Ctrl+Alt+M", 3u, 0x4Du, "m", 12u)]
    [InlineData("Ctrl+Shift+F10", 6u, 0x79u, "F10", 5u)]
    [InlineData("Num Artı", 0u, 0x6Bu, "KP_Add", 0u)]
    [InlineData("Alt+PageDown", 1u, 0x22u, "Next", 8u)]
    public void Tuslar_iki_sistemde_dogru(string yazi, uint mod, uint vk, string x11, uint xmod)
    {
        var k = Kisayol.Coz(yazi)!;
        Assert.Equal((yazi, mod, vk, x11, xmod), (k.ToString(), k.WindowsMod, k.Vk, k.X11Tus, k.X11Mod));
    }

    [Theory] [InlineData("Kapalı")] [InlineData("")] [InlineData(null)] [InlineData("Ctrl+")] [InlineData("Meta+A")] [InlineData("Ctrl")]
    public void Gecersiz_kisayol_bos_doner(string? s) => Assert.Null(Kisayol.Coz(s));

    [Fact]
    public void Hazir_kisayollarin_hepsi_cozulur() => Assert.All(Ayarlar.Kisayollar.Concat(Ayarlar.MikrofonKisayollari).Where(k => k != Kisayol.Kapali), k => Assert.NotNull(Kisayol.Coz(k)));

    [Theory]
    [InlineData("A", false)] [InlineData("Shift+A", false)] [InlineData("Ctrl+C", false)] [InlineData("Ctrl+Alt+Q", false)] [InlineData("Alt+F4", false)] [InlineData("Home", false)] [InlineData("Shift+Home", false)]
    [InlineData("F9", true)] [InlineData("Num 5", true)] [InlineData("Ctrl+Alt+K", true)] [InlineData("Alt+V", true)] [InlineData("Ctrl+Yukarı", true)] [InlineData("Ctrl+Shift+C", true)]
    public void Yaziyi_bozan_tuslar_kabul_edilmez(string s, bool olur) => Assert.Equal(olur, Kisayol.Coz(s)!.Engel() is null);

    [Theory] [InlineData("Prior", "PageUp")] [InlineData("PageUp", "PageUp")] [InlineData("NumPad7", "Num 7")] [InlineData("D3", "3")] [InlineData("LeftCtrl", null)] [InlineData("Oem3", null)]
    public void Basilan_tusun_adi(string e, string? ad) => Assert.Equal(ad, Kisayol.TusAdi(e));

    [Fact]
    public void Ayni_tus_tek_ise_atanir()
    {
        var a = new Ayarlar();
        a.SarkiTusuAta(SarkiIsi.Kis, "F7"); a.SarkiTusuAta(SarkiIsi.Ac, "F7");
        Assert.Equal(new Dictionary<string, string> { ["Ac"] = "F7" }, a.SarkiTuslari);
        a.SarkiTusuAta(SarkiIsi.Ac, null);
        Assert.Empty(a.SarkiTuslari);
    }

    [Fact]
    public void Bozuk_sarki_ayarlari_duzelir()
    {
        var a = new Ayarlar { SarkiTuslari = new() { ["Kis"] = "F7", ["Yok"] = "F8", ["Ac"] = "çöp" }, SarkiSeviyeleri = [500], SarkiAdimi = 37, YtHesap = true }.Duzelt();
        Assert.Equal(["Kis"], a.SarkiTuslari.Keys);
        Assert.Equal([20, 50, 100], a.SarkiSeviyeleri);
        Assert.Equal((10, "YouTubeMusic"), (a.SarkiAdimi, a.MuzikUygulamasi));
        Assert.Null(new Ayarlar().Duzelt().MuzikUygulamasi);
    }
}

public class SarkiSesiTests
{
    [Fact]
    public void Kisma_acma_ve_seviye()
    {
        int[] s = [20, 60, 100];
        Assert.Equal(0.4, SarkiKisayollari.YeniSes(SarkiIsi.Kis, 0.5, 10, s));
        Assert.Equal(0, SarkiKisayollari.YeniSes(SarkiIsi.Kis, 0.04, 10, s));
        Assert.Equal(1, SarkiKisayollari.YeniSes(SarkiIsi.Ac, 0.95, 10, s));
        Assert.Equal(0.6, SarkiKisayollari.YeniSes(SarkiIsi.Seviye2, 0.1, 10, s));
        Assert.Null(SarkiKisayollari.YeniSes(SarkiIsi.Durdur, 0.1, 10, s));
    }

    // 1 explorer, 10 chrome, 11 chrome (ses), 12 chrome'dan başlatılan oyun, 20 Kada, 21-22 KADA'nın oynatıcısı, 30 başka uygulama ve gömülü tarayıcısı
    static readonly Dictionary<int, (int Ust, string Ad)> Surecler = new()
    {
        [1] = (0, "explorer"), [10] = (1, "chrome"), [11] = (10, "chrome"), [12] = (10, "cs2"), [20] = (1, "Kada"), [21] = (20, "msedgewebview2"), [22] = (21, "msedgewebview2"),
        [30] = (1, "Sohbet"), [31] = (30, "msedgewebview2"), [32] = (31, "msedgewebview2"), [40] = (1, "Spotify"), [50] = (1, "firefox"), [60] = (1, "msedge"),
    };
    static SesSureci? Bul(int n) => Surecler.TryGetValue(n, out var s) ? new(n, s.Ad) : null;
    static int[] Eslesen(string kaynak) => [.. Surecler.Keys.Where(n => SesEslesme.Windows(kaynak, Bul(n)!, x => Bul(Surecler[x].Ust), Bul(20)!)).Order()];

    [Theory]
    [InlineData("Spotify.exe", new[] { 40 })]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", new[] { 40 })]
    [InlineData("Chrome", new[] { 10, 11 })]
    [InlineData("308046B0AF4A39CB", new[] { 50 })]
    [InlineData("MSEdge", new[] { 60 })]
    [InlineData("Kada.exe", new[] { 20, 21, 22 })]
    [InlineData("msedgewebview2.exe", new[] { 21, 22 })]
    [InlineData("BilinmeyenOynatici", new int[0])]
    public void Yalniz_sarkiyi_calan_eslesir(string kaynak, int[] beklenen) => Assert.Equal(beklenen, Eslesen(kaynak));

    [Theory] [InlineData("Spotify.exe")] [InlineData("Chrome")] [InlineData("Kada.exe")] [InlineData("MSEdge")] [InlineData("")]
    public void Oyun_hicbir_zaman_eslesmez(string kaynak) => Assert.DoesNotContain(12, Eslesen(kaynak));

    [Fact]
    public void Magaza_uygulamasi_paketinden_bulunur()
    {
        var s = new SesSureci(5, "AMPLibraryAgent", "AppleInc.AppleMusicWin_nzyj5cx40ttqa!Agent");
        Assert.True(SesEslesme.Windows("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", s, _ => null, new(1, "Kada")));
        Assert.False(SesEslesme.Windows("Baska.Uygulama_abc!App", s, _ => null, new(1, "Kada")));
    }

    [Fact]
    public void Linuxta_yalniz_oynaticinin_sesi()
    {
        LinuxSes S(int surec, string program, string ad) => new(1, surec, program, ad, 100, false, false);
        var sahip = new SesSureci(100, "chrome");
        bool E(LinuxSes s) => SesEslesme.Linux("chromium.instance100", "Chrome", sahip, s, n => n is 101 or 102);
        Assert.True(E(S(100, "chrome", "x"))); Assert.True(E(S(101, "chrome", "Google Chrome")));
        Assert.False(E(S(102, "cs2", "cs2"))); Assert.False(E(S(500, "spotify", "Spotify")));
        Assert.True(SesEslesme.Linux("spotify", "Spotify", null, S(3, "spotify", "Spotify"), _ => false)); // Flatpak
        Assert.False(SesEslesme.Linux("vlc", null, null, new(1, null, null, null, 100, false, false), _ => false));
    }
}

public class MuzikAramaTests
{
    [Fact]
    public void Apple_yaniti()
    {
        var l = MuzikArama.AppleCoz("""{"resultCount":3,"results":[{"trackName":"Şarkı","artistName":"Sanatçı","collectionName":"Albüm","trackTimeMillis":214000,"artworkUrl60":"https://a/b.jpg","trackViewUrl":"https://music.apple.com/tr/album/x/1?i=2&uo=4"},{"trackName":"Kötü","trackViewUrl":"file:///c:/x.exe"},{"trackName":"Kötü2","trackViewUrl":"https://music.apple.com.kotu.com/"}]}""");
        var s = Assert.Single(l);
        Assert.Equal(("Şarkı", "Sanatçı • Albüm • 3:34", (string?)null), (s.Baslik, s.Ayrinti, s.Kapak));
        Assert.Equal((null, "https://music.apple.com/tr/album/x/1?i=2&uo=4"), MuzikBilgisi.Al(MuzikUygulamasi.AppleMusic).SarkiSayfasi(s.Kimlik));
    }

    [Fact]
    public void Deezer_yaniti()
    {
        var s = Assert.Single(MuzikArama.DeezerCoz("""{"data":[{"id":3135556,"title":"A","duration":224,"artist":{"name":"B"},"album":{"title":"C","cover_small":"https://k/1.jpg"}},{"id":"x"}]}"""));
        Assert.Equal(new SarkiSonucu("3135556", "A", "B • C • 3:44", "https://k/1.jpg"), s);
        Assert.Equal("https://www.deezer.com/track/3135556", MuzikBilgisi.Al(MuzikUygulamasi.Deezer).SarkiSayfasi(s.Kimlik)!.Value.Web);
        Assert.Null(MuzikBilgisi.Al(MuzikUygulamasi.Deezer).SarkiSayfasi("1/../../x"));
        Assert.Throws<HttpRequestException>(() => MuzikArama.DeezerCoz("""{"error":{"code":4}}"""));
    }

    [Fact]
    public void Arama_sayfasinda_yazi_kacislidir() => Assert.Equal("spotify:search:a%20%26%20%C5%9F", MuzikBilgisi.Al(MuzikUygulamasi.Spotify).AramaSayfasi("a & ş").Uygulama);

    [Fact]
    public void Bilgiler_sirali() => Assert.All(MuzikBilgisi.Hepsi, b => Assert.Same(b, MuzikBilgisi.Al(b.Kimlik)));
}

[Collection("ag")]
public class SpotifyTests : IDisposable
{
    const string Kimlik = "0123456789abcdef0123456789abcdef", Sarki = "4uLU6hMCjMI75M1A2tKUQC";
    readonly HttpListener _d = new();
    readonly List<string> _istekler = [];
    Func<string, string, (int, string)> _yanit = (_, _) => (404, "{}");
    string? _jeton = "eski"; string _acilan = "";

    public SpotifyTests()
    {
        var k = BosKapi.Al();
        _d.Prefixes.Add($"http://127.0.0.1:{k}/"); _d.Start();
        (SpotifyServisi.HesapKok, SpotifyServisi.ApiKok) = ($"http://127.0.0.1:{k}", $"http://127.0.0.1:{k}/v1");
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext c; try { c = await _d.GetContextAsync(); } catch { return; }
                var g = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
                var y = $"{c.Request.HttpMethod} {c.Request.RawUrl}";
                lock (_istekler) _istekler.Add($"{y} {g} {c.Request.Headers["Authorization"]}");
                var (kod, govde) = _yanit(y, g);
                c.Response.StatusCode = kod; await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(govde)); c.Response.Close();
            }
        });
    }
    public void Dispose() => _d.Close();
    SpotifyServisi Servis() => new(() => Kimlik, () => _jeton, j => _jeton = j, a => _acilan = a);
    static readonly (int, string) Jeton = (200, """{"access_token":"ER","expires_in":3600,"refresh_token":"yeni"}""");

    [Fact]
    public async Task Giris_tarayicidan_doner()
    {
        _jeton = null; _yanit = (_, _) => Jeton;
        var s = Servis();
        using var iptal = new CancellationTokenSource(10000);
        var is_ = s.BaglanAsync(iptal.Token);
        while (_acilan.Length == 0) await Task.Delay(10);
        Assert.Contains("code_challenge_method=S256", _acilan);
        Assert.Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A43217%2Fcallback", _acilan);
        var durum = _acilan.Split("state=")[1].Split('&')[0];
        using var h = new HttpClient();
        Assert.Equal(HttpStatusCode.NotFound, (await h.GetAsync("http://127.0.0.1:43217/callback?code=SAHTE&state=yanlis")).StatusCode);
        Assert.Contains("Giriş tamam", await h.GetStringAsync($"http://127.0.0.1:43217/callback?code=KOD&state={durum}"));
        Assert.True(await is_);
        Assert.Equal("yeni", _jeton);
        var g = Assert.Single(_istekler);
        Assert.Contains("code=KOD", g); Assert.Contains("code_verifier=", g); Assert.DoesNotContain("secret", g);
    }

    [Fact]
    public async Task Izin_verilmezse_baglanmaz()
    {
        _jeton = null;
        var is_ = Servis().BaglanAsync(new CancellationTokenSource(10000).Token);
        while (_acilan.Length == 0) await Task.Delay(10);
        using var h = new HttpClient();
        await h.GetAsync($"http://127.0.0.1:43217/callback?error=access_denied&state={_acilan.Split("state=")[1].Split('&')[0]}");
        Assert.False(await is_); Assert.Null(_jeton);
    }

    [Fact]
    public async Task Arama_ve_bu_bilgisayarda_calma()
    {
        var cihaz = 0;
        _yanit = (y, _) => y.StartsWith("POST /api/token") ? Jeton
            : y.StartsWith("GET /v1/search") ? (200, "{\"tracks\":{\"items\":[{\"id\":\"" + Sarki + "\",\"name\":\"Ad\",\"duration_ms\":61000,\"artists\":[{\"name\":\"S1\"},{\"name\":\"S2\"}],\"album\":{\"name\":\"Al\",\"images\":[{\"url\":\"https://b\"},{\"url\":\"https://k\"}]}},null]}}")
            : y.StartsWith("GET /v1/me/player/devices") ? (200, cihaz++ == 0 ? """{"devices":[{"id":"tel","name":"Telefon","type":"Smartphone","is_active":true,"is_restricted":false}]}""" : """{"devices":[{"id":"tel","name":"Telefon","type":"Smartphone"},{"id":"pc","name":"PC","type":"Computer"}]}""")
            : y == "PUT /v1/me/player/play?device_id=pc" ? (204, "") : (500, "");
        var s = Servis();
        Assert.Equal(new SarkiSonucu(Sarki, "Ad", "S1, S2 • Al • 1:01", "https://k"), Assert.Single(await s.AraAsync("a b", default)));
        var acildi = 0;
        await s.CalAsync(new(Sarki, "Ad", "", null), () => acildi++, default, 10);
        Assert.Equal(1, acildi);
        Assert.Contains("spotify:track:" + Sarki, _istekler[^1]); Assert.Contains("Bearer ER", _istekler[^1]);
        Assert.Single(_istekler, i => i.StartsWith("POST /api/token"));
    }

    [Theory] [InlineData(403, SpotifyHata.Premium)] [InlineData(429, SpotifyHata.Diger)] [InlineData(401, SpotifyHata.Giris)]
    public async Task Hatalar_ayrilir(int kod, SpotifyHata tur)
    {
        _yanit = (y, _) => y.StartsWith("POST") ? Jeton : (kod, "{}");
        Assert.Equal(tur, (await Assert.ThrowsAsync<SpotifyHatasi>(() => Servis().AraAsync("x", default))).Tur);
    }

    [Fact]
    public async Task Suresi_biten_giris_silinir()
    {
        _yanit = (_, _) => (400, """{"error":"invalid_grant"}""");
        Assert.Equal(SpotifyHata.Giris, (await Assert.ThrowsAsync<SpotifyHatasi>(() => Servis().AraAsync("x", default))).Tur);
        Assert.Null(_jeton);
    }

    [Fact]
    public void Birden_cok_bilgisayarda_ada_bakilir()
    {
        SpotifyCihazi C(string a) => new(a, a, "Computer", false);
        Assert.Equal("EV", SpotifyCevap.BuBilgisayar([C("IS"), C("EV")], "ev")!.Ad);
        Assert.Null(SpotifyCevap.BuBilgisayar([C("IS"), C("EV")], "BASKA"));
    }
}

public class AsusTests
{
    [Fact]
    public void Paketler()
    {
        Assert.Equal("44455653" + "08000000" + "75001200" + "01000000", Convert.ToHexString(AsusPaketi.ModYaz(GucModu.Performans)));
        Assert.Equal("44535453" + "08000000" + "21000500" + "00000000", Convert.ToHexString(AsusPaketi.Oku(AsusPaketi.KlavyeIsigi)));
        Assert.Equal("83000000", Convert.ToHexString(AsusPaketi.IsikYaz(3))[24..]);
        Assert.Throws<ArgumentOutOfRangeException>(() => AsusPaketi.IsikYaz(4));
    }

    [Theory] [InlineData("00000000", null)] [InlineData("FEFFFFFF", null)] [InlineData("82000100", 0x82u)] [InlineData("02000100", 2u)]
    public void Ozellik_yoksa_deger_yok(string hex, uint? d) => Assert.Equal(d, AsusPaketi.Deger(Convert.FromHexString(hex)));
    [Fact] public void Kademe() => Assert.Equal((2, 0), (AsusPaketi.Kademe(0x82), AsusPaketi.Kademe(2)));
}
