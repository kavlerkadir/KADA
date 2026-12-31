using System.Text.Json;

namespace Kada.Core;

/// <param name="Baglam">Şarkının albümü; şarkı bitince uygulama oradan sürer.</param>
public sealed record SarkiSonucu(string Kimlik, string Baslik, string Ayrinti, string? Kapak, string? Baglam = null);

/// <summary>
/// YouTube Music sitesinin kendi arama isteği. Belgelenmiş bir arayüz değildir; Google değiştirirse
/// arama boş döner.
/// </summary>
public static class YtArama
{
    public const string Adres = "https://music.youtube.com/youtubei/v1/search?prettyPrint=false";
    const string YalnizSarkilar = "EgWKAQIIAWoMEA4QChADEAQQCRAF"; // ytmusicapi: filter=songs

    public static string Istek(string sorgu, DateTime utc) => JsonSerializer.Serialize(new
    {
        context = new { client = new { clientName = "WEB_REMIX", clientVersion = $"1.{utc:yyyyMMdd}.01.00", hl = "tr", gl = "TR" } },
        query = sorgu,
        @params = YalnizSarkilar
    });

    public static bool KimlikGecerli(string? k) => k is { Length: 11 } && k.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    /// <summary>Şarkının radyosuyla birlikte açılır. Yalnız şarkının adresinde sıra boş kalır ve hesabın "otomatik oynat" ayarı kapalıysa müzik durur.</summary>
    public static string CalmaAdresi(string kimlik) =>
        KimlikGecerli(kimlik) ? $"https://music.youtube.com/watch?v={kimlik}&list=RDAMVM{kimlik}" : throw new ArgumentException("Geçersiz şarkı kimliği", nameof(kimlik));

    /// <summary>YouTube Music sitesindeki "Oturum aç" düğmesinin gittiği adres; girişten sonra siteye döner.</summary>
    public const string GirisAdresi = "https://accounts.google.com/ServiceLogin?ltmpl=music&service=youtube&uilel=3&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26next%3Dhttps%253A%252F%252Fmusic.youtube.com%252F";

    /// <summary>YouTube, giriş yapılınca bu adlarda çerez bırakır.</summary>
    public static bool OturumKayitli(IEnumerable<string> cerezler)
    {
        var adlar = cerezler.ToHashSet(StringComparer.Ordinal);
        return adlar.Contains("LOGIN_INFO") && (adlar.Contains("SAPISID") || adlar.Contains("__Secure-3PAPISID"));
    }

    /// <summary>Google, gömülü tarayıcıda girişi reddettiğinde bu sayfaya yönlendirir.</summary>
    public static bool GirisReddi(string? adres) =>
        Uri.TryCreate(adres, UriKind.Absolute, out var u) && u.Host == "accounts.google.com" && u.AbsolutePath.Contains("/rejected", StringComparison.Ordinal);

    public static List<SarkiSonucu> Coz(string json, int enFazla)
    {
        using var belge = JsonDocument.Parse(json, new() { MaxDepth = 128 });
        var liste = new List<SarkiSonucu>();
        Gez(belge.RootElement, liste, enFazla);
        return liste;
    }

    static void Gez(JsonElement e, List<SarkiSonucu> liste, int enFazla)
    {
        if (liste.Count >= enFazla) return;
        if (e.ValueKind == JsonValueKind.Array) { foreach (var x in e.EnumerateArray()) Gez(x, liste, enFazla); return; }
        if (e.ValueKind != JsonValueKind.Object) return;
        if (e.TryGetProperty("musicResponsiveListItemRenderer", out var satir))
        {
            if (Satir(satir) is { } s && liste.All(x => x.Kimlik != s.Kimlik)) liste.Add(s);
            return;
        }
        foreach (var p in e.EnumerateObject()) Gez(p.Value, liste, enFazla);
    }

    static SarkiSonucu? Satir(JsonElement s)
    {
        var kimlik = Al(s, "playlistItemData", "videoId")?.GetString();
        if (!KimlikGecerli(kimlik) || Al(s, "flexColumns") is not { ValueKind: JsonValueKind.Array } sutunlar) return null;
        var yazilar = sutunlar.EnumerateArray().Select(Yazi).ToList();
        if (yazilar.Count == 0 || yazilar[0].Length == 0) return null;
        var kapak = Al(s, "thumbnail", "musicThumbnailRenderer", "thumbnail", "thumbnails") is { ValueKind: JsonValueKind.Array } k && k.GetArrayLength() > 0
            ? Al(k[k.GetArrayLength() - 1], "url")?.GetString() : null;
        return new(kimlik!, yazilar[0], yazilar.Count > 1 ? yazilar[1] : "", kapak?.StartsWith("https://", StringComparison.Ordinal) == true ? kapak : null);
    }

    static string Yazi(JsonElement sutun) =>
        Al(sutun, "musicResponsiveListItemFlexColumnRenderer", "text", "runs") is { ValueKind: JsonValueKind.Array } r
            ? string.Concat(r.EnumerateArray().Select(x => Al(x, "text")?.GetString())) : "";

    static JsonElement? Al(JsonElement e, params string[] yol)
    {
        foreach (var ad in yol)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(ad, out e)) return null;
        return e;
    }
}
