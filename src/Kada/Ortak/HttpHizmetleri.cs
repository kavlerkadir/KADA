using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Kada.Core;

namespace Kada.Services;

static class Sse
{
    static readonly HttpClient Ag = new() { Timeout = Timeout.InfiniteTimeSpan }; // Süreyi Sohbet sınırlar.

    public static string? Yazi(this JsonElement e, string ad) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    public static IEnumerable<JsonElement> Dizi(this JsonElement e, string ad) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();

    /// <summary>JSON gönderir, "data:" satırlarını geldikçe verir.</summary>
    public static async IAsyncEnumerable<JsonElement> GonderAsync(string adres, (string Ad, string Deger) kimlik, object govde, Func<int, JsonElement, YzHata?> ozel, [EnumeratorCancellation] CancellationToken iptal)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Post, adres) { Content = new StringContent(JsonSerializer.Serialize(govde), Encoding.UTF8, "application/json") };
        istek.Headers.TryAddWithoutValidation(kimlik.Ad, kimlik.Deger);
        using var yanit = await Ag.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, iptal);
        if (!yanit.IsSuccessStatusCode)
        {
            JsonElement hata = default;
            try { using var b = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync(iptal)); hata = b.RootElement.TryGetProperty("error", out var h) ? h.Clone() : default; }
            catch (JsonException) { }
            throw new YzHatasi(ozel((int)yanit.StatusCode, hata) ?? Sohbet.Tur(yanit.StatusCode), $"{(int)yanit.StatusCode} {hata.Yazi("code") ?? hata.Yazi("status")}");
        }
        using var okur = new StreamReader(await yanit.Content.ReadAsStreamAsync(iptal));
        while (await okur.ReadLineAsync(iptal) is { } satir)
        {
            if (!satir.StartsWith("data:")) continue;
            var veri = satir[5..].Trim();
            if (veri.Length == 0 || veri == "[DONE]") continue;
            using var b = JsonDocument.Parse(veri);
            yield return b.RootElement.Clone();
        }
    }
}

/// <summary>OpenAI Responses API. İstekler OpenAI'da saklanmasın diye store=false gönderilir; geçmiş burada tutulur.</summary>
public sealed class OpenAiHizmeti : IHizmet
{
    internal static string Kok = "https://api.openai.com";
    readonly List<(string Rol, string Yazi)> _sohbet = [];

    public async Task SorAsync(string anahtar, string model, string yonerge, string soru, Cevap cevap, Action degisti, CancellationToken iptal)
    {
        var govde = new
        {
            model, instructions = yonerge, store = false, stream = true, max_output_tokens = 8000,
            tools = new[] { new { type = "web_search" } },
            input = _sohbet.Append(("user", soru)).Select(m => new { role = m.Item1, content = m.Item2 }).ToArray()
        };
        // Kredisi biten hesap da 429 döner; kod alanından ayrılır.
        static YzHata? Ozel(int kod, JsonElement h) => h.Yazi("code") is "insufficient_quota" or "model_not_found" ? YzHata.Hesap : null;
        var bitti = false;
        await foreach (var o in Sse.GonderAsync(Kok + "/v1/responses", ("Authorization", "Bearer " + anahtar), govde, Ozel, iptal))
        {
            switch (o.Yazi("type"))
            {
                case "response.output_text.delta": cevap.Ekle(o.Yazi("delta") ?? ""); degisti(); break;
                case "response.output_item.added" when o.TryGetProperty("item", out var i):
                    if (i.Yazi("type") == "web_search_call") { cevap.Ara(); degisti(); }
                    else if (i.Yazi("type") == "message") cevap.YeniParca();
                    break;
                case "response.refusal.delta": throw new YzHatasi(YzHata.Ret, "refusal");
                case "response.completed" or "response.incomplete" when o.TryGetProperty("response", out var r):
                    bitti = true;
                    foreach (var k in r.Dizi("output").SelectMany(x => x.Dizi("content")).SelectMany(x => x.Dizi("annotations")).Where(x => x.Yazi("type") == "url_citation")) cevap.KaynakEkle(k.Yazi("title"), k.Yazi("url"));
                    if (cevap.Yazi.Length == 0) throw new YzHatasi(r.TryGetProperty("incomplete_details", out var n) && n.Yazi("reason") == "content_filter" ? YzHata.Ret : YzHata.Diger, "boş cevap");
                    break;
                case "response.failed" or "error":
                    var hata = o.TryGetProperty("response", out var f) && f.TryGetProperty("error", out var e) ? e : o.TryGetProperty("error", out var e2) ? e2 : o;
                    throw new YzHatasi(Ozel(0, hata) ?? (hata.Yazi("code") == "rate_limit_exceeded" ? YzHata.Limit : YzHata.Diger), $"akış hatası {hata.Yazi("code")}");
            }
        }
        if (!bitti) throw new YzHatasi(YzHata.Diger, "akış yarıda kesildi");
        _sohbet.Add(("user", soru)); _sohbet.Add(("assistant", cevap.Yazi));
    }
}

/// <summary>
/// Gemini API. Google araması kullanılmaz: Google, aramalı cevapların yanında kendi HTML arama kutusunun gösterilmesini istiyor ve ada bunu gösteremiyor.
/// </summary>
public sealed class GeminiHizmeti : IHizmet
{
    internal static string Kok = "https://generativelanguage.googleapis.com";
    readonly List<(string Rol, string Yazi)> _sohbet = [];

    public async Task SorAsync(string anahtar, string model, string yonerge, string soru, Cevap cevap, Action degisti, CancellationToken iptal)
    {
        var govde = new
        {
            systemInstruction = new { parts = new[] { new { text = yonerge } } }, store = false, generationConfig = new { maxOutputTokens = 8000 },
            contents = _sohbet.Append(("user", soru)).Select(m => new { role = m.Item1, parts = new[] { new { text = m.Item2 } } }).ToArray()
        };
        // Yanlış anahtar 401 yerine 400 döner; ayrıntı "reason" alanındadır.
        static YzHata? Ozel(int kod, JsonElement h) => kod == 400 && h.Dizi("details").Any(d => d.Yazi("reason") == "API_KEY_INVALID") ? YzHata.Anahtar : kod == 400 && h.Yazi("status") == "FAILED_PRECONDITION" ? YzHata.Hesap : null;
        string? bitis = null;
        await foreach (var o in Sse.GonderAsync($"{Kok}/v1beta/models/{model}:streamGenerateContent?alt=sse", ("x-goog-api-key", anahtar), govde, Ozel, iptal))
        {
            if (o.TryGetProperty("promptFeedback", out var p) && p.Yazi("blockReason") is { } neden) throw new YzHatasi(YzHata.Ret, neden);
            foreach (var a in o.Dizi("candidates").Take(1))
            {
                bitis = a.Yazi("finishReason") ?? bitis;
                if (!a.TryGetProperty("content", out var c)) continue;
                foreach (var x in c.Dizi("parts"))
                    if (!(x.TryGetProperty("thought", out var d) && d.ValueKind == JsonValueKind.True) && x.Yazi("text") is { Length: > 0 } y) { cevap.Ekle(y); degisti(); }
            }
        }
        if (bitis is not ("STOP" or "MAX_TOKENS")) throw new YzHatasi(bitis is null ? YzHata.Diger : YzHata.Ret, bitis ?? "akış yarıda kesildi");
        if (cevap.Yazi.Length == 0) throw new YzHatasi(YzHata.Diger, "boş cevap");
        _sohbet.Add(("user", soru)); _sohbet.Add(("model", cevap.Yazi));
    }
}
