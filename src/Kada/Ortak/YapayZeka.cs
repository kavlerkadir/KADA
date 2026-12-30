using System.Net;
using System.Net.Http;
using Kada.Core;

namespace Kada.Services;

public enum Saglayici { Claude, ChatGPT, Gemini }

/// <param name="Yonelme">"Claude'a", "ChatGPT'ye" gibi.</param>
public sealed record SaglayiciBilgisi(Saglayici Kimlik, string Ad, string Yonelme, string AnahtarAdresi, (string Ad, string Kimlik)[] Modeller)
{
    /// <summary>İlk model varsayılandır.</summary>
    public string VarsayilanModel => Modeller[0].Kimlik;

    public static readonly SaglayiciBilgisi[] Hepsi =
    [
        new(Saglayici.Claude, "Claude", "Claude'a", "https://platform.claude.com/settings/keys", [("Claude Opus 5.6", "claude-opus-5-6"), ("Claude Sonnet 5.6 (daha ucuz)", "claude-sonnet-5-6"), ("Claude Haiku 5.5 (en ucuz)", "claude-haiku-5-5")]),
        new(Saglayici.ChatGPT, "ChatGPT", "ChatGPT'ye", "https://platform.openai.com/api-keys", [("GPT-6.3 Astra", "gpt-6.3-astra"), ("GPT-6.2 Sol (daha ucuz)", "gpt-6.2-sol"), ("GPT-6.1 Terra (hızlı)", "gpt-6.1-terra"), ("GPT-6 Luna (en ucuz)", "gpt-6-luna")]),
        new(Saglayici.Gemini, "Gemini", "Gemini'ye", "https://aistudio.google.com/apikey", [("Gemini 4 Argon", "gemini-4-argon"), ("Gemini 3.8 Flash (hızlı)", "gemini-3.8-flash"), ("Gemini 3.5 Flash-Lite (en ucuz)", "gemini-3.5-flash-lite")]),
    ];
    public static SaglayiciBilgisi Al(Saglayici s) => Hepsi[(int)s];
    public static Saglayici? Coz(string? ad) => Enum.TryParse<Saglayici>(ad, out var s) && Enum.IsDefined(s) ? s : null;
}

/// <summary>Bir yapay zekâ hizmetiyle konuşur. Sohbetin geçmişini kendi biçiminde tutar.</summary>
public interface IHizmet
{
    /// <summary>Hata olursa geçmişe hiçbir şey eklenmez.</summary>
    Task SorAsync(string anahtar, string model, string yonerge, string soru, Cevap cevap, Action degisti, CancellationToken iptal);
}

public sealed class YzHatasi(YzHata tur, string aciklama) : Exception(aciklama) { public YzHata Tur => tur; }

/// <summary>Yapay zekâ sekmesinin arkası: kullanıcının seçtiği hizmete, kendi API anahtarıyla sorar.</summary>
public sealed class Sohbet(Func<Saglayici?> secili, Func<Saglayici, string?> anahtar, Func<Saglayici, string> model)
{
    IHizmet? _hizmet;
    (Saglayici, string)? _kimle;
    CancellationTokenSource? _calisan;

    public SaglayiciBilgisi? Bilgi => secili() is { } s ? SaglayiciBilgisi.Al(s) : null;
    public bool Hazir => secili() is { } s && !string.IsNullOrEmpty(anahtar(s));

    public void Yeni() { Durdur(); _hizmet = null; }
    public void Durdur() => _calisan?.Cancel();

    public async Task<Cevap> SorAsync(string soru, Action<Cevap> degisti)
    {
        Durdur();
        var cevap = new Cevap();
        if (secili() is not { } s || anahtar(s) is not { Length: > 0 } a) { cevap.HataVer(YzHata.Anahtar, "anahtar yok"); return cevap; }
        using var iptal = _calisan = new(TimeSpan.FromMinutes(4));
        // Hizmet ya da model değişince sohbet baştan başlar; geçmiş başka bir şirkete gönderilmez.
        if (_hizmet is null || _kimle != (s, model(s))) (_hizmet, _kimle) = (s switch { Saglayici.ChatGPT => new OpenAiHizmeti(), Saglayici.Gemini => new GeminiHizmeti(), _ => new ClaudeHizmeti() }, (s, model(s)));
        var yonerge = $"Bilgisayarda küçük bir pencerede kısa soruları cevaplıyorsun. Kullanıcının dilinde, kısa ve doğrudan cevap ver. Markdown, başlık ve tablo kullanma; düz metin yaz. Bugün {DateTime.Now:yyyy-MM-dd}." + (s == Saglayici.Gemini ? "" : " Güncel bilgi gerekiyorsa web'de ara.");
        try
        {
            await _hizmet.SorAsync(a, model(s), yonerge, soru, cevap, () => degisti(cevap), iptal.Token);
            cevap.Bitir();
        }
        catch (Exception e) when (e is YzHatasi or HttpRequestException or OperationCanceledException or IOException or System.Text.Json.JsonException)
        {
            // Hizmetin hata iletisi sorunun bir parçasını içerebilir; günlüğe yalnızca türü yazılır.
            cevap.HataVer((e as YzHatasi)?.Tur ?? YzHata.Diger, e is YzHatasi ? e.Message : e.GetType().Name);
            Gunluk.Yaz($"{s} cevap vermedi: {cevap.Aciklama}");
        }
        finally { if (_calisan == iptal) _calisan = null; }
        return cevap;
    }

    public string HataYazisi(YzHata h) => h switch
    {
        YzHata.Anahtar => "API anahtarı kabul edilmedi. KADA ayarlarından kontrol et.",
        YzHata.Limit => "API kullanım sınırına ulaşıldı. Biraz sonra yeniden dene.",
        YzHata.Hesap => "API hesabında kredi ya da bu modele yetki yok. Hesabını kontrol et.",
        YzHata.Ret => $"{Bilgi?.Ad} bu soruyu cevaplamadı.",
        _ => "Cevap alınamadı. İnternetini kontrol edip yeniden dene."
    };

    public static YzHata Tur(HttpStatusCode? kod) => kod switch
    {
        HttpStatusCode.Unauthorized => YzHata.Anahtar,
        HttpStatusCode.TooManyRequests => YzHata.Limit,
        HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden or HttpStatusCode.NotFound => YzHata.Hesap,
        _ => YzHata.Diger
    };
}
