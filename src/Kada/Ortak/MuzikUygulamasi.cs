using System.Net.Http;
using System.Text.Json;
using Kada.Core;

namespace Kada.Services;

public enum MuzikUygulamasi { YouTubeMusic, Spotify, AppleMusic, Deezer, SoundCloud, Tidal, Diger }

/// <param name="Yerde">"Spotify'da" gibi.</param>
/// <param name="AcYazisi">"Spotify'ı aç" gibi.</param>
/// <param name="Kaynak">Medya oturumunda uygulamayı tanıtan parça.</param>
/// <param name="Sema">Uygulama kuruluysa açan adres türü.</param>
/// <param name="Not">Ayarlarda görünen açıklama: aramada tam olarak ne olacağı.</param>
public sealed record MuzikBilgisi(MuzikUygulamasi Kimlik, string Ad, string Yerde, string AcYazisi, string Site, string? Kaynak, string? Sema, string Not)
{
    public static readonly MuzikBilgisi[] Hepsi =
    [
        new(MuzikUygulamasi.YouTubeMusic, "YouTube Music", "YouTube Music'te", "YouTube Music'i aç", "https://music.youtube.com/", null, null, "Yazarken sonuçlar çıkar, seçtiğin hemen çalar. Sıraya ekleyebilirsin; sıra bitince benzer şarkılar sürer."),
        new(MuzikUygulamasi.Spotify, "Spotify", "Spotify'da", "Spotify'ı aç", "https://open.spotify.com/", "spotify", "spotify", "Yazarken öneriler çıkar, seçtiğin Spotify'ın aramasında açılır. Buradan çalmak ve sıraya eklemek için aşağıdan bağlan (Premium gerekir)."),
        new(MuzikUygulamasi.AppleMusic, "Apple Music", "Apple Music'te", "Apple Music'i aç", "https://music.apple.com/", "AppleMusic", null, "Yazarken sonuçlar çıkar, seçtiğin Apple Music sayfasında açılır. Sıradaki şarkı da öyle açılır; Apple dışarıdan başlatmaya izin vermediği için oynat'a sen basarsın."),
        new(MuzikUygulamasi.Deezer, "Deezer", "Deezer'da", "Deezer'ı aç", "https://www.deezer.com/", "deezer", "deezer", "Yazarken sonuçlar çıkar, seçtiğin Deezer'da açılır. Sırayı KADA tutar, şarkı bitince sonrakini açar; kendiliğinden başlamazsa oynat'a bas."),
        new(MuzikUygulamasi.SoundCloud, "SoundCloud", "SoundCloud'da", "SoundCloud'u aç", "https://soundcloud.com/", null, null, "Yazarken öneriler çıkar, seçtiğin SoundCloud'un aramasında açılır. SoundCloud dışarıdan çalmaya ve sıraya eklemeye izin vermiyor."),
        new(MuzikUygulamasi.Tidal, "TIDAL", "TIDAL'da", "TIDAL'ı aç", "https://tidal.com/", "tidal", "tidal", "Yazarken öneriler çıkar, seçtiğin TIDAL'ın aramasında açılır. TIDAL dışarıdan çalmaya ve sıraya eklemeye izin vermiyor."),
        new(MuzikUygulamasi.Diger, "Diğer", "", "", "", null, null, "Çalan şarkıyı gösterme, durdurma ve ses kısayolları her uygulamada çalışır. Yalnızca şarkı arama kapalı kalır."),
    ];

    public static MuzikBilgisi Al(MuzikUygulamasi m) => Hepsi[(int)m];
    public static MuzikBilgisi? Coz(string? ad) => Enum.TryParse<MuzikUygulamasi>(ad, out var m) && Enum.IsDefined(m) ? Al(m) : null;

    /// <summary>
    /// Sonuçlar uygulamanın kendisinden gelir; seçilen şarkı doğrudan açılır ve sıraya eklenebilir. Spotify'da bunun için kullanıcının bağlantı kurması gerekir.
    /// Diğerlerinde öneriler Deezer'ın açık aramasından gelir ve seçilen, uygulamanın kendi aramasında açılır.
    /// </summary>
    public bool IcerideArar(bool spotifyBagli) => Kimlik is MuzikUygulamasi.YouTubeMusic or MuzikUygulamasi.AppleMusic or MuzikUygulamasi.Deezer || Kimlik == MuzikUygulamasi.Spotify && spotifyBagli;

    /// <summary>Yazma bitmeden arama yapılmasın diye beklenen süre. Apple'ın açık araması dakikada yaklaşık 20 istek kabul eder.</summary>
    public TimeSpan YazmaBeklemesi => TimeSpan.FromMilliseconds(Kimlik == MuzikUygulamasi.AppleMusic ? 700 : 300);

    /// <summary>Öneriyi uygulamanın aramasında bulduracak yazı: şarkı ve sanatçı.</summary>
    public static string AramaYazisi(SarkiSonucu s) => $"{s.Baslik} {s.Ayrinti.Split(" • ")[0]}".Trim();

    /// <summary>Uygulamanın kendi arama sayfası; ilk adres uygulama kuruluysa denenir.</summary>
    public (string? Uygulama, string Web) AramaSayfasi(string sorgu)
    {
        var q = Uri.EscapeDataString(sorgu);
        return Kimlik switch
        {
            MuzikUygulamasi.Spotify => ("spotify:search:" + q, "https://open.spotify.com/search/" + q),
            MuzikUygulamasi.SoundCloud => (null, "https://soundcloud.com/search?q=" + q),
            MuzikUygulamasi.Tidal => (null, "https://tidal.com/search?q=" + q),
            _ => (null, Site)
        };
    }

    /// <summary>Seçilen şarkının adresi. Sonuç internetten geldiği için kimlik denetlenir.</summary>
    public (string? Uygulama, string Web)? SarkiSayfasi(string kimlik) => Kimlik switch
    {
        MuzikUygulamasi.YouTubeMusic when YtArama.KimlikGecerli(kimlik) => (null, YtArama.CalmaAdresi(kimlik)),
        MuzikUygulamasi.Spotify when SpotifyCevap.KimlikGecerli(kimlik) => ("spotify:track:" + kimlik, "https://open.spotify.com/track/" + kimlik),
        MuzikUygulamasi.AppleMusic when MuzikArama.AppleAdresi(kimlik) => (null, kimlik),
        MuzikUygulamasi.Deezer when kimlik.Length is > 0 and < 20 && kimlik.All(char.IsAsciiDigit) => ($"deezer://www.deezer.com/track/{kimlik}?autoplay=true", "https://www.deezer.com/track/" + kimlik),
        _ => null
    };
}

/// <summary>Apple Music ve Deezer'ın anahtar istemeyen açık arama hizmetleri.</summary>
public static class MuzikArama
{
    public static string AppleKok = "https://itunes.apple.com", DeezerKok = "https://api.deezer.com";
    const int EnFazla = 4;

    public static async Task<List<SarkiSonucu>> AraAsync(MuzikUygulamasi m, string sorgu, CancellationToken iptal)
    {
        var q = Uri.EscapeDataString(sorgu);
        var adres = m == MuzikUygulamasi.AppleMusic ? $"{AppleKok}/search?term={q}&country={Ulke()}&media=music&entity=song&limit={EnFazla}" : $"{DeezerKok}/search?q={q}&limit={EnFazla}";
        var json = await SarkiArama.Ag.GetStringAsync(adres, iptal);
        return m == MuzikUygulamasi.AppleMusic ? AppleCoz(json) : DeezerCoz(json);
    }

    static string Ulke()
    {
        try { return System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } u && u.All(char.IsAsciiLetter) ? u.ToLowerInvariant() : "us"; }
        catch (ArgumentException) { return "us"; }
    }

    public static bool AppleAdresi(string a) => Uri.TryCreate(a, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host is "music.apple.com" or "itunes.apple.com";

    /// <summary>Kapak alınmaz: Apple, kapakları yalnızca kendi rozetiyle birlikte göstermeye izin veriyor.</summary>
    public static List<SarkiSonucu> AppleCoz(string json)
    {
        using var b = JsonDocument.Parse(json);
        return [.. Dizi(b.RootElement, "results").Select(x => new SarkiSonucu(Yazi(x, "trackViewUrl"), Yazi(x, "trackName"), Birlestir(Yazi(x, "artistName"), Yazi(x, "collectionName"), Sure(x, "trackTimeMillis", 1000)), null))
            .Where(s => s.Baslik.Length > 0 && AppleAdresi(s.Kimlik)).Take(EnFazla)];
    }

    public static List<SarkiSonucu> DeezerCoz(string json)
    {
        using var b = JsonDocument.Parse(json);
        if (b.RootElement.ValueKind == JsonValueKind.Object && b.RootElement.TryGetProperty("error", out _)) throw new HttpRequestException("Deezer aramayı reddetti");
        return [.. Dizi(b.RootElement, "data").Where(x => x.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.Number).Select(x => new SarkiSonucu(x.GetProperty("id").GetRawText(), Yazi(x, "title"),
            Birlestir(Ic(x, "artist", "name"), Ic(x, "album", "title"), Sure(x, "duration", 1)), Https(Ic(x, "album", "cover_small")))).Where(s => s.Baslik.Length > 0).Take(EnFazla)];
    }

    internal static IEnumerable<JsonElement> Dizi(JsonElement e, string ad) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(ad, out var d) && d.ValueKind == JsonValueKind.Array ? d.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object) : [];
    internal static string Yazi(JsonElement e, string ad) => e.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static string Ic(JsonElement e, string dis, string ic) => e.TryGetProperty(dis, out var v) && v.ValueKind == JsonValueKind.Object ? Yazi(v, ic) : "";
    internal static string? Sure(JsonElement e, string ad, int bolen) => e.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d > 0 ? Bicim.Sure(TimeSpan.FromSeconds(d / bolen)) : null;
    internal static string? Https(string a) => a.StartsWith("https://", StringComparison.Ordinal) ? a : null;
    internal static string Birlestir(params string?[] p) => string.Join(" • ", p.Where(x => !string.IsNullOrEmpty(x)));
}
